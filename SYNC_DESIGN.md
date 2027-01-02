# AvatarPoseEditor 联机同步 + 一键跟跳 设计方案

> 状态：已与作者对齐，待开发。本文档是最终实现规格，开发时以此为准。

---

## 1. 目标与范围

在 gogh 多人房（MultiRoom）里，让装了这个 mod 的玩家之间同步 VMD 舞蹈：

- **动作同步**：我播放 VMD → 队友能看到我的角色跳同一支舞（进度对齐）。
- **一键跟跳**：队友正在跳舞时，我在角色下拉栏点「跟跳」，我的角色从对方当前进度开始跳同一支舞。
- **音乐同步**：跳舞附带音乐时，音乐也一起对齐（仅限双方本地有同名音乐文件，见 §7）。
- **兜底传输**：对方本地没有对应 VMD 文件时，自动把整份 VMD 走网络传过去（**音乐不做兜底传输**，见 §7）。
- **约束**：同步只广播"自己"的动作，不广播/不回广播其他玩家；只同步 VMD 动作+表情，不同步 VMD 镜头。

**明确不做（第一版）**：非 mod 玩家可见性（游戏协议是状态级同步，任意 VMD 无法让无 mod 玩家看到）；手动表情面板的跨端同步；VMD 镜头同步；跟随游戏内置 Emote。

---

## 2. 游戏联机机制（读代码结论）

三层网络结构（全部反射可访问）：

| 层 | 类型 | 关键成员 |
|---|---|---|
| 传输 | `P2PMessagesManager` / `IP2PMessagesManager` | `SendMessage(CSteamID,string)`、`BroadcastMessage(string)`、事件 `OnMessageReceived(Action<CSteamID,string>)`（Steam P2P，JSON 字符串） |
| 会话 | `IRoomNetworkSession` / `SteamNetworkSessionManager` | `SendMessageToAll(MessageEnvelope)`、`SendMessageToUser(string,MessageEnvelope)`、`OnMessageReceived`（R3 Observable）、`GetMyId()`、`GetJoinedPlayerIds()` |
| 路由 | `MessageEnvelopeRouter` + 各 `*MessageEnvelopeSender` | 按 `NetworkMessageType` 分发 `MessageEnvelope` |

`MessageEnvelope = { From:string, Timestamp:long, MessageType:NetworkMessageType, Payload:string(JSON) }`

`NetworkMessageType` 枚举含 **`DebugString` / `DebugBinary`** 两个调试通道（路由到 `DebugValidation*MessageEnvelopeSender`，只校验不崩），**用作 mod 自定义数据通道**。

核心结论：**游戏同步的是状态级数据**（`RoomAvatarData` 里的 `AvatarAnimationId`/`RoomAvatarPoseId`/位置旋转；`AvatarEmotionType` 6 个预设情绪；`EmoteMessage` 的 `EmoteId`），**不包含原始骨骼旋转/blendshape 权重**。因此 mod 直接写骨骼/blendshape 的动作，非 mod 玩家看不到 → **只能 mod 对 mod**。

关键 ID 区别（实现时必须分清）：
- **BaseId（string）**：`GetMyId()` 返回、信封 `From`、`SendMessageToUser` 的目标。
- **SteamID（ulong）**：`SteamUser.GetSteamID()`，用于匹配 `SubAvatar_<steamId>` 节点。

---

## 3. 总体架构

- **发送**：反射调用已有的 `IRoomNetworkSession`（`AvatarLocator.ResolveNetworkSession()` 的 `_networkSession`），`SendMessageToAll(MessageEnvelope)` / `SendMessageToUser(...)`。
- **接收**：**Harmony patch** 挂在收包分发入口（初步定位 `MessageEnvelopeRouter.Send(BaseId, MessageEnvelope)`，实现时实测确认；备选 `SteamNetworkSessionManager.OnMessageReceivedEvent(CSteamID,string)`）。patch 类方法、与实例生命周期无关，换房自动生效，且拿到的是解析好的 `MessageEnvelope`。

---

## 4. 消息协议

通道：`MessageEnvelope` + `NetworkMessageType.DebugString`，`Payload` 为 JSON，带魔数 `v:"ape"` 与其它消息区分。

### 4.1 广播（发给自己之外的玩家）

```json
{
  "v": "ape",
  "op": "play",            // play | pause | seek | stop | heartbeat
  "sid": 76561198000000000, // 发送者 SteamID(ulong)，用于定位 SubAvatar_<sid>
  "vmd": "极乐净土.vmd",     // VMD 文件名
  "t": 12.35,              // 动作时间(秒)，canonical 基准
  "playing": true,
  "music": "bgm.mp3",      // 音乐文件名，无音乐则省略
  "musicOffset": -0.5      // 发送者音乐偏移(秒)，可选
}
```

### 4.2 兜底传输（仅 VMD，请求 → 分片 → 重组）

接收方本地找不到 VMD 文件时，向发送方**单播请求**（信封 `From` 即发送方 BaseId），发送方**单播分片**回传：

```json
{"v":"ape","op":"reqFile","kind":"vmd","file":"极乐净土.vmd"}          // 收→发
{"v":"ape","op":"fileData","kind":"vmd","file":"极乐净土.vmd","i":0,"n":4,"data":"<base64>"} // 发→收
```

- `kind` = `vmd`（音乐不做兜底传输）
- 分片大小 **256KB 原始字节**（base64 后约 342KB，稳在 Steam P2P 单条上限内）
- 按 `file`+`i`+`n` 校验，收齐 `n` 片写盘；断线/换房丢弃
- 传输的是**原始 `.vmd` / 音频字节**，双方得到同一份文件

### 4.3 广播频率

- 事件广播：开始 / 暂停 / seek / 停止，各发一条
- 心跳：播放中每 **2 秒**发一条 `heartbeat`（带当前 `t`）

---

## 5. 联机同步开关 + 「只同步自己模型」

开关（UI 上加一个「联机同步」开关）：

- **默认关**，**每次进房自动重置为关**，不持久化（不写盘、也不跨房保持）。
- **关**：现状不变——模型列表 = 所有角色，可任意指定谁跳舞，不广播、不接收。
- **开**：
  - 模型列表锁定为「自己」作为导入/播放目标；
  - 播放即广播（带自己的 SteamID）；
  - 自动接收队友广播 → 驱动队友的 SubAvatar（只读渲染，不可被选中编辑）；
  - 正在广播的队友在角色下拉栏名字后面出现「跟跳」按钮。

「只同步自己模型」由架构保证：**每个客户端只广播自己模型的状态；接收到的广播只驱动对方的 SubAvatar 做渲染，永不回广播**。

角色下拉栏语义（开同步后）：仍显示所有玩家；只有「自己」可选为编辑目标；广播中的玩家名后追加「跟跳」按钮。

---

## 6. 一键跟跳

- 入口：角色选择下拉栏，正在广播的玩家名后跟一个「跟跳」按钮。
- 行为：点击后，把该玩家正在跳的 VMD 加载到**我自己**的模型，`seek` 到对方当前 `t`，起播；音乐本地有同名文件才同步，否则只跳动作。
- 对齐方式：一次性对齐到对方当前进度；之后用我自己本地时钟/音乐正常推进，不再持续跟随。
- 只应用 **VMD 动作 + 表情**，跳过相机（不调 `AdoptCameraFromMotion`、不启相机播放）。

---

## 7. 音乐同步

- 广播 payload 带 `music` 文件名；接收方本地按文件名（**忽略大小写**）查找。
- **找到同名文件** → 加载并同步音乐；**找不到 → 直接跳过音乐同步**（只同步 VMD 动作，**不传输音乐文件**，音频兜底代价太高）。
- 接收方用自己的 `_musicOffset` 换算音频起播时间：`audioTime = t - 本机offset`，然后按现有"音乐主时钟"逻辑驱动动作。
- 配套改动：`ImportMusic` 时**额外保留一份**到 `UserData/AvatarPoseEditor/music/<原文件名>`，仅供按名匹配加载（不用于网络传输）。

---

## 8. 表情与镜头

- **表情**：VMD 文件自带 morph 帧，随 VMD 同步自动完成，无需单独通道。
- **镜头**：同步/跟跳路径一律不处理 VMD 相机段。
- 手动表情面板（非 VMD 直控）第一版不做跨端同步。

---

## 9. 关键实现点

1. **远程 SubAvatar 从时钟**：接收方为每个远程 `SubAvatar_<sid>` 建一份 `ModelMotion`（复用现有 `_modelMotions`），用 `Time.unscaledDeltaTime` 推进，心跳时吸附 `t`；**不**套本地音乐主时钟、不循环、不碰相机。
2. **本地权威播放**：`TickVmdPlayback` 里要区分"本地模型（走音乐主时钟/循环）"与"远程模型（从时钟）"两套推进逻辑，避免全局 `musicSync` 把远程模型时间一起覆盖。
3. **发送方状态机**：在 `PlayAllMotion`/`ReplayAllMotion`/`TogglePause`/`SeekFrame`/`ClearCurrentMotion`/`StopAllMotionAtEnd` 等动作变化点发事件广播；播放中在 `Update` 里按 2s 节流发心跳。
4. **接收方路由**：Harmony Postfix 里先过滤 `MessageType==DebugString` 且 payload 含 `"v":"ape"`，再按 `op` 分发（play/pause/seek/stop/heartbeat/reqFile/fileData）。
5. **VMD 文件目录**：`UserData/AvatarPoseEditor`（`EnsurePoseDir()`），兜底收到的 VMD 写到这里；音频写到 `music/`。
6. **文件匹配**：忽略大小写。
7. **清理**：退出房间/重连时清掉收到的临时文件与失效的远程 `ModelMotion`（复用 `PruneStaleMotions`）。

---

## 10. 风险与待实测

- `DebugString` 通道在无 mod 客户端的实际表现（不崩/不报错）需两端各开一次游戏验证。
- 远程 SubAvatar 被 mod 直接写骨骼时，游戏自身 `AvatarPoseChanger`/Animator 是否会回写争夺控制权（需关其 Animator 并验证能否压住）。
- Harmony 收包入口（`MessageEnvelopeRouter.Send` vs `OnMessageReceivedEvent`）需运行时确认精确方法名。
- 时钟漂移：心跳吸附间隔 2s，极端网络下可能有轻微不同步，可调小间隔。

---

## 11. 遗留（后续可选）

- 跟随游戏内置 Emote（拦截 `EmoteMessage`）实现"跟跳非 mod 玩家自带表情"。
- 手动表情面板跨端同步。
- VMD 镜头同步。
