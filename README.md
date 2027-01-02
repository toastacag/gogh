# AvatarPoseEditor

在 Gogh（咕盒）里摆姿势、播放 VMD 动作、同步音乐、直控表情、重定向骨骼、导入镜头的 MelonLoader Mod。

## 主要功能

- **姿态编辑**：选择骨骼、旋转/拖动、撤销/重做、T-pose 复位。
- **骨骼显示**：骨骼点 + 旋转轴环可视化，鼠标拾取选中。
- **VMD 动作**：导入 .vmd / .json，播放、暂停、循环、逐帧跳转。
- **音乐同步**：导入音频，与动作同步，偏移/音量微调（长按连续步进）。
- **多模型与名字识别**：房间内多角色选择；单机读模型名、联机按 SteamID 读模型名、本地玩家按自身 SteamID 定位并读模型名。
- **表情直控**：绕过 AvatarBlendShapeProxy 直接写 blendshape 权重；VMD morph → Gogh 形变映射；手动表情面板、映射调试、morph 编辑器、静态预览。
- **重定向**：MMD 虚拟骨架 + 四肢 IK 重定向，比例自动测量，旋转死区/角度限幅等调参。
- **镜头导入**：加载 VMD 相机段，接管主相机播放运镜（MMD→Unity 坐标换算、FOV/正交支持）。
- **UI**：底部停靠式五窗（模型操作 / 镜头 / 骨骼 / 表情 / 音乐），可折叠、标签页切换。
- **联机同步**：多人房内同步 VMD 舞蹈（广播/接收/一键跟跳/VMD 兜底传输/跟跳精确进度握手），详见 [`SYNC_FEATURE.md`](SYNC_FEATURE.md)。

## 构建

`dotnet build`（或运行 `build.ps1`），引用游戏目录 `MelonLoader/net6` 与 `MelonLoader/Il2CppAssemblies`。

## 特别鸣谢

- **toastacag**：AvatarPoseEditor 原作者，本 mod 底层逻辑与 Gogh 骨架重建的作者，以及姿态编辑、VMD 播放、音乐同步、多模型、UI 重构与名字识别。
- **伞**：
  - **表情操作**：绕过 AvatarBlendShapeProxy 的直控表情驱动（VMD morph 映射、表情面板与预览）。
  - **镜头导入**：VMD 相机段解析与播放、相机接管/还原、MMD→Unity 坐标换算。
  - **重定向**：MMD 虚拟骨架 + 四肢 IK 重定向与骨骼修复。
