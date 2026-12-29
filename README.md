# AvatarPoseEditor v0.7.0

gogh（Focus with Your Avatar）仿 MMD 的「骨架摆动作 + 动作导入」MelonLoader Mod。

作者：tototoasta

## 功能

- **FK 骨骼摆动作**：关闭 Animator 后直接写骨骼 `localRotation`，3D 旋转轴环（红X/绿Y/蓝Z，随视角倾斜）+ 键盘微调 + 撤销/重做。
- **方形手柄**：手肘（`LowerArm`）/脚踝（`Foot`）显示为橙色方块，编辑时**直接拖拽方块弯曲**（绕屏幕平面内垂直于骨骼的轴，近似 MMD 抓取弯曲）。
- **骨骼显示**：屏幕投影 humanoid 骨骼点 + 父子连线（uGUI 实现，非 GL），两遍绘制避免乱飞线。
- **VMD 导入**：MMD 动作数据（Shift-JIS 骨骼名）。静态姿势（第 0 帧）+ **动画播放**（手动逐帧采样器，循环）。
- **VRMPose 导入**：three-vrm 姿势 JSON（兼容 VRM camelCase / Unity PascalCase 骨骼名）。
- **音乐同步**：导入 MP3/WAV/OGG/FLAC 后，以音频播放时间驱动动作帧；面板底部可手动输入音乐偏移（秒）和音量（%），也可用两侧按钮微调并长按连续调整。
- **VMD 表情同步**：解析 VMD 的 morph 轨，按 `UserData/AvatarPoseEditor/face_map.json` 映射到游戏 `ME_*` blendshape；逐帧驱动脸部，清空动作/退出编辑时恢复脸部基础权重。
- **表情编辑**：面板底部【表情编辑】可手动调 36 个常用表情（分类/翻页/试预览）；【映射比例调试】可编辑 151 条映射、缩放、Gate、预设和 morph 分组预览，修改会保存到 `face_map.json`。侧面板可拖动标题栏，X 关闭。

## 使用

1. 进房间让角色加载。
2. 点击左侧菜单【拍摄】下方的【摆姿势】打开面板；拖面板**标题栏**可移动，左上角【X】关闭面板并退出编辑模式。
3. 【选择模型】→【进入编辑】（进入后自动禁用头像拖拽/点击）→【显示骨骼】。
4. 点击骨骼点选中，拖红/绿/蓝轴环 = 绕 X/Y/Z 旋转；拖橙色方块 = 弯曲手肘/脚踝。
5. 键盘：`Q/E` 绕X、`A/D` 绕Y、`Z/C` 绕Z、`R` 复位、`Shift`=1°、`Ctrl+Z/Y` 撤销/重做。
6. 【导入动作数据】载入 VMD/VRM 姿势；导入成功后按钮会变成【清空动作数据】，再点一次即可移除当前模型的动作数据（多人房里可用来下掉给其他角色加的动作），按钮恢复为【导入动作数据】。
7. 【导入音乐】后可让动作与音乐同步播放。面板底部【音乐微调】：偏移/音量可直接在输入框输入数值（偏移单位秒，音量单位%），也可点两侧 `-`/`+` 每步 0.05s/5%，长按两侧按钮连续调整；偏移正值表示音乐相对动作提前（`AudioSource.time = 动作时间 + 偏移`）。
8. VMD 带表情（morph）轨时自动驱动脸部；映射表在 `UserData/AvatarPoseEditor/face_map.json`，映射表缺失时使用内置默认映射。【表情编辑】【映射比例调试】可手动调表情和映射；表情切换保持 VMD 的线性变化，没有额外平滑层。

仓库内的 `UserData/AvatarPoseEditor/face_map.json` 是当前调好的 151 条映射；部署时复制到游戏目录的同名路径即可（不复制也能用内置默认映射）。

## 文件路径

| 内容 | 路径 |
|---|---|
| 数据目录 | `<游戏>\UserData\AvatarPoseEditor\` |
| 音乐临时缓存 | `<游戏>\UserData\AvatarPoseEditor\music_cache\`（导入音乐时自动生成） |

动作和音乐均通过文件对话框选择；导入音乐时会复制到纯 ASCII 临时路径再交给游戏音频加载器，避免特殊字符导致加载失败。

## 调试（仅 Debug 版）

- 按 **F11** 将当前选中模型、当前帧的原始 VMD 采样、根位移、IK 开关、重定向结果和实际骨骼变换打印到 MelonLoader 日志。
- 日志块以 `[APE-FRAME]` 开头，并以 `===== FRAME DUMP BEGIN/END =====` 包裹，便于在 `MelonLoader\Latest.log` 中搜索。
- 建议先暂停在异常帧，再按 F11。

## 编译

```powershell
# Debug 版（带日志）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# Release 版（不输出模块日志，输出到 ..\release）
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Release
```

- 工具链：.NET 11 SDK 的 `csc.dll` + `refs.rsp`（全量引用游戏 `MelonLoader\net6` + `Il2CppAssemblies` + .NET 6 共享运行时）。
- 关键参数：`-target:library -langversion:9.0 -codepage:65001`（UTF-8 源码，含日文字面量）。
- `-Release` 会定义 `APE_RELEASE`，编译期移除所有 `Log.*` 日志调用。

## 技术要点（踩坑记录）

- gogh 是 **IL2CPP 裁剪包**：`GUILayout.BeginArea` 等 IMGUI 方法、`HumanPoseHandler.GetHumanPose/SetHumanPose` 都被裁（`Method unstripping failed`）。→ 必须用 **uGUI**，且摆动作只能用「关 Animator + 写 Transform」。
- 动画播放不依赖 `AnimationClip.SetCurve`（可能被裁），改用**手动逐帧采样器**（30fps nlerp 插值写 `localRotation`）。
- 编辑时禁用头像指针碰撞：`Common.Behaviours.PointerCollisionEventProvideBehaviour`。
- 坐标换算：VMD→Unity 四元数 180° 绕 Y `(x,y,z,w)→(-x,y,-z,w)`；VRM→Unity 共轭 `(-x,-y,-z,w)`；MMD 位置 ×0.065。
- 手臂静止姿态：VMD 只存旋转增量，不存源模型静止骨骼方向。TDA 式 MMD 源模型是 A-pose（上臂/前臂约向下 37°），gogh bindpose 是 T-pose；重定向时按 TDA 参考模型的手臂段方向校正 gogh 的 W_B，否则手会整体偏高、拍手/掐腰对不上（只作用于重定向，T-pose 按钮仍为 T-pose）。
- 足尖/脚趾：MMD 的带权重脚趾变形骨是 `足先EX`，映射到 gogh 的 `LeftToes/RightToes`（若 VMD 没有 `足先EX` 轨道，退回用 `左つま先/右つま先` 驱动脚趾旋转）。`左つま先ＩＫ/右つま先ＩＫ` 在 MMD 里本来是控制脚踝（`足首`）的单骨 IK；因为 gogh 模型没有脚踝 IK 控制骨，这里按用户模型把它的位置偏移和 rotation 都映射到 gogh 的脚趾旋转骨 `LeftToes/RightToes`，不再扭脚踝（会与 MMD 原始脚掌滚转有语义差异）。足尖ＩＫ 的 rotation 是相对控制骨 local axes 的，映射前要用标准 target 骨的静止朝向共轭（`BoneMapper.ToeIkTargetRest`），否则上下会变成左右扭。
- 资源释放：音乐加载句柄在清除/重新导入时释放；已销毁模型的动作状态会自动清理；撤销栈限制 200 步。
