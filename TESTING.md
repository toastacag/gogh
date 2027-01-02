# 联机同步测试步骤

> 需要两台都装了本 mod（`Mods/AvatarPoseEditor.dll`）的机器，且加入同一个多人房（MultiRoom）。

## 前置

1. 两台机器的 `Mods/AvatarPoseEditor.dll` 都是最新构建（本仓库 `AvatarPoseEditor.dll`）。
2. 双方 `UserData/AvatarPoseEditor/` 下放好**同名**的 `.vmd`（名字大小写可不同）；要测音乐同步就再放同名音频，且各自先在面板里导入过该音乐一次（这样会在 `music/` 留副本）。

## 步骤（每步看 MelonLoader 控制台日志）

1. **开面板**：点左侧「姿态mod」，打开底部面板。
2. **开同步**：点「选择模型」打开下拉栏 → 自己名字右侧点「同步」，应变成「结束」，且其他玩家名字变灰不可点。
3. **A 方播放**：A 导入 VMD 并点「播放」。看 A 日志有无 `[APE-SYNC] 发送失败`（无 = 发送 OK）。
4. **B 方看到**：B 开着同步，看 B 日志：
   - 应有 `[APE-SYNC] Harmony 已挂到 OnMessageReceivedEvent，第二参数类型=...`
   - 不应有 `[APE-SYNC] 收包解析失败`
   - A 的角色（SubAvatar）应开始跳同一支舞。
5. **跟跳**：B 在下拉栏 A 的名字右侧点「跟跳」→ 变「结束」，B 自己角色从 A 当前进度起跳。
6. **兜底**：B 把 `UserData/AvatarPoseEditor/<那个.vmd>` 改名/删掉，再让 A 重新「播放」；看 B 日志是否出现 `已接收 VMD:`、文件是否被重新写回。

## 常见异常对照

| 现象 | 原因 | 需要发我的日志 |
|---|---|---|
| 无 `[APE-SYNC] Harmony 已挂到...` | 方法名/签名变了 | `找不到 OnMessageReceivedEvent` 后的方法列表 dump |
| 有 `收包解析失败` | 信封 JSON 字段名和我猜的不一致 | 那条 `收包解析失败: ... raw=...` |
| 有 `发送失败` | 构造信封/反射调发送出错 | 那条 `发送失败: ...` |
| 收到但对方角色不动 | 远程骨骼映射/重定向问题 | `远程 VMD 加载失败` 或相关日志 |

## 反馈时发我

- 双方 `[APE-SYNC]` 开头的全部日志（尤其第 3/4 步）。
- 是否有 `[APE-NAME] 找到 IRoomNetworkSession`（确认会话已解析）。
