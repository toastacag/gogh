# AvatarPoseEditor 联机同步功能说明

本文件说明 mod 的「联机同步 + 一键跟跳」功能，以及本次更新（v1.0.0）涉及的所有源码文件与位置。

---

## 一、功能概述

让装有本 mod 的玩家在 Gogh（咕盒）多人房之间同步 VMD 舞蹈：

- **同步（广播自己）**：谁按了「同步」，谁播放的动作就广播给房间内所有装 mod 的玩家；其他人（无需自己开同步）会自动渲染到该玩家的 SubAvatar。
- **一键跟跳**：正在广播的玩家，其名字右侧会出现「跟跳」按钮；点击后从对方当前进度起跳，并自动进入同步状态（跟跳的动作也广播出去，支持链式跟跳）。
- **跟跳精确对齐**：跟跳时通过 `reqSeek/seek` 握手请求对方精确进度 + 心跳软跟随，延迟压到网络延迟级别。
- **VMD 兜底传输**：观众/跟跳方本地没有对应 VMD 时，自动按 256KB 分片 base64 传输并重组写盘。
- **结束即停**：结束同步/结束跟跳都会停止本地动作，并广播 `stop` 让其他人立刻停止渲染。

---

## 二、更新日志（v1.0.0）

1. 新增联机同步 + 一键跟跳 + VMD 兜底传输 + 跟跳精确进度握手。
2. 修复房间会话解析：`GetRoomNetworkSession()` 用 `TryCast<SteamNetworkSessionManager>()` 拿到具体类型（否则 `GetType()` 只会返回 `MonoBehaviour`，反射找不到 `SendMessageToAll/GetMyId/IsJoinedRoom`）。
3. 修复 VMD 兜底传输在子目录里找不到文件的问题：`ResolveVmdPath()` 改为递归搜索整个 pose 目录。
4. 修复跟跳/结束同步不停止动作的问题：结束同步/跟跳会停本地动作 + 广播 `stop`。
5. 修复远程角色释放后表情冻结的问题：`ReleaseRemoteDance()` 补 `ResetFace()` 交还 FaceProxy。
6. 修复 VMD 兜底传输断线残留占内存：`_incomingVmds` 增加 30 秒超时清理。
7. 心跳从 2s → 0.1s → 0.2s → 1s（配合握手，最终 1s 已足够贴合，稳态开销约 0.3 KB/s/人）。
8. 接收/渲染与面板解耦：进房后自动挂 Harmony、定位、渲染，装 mod 即可看到同步者，无需打开面板。
9. 入口按钮探测加 `[Conditional("APE_DEBUG")]`，release 版不执行诊断扫描。
10. 版本号更新到 **1.0.0**。

---

## 三、联机功能源码文件清单

| 文件路径 | 改动 | 说明 |
|---|---|---|
| `Editor/PoseEditor.Sync.cs` | **新增** | 联机同步全部逻辑（详见下方分节） |
| `Core/Game/AvatarLocator.cs` | 修改 | `GetLocalSteamId()` 改 `public`；新增 `GetRoomNetworkSession()`（按真实类型名找 + `TryCast<SteamNetworkSessionManager>`） |
| `Core/Game/GameReflect.cs` | 修改 | 新增 `CallMethodError()`：反射调用返回错误描述，用于发送失败诊断 |
| `Core/UI/NativeUi.cs` | 修改 | 新增 `DumpEntryButtonState()` 入口按钮状态探针（`[Conditional("APE_DEBUG")]`） |
| `Editor/PoseEditor.cs` | 修改 | `Update()` 里把 `Locate()` 与 `SyncTick()` 提前到 UI 构建前，收包/定位/渲染不依赖面板 |
| `Editor/PoseEditor.UI.cs` | 修改 | 模型下拉栏加宽、名字按钮右侧留出「同步/跟跳」按钮列、置灰逻辑 |
| `Editor/PoseEditor.Music.cs` | 修改 | 新增 `KeepMusicCopy()`：导入音乐时额外留一份到 `music/<文件名>` 供按名匹配 |
| `Main.cs` | 修改 | 版本号 `0.8.0` → `1.0.0` |
| `AvatarPoseEditor.csproj` | 修改 | 新增编译项 `PoseEditor.Sync.cs` 与 `0Harmony` 引用 |
| `SYNC_DESIGN.md` | 文档 | 联机同步设计规格 |
| `TESTING.md` | 文档 | 联机同步测试步骤 |
| `SYNC_FEATURE.md` | 文档 | 本说明文件 |

### `Editor/PoseEditor.Sync.cs` 内部结构

| 方法 / 区块 | 作用 |
|---|---|
| `SyncTick()` | 每帧入口：挂 Harmony、解析会话、清理、渲染远程、广播 |
| `ToggleSync()` / `ToggleFollow()` | 同步开关 / 跟跳开关（含结束即停 + 广播 stop） |
| `BroadcastOwnMotion()` / `SendEvent()` / `SendEnvelopeTo()` | 广播自己的动作（play/pause/stop/heartbeat） |
| `EnsureSyncHarmony()` / `SyncOnMessageReceivedPostfix()` / `SyncHandleRaw()` / `HandleSyncPayload()` | Harmony 收包 + 解析 + 按 `op` 分发 |
| `OnRemoteDanceUpdate()` / `EnsureRemoteMotion()` / `TickRemoteDances()` / `PruneRemoteDances()` / `ReleaseRemoteDance()` | 远程 SubAvatar 渲染与清理 |
| `StartFollow()` / `DoFollowWithPath()` / `StopLocalMotion()` | 一键跟跳的起跳 / 停止 |
| `OnSeekRequest()` / `OnSeekResponse()` | 跟跳精确进度握手（`reqSeek` / `seek`） |
| `OnVmdRequest()` / `OnVmdChunk()` / `PruneIncomingVmds()` | VMD 兜底传输（请求 / 分片重组 / 超时清理） |
| `ResolveVmdPath()` / `BuildBoneMapFor()` / `FindLocalAvatarRootForSync()` | 文件查找 / 骨骼映射 / 本地角色定位辅助 |

---

## 四、网络协议摘要

通道：`MessageEnvelope` + `NetworkMessageType.DebugString`，`Payload` 为 JSON，带魔数 `"v":"ape"`。

| op | 方向 | 说明 |
|---|---|---|
| `play` / `pause` / `stop` / `heartbeat` | 广播 | 动作状态（heartbeat 每 1s 一次） |
| `reqVmd` / `vmdData` | 单播 | VMD 兜底传输（请求 / 256KB 分片 base64） |
| `reqSeek` / `seek` | 单播 | 跟跳精确进度握手 |

`MessageEnvelope = { From, Timestamp, MessageType, Payload }`；信封字段为 PascalCase。

---

## 五、构建与部署

- **debug 版（开日志）**：`powershell -ExecutionPolicy Bypass -File .\build.ps1` → 产物 `AvatarPoseEditor.dll`，放游戏 `Mods\`。
- **release 版（无日志）**：`powershell -ExecutionPolicy Bypass -File .\build.ps1 -Release` → 产物在 `..\release\AvatarPoseEditor.dll`，用于分发。
