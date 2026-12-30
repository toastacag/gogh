# AvatarPoseEditor 0.9.0（UI 重构 + 名字识别 + 镜头整合）

> 源码已从反编译重建切换为官方分文件源码（`AvatarLocator/BoneMapper/GameReflect/Log/Main/NativeFileDialogs/NativeUi/PoseEditor/Ui/VmdParser/VrmPoseParser`），
> 我们的改动放在 `PoseEditor.FaceRetarget.cs`（partial）+ `FaceExpressionPatch.cs` / `DirectFaceDriver.cs` / `MmdSkeleton.cs` / `RetargetConfig.cs`。

## 特别鸣谢

- **tototoasta**：AvatarPoseEditor 0.7.0 原作者（本工程由其 DLL 反编译重建）。
- **伞（luminelcy）**：本版本绝大部分底层能力的作者，具体包括：
  - **镜头导入**：VMD 相机段的完整解析与播放——`VmdParser` 新增相机关键帧解析与 `SampleCamera`（位置/旋转/距离/FOV 按贝塞尔曲线插值）；新增 `PoseEditor.Camera.cs`（`StageCameraState` 接管/还原主相机，禁用 `CinemachineBrain` 与 `RoomCameraController`，MMD→Unity 相机坐标换算，透视/正交与 FOV 支持，相机比例/绑定/偏移持久化）；`NativeFileDialogs.OpenCameraFile` 文件对话框；`RetargetConfig` 相机字段；`Il2CppCinemachine` 引用。
  - **表情操作**：绕过 `AvatarBlendShapeProxy` 的直控表情驱动——`DirectFaceDriver` 的形变 Group/IsNotExclusive 元数据；`FaceExpressionPatch`（`MmdFaceMap`）的 VMD morph → Gogh blendshape 映射；`PoseEditor.Face` 直接写 `SkinnedMeshRenderer` 权重（同组互斥规则）；手动表情面板、映射比例调试、morph 编辑器、形变选择器与各类静态预览（`FaceMap`/`FacePicker`/`Preview`）；`FaceShapeMeta` 的 111 个逻辑形变元数据。
  - **虚拟控件映射的骨骼修复**：MMD 虚拟骨架重定向——`BoneMapper` 的 MMD→Gogh 骨骼映射、静止位置标定、手指铰链；`MmdSkeleton` 的虚拟 MMD 骨架正向运动学；`PoseEditor.Retarget` 的四肢 IK 重定向、旋转死区/角度限幅、位置映射、惯性、手臂避让、地板约束与关节轴限幅；`RetargetConfig` 的配置持久化。

## 本次更新（UI 与名字识别）

在伞的底层能力之上，本次做了 UI 与交互层的重构与增强：

- **底部停靠式主面板**：模型操作 / 镜头 / 骨骼 / 表情 / 音乐 五个可折叠小窗，标签页切换，默认收起；面板外提供拖动把手与退出按钮。
- **镜头控件整合进 UI**：新增「镜头」窗（导入镜头/清空、绑定开关、播放镜头、比例、Y 偏移），并接入底部布局。
- **模型选择下拉栏**：移到模型操作面板右侧、宽度减半；展开时右侧已展开的小窗自动向右避让；按名字排序、本地/主角优先。
- **名字识别**：单机房读取 `CustomAvatarNameVariable.AvatarName` 模型名；联机房按 SteamID 读取 `ISubAvatarInfoGetter.GetAvatarName`（含自定义 JSON 兜底 `TryGetAvatarName`）；本地玩家按 `SteamUser.GetSteamID` 定位并以相同方式读取模型名，兜底 Steam 昵称。
- **音乐**：新增音量调节，以及偏移/音量的长按连续步进。
- 其他细节：下拉栏与标签页的尺寸/对齐、面板拖动边界、折叠交互等修复。

# AvatarPoseEditor 0.7.1（重建 + MMD 表情支持）

原版 0.7.0 由 tototoasta 编写，无源码。本工程由 `AvatarPoseEditor.dll`（0.7.0）反编译重建（ILSpy），
保留全部原有功能（摆姿势 / 骨骼编辑 / VMD 播放 / 音乐同步 / 多模型等），并新增 **VMD 表情（morph）支持** 与 **手动表情面板**。

- 原始 DLL 备份：`backup/AvatarPoseEditor.0.7.0.original.dll`
- 构建输出：`bin/Debug/net6.0/AvatarPoseEditor.dll`（已部署到游戏 `Mods/`）

## 1. 表情驱动：绕过 proxy，直接写 SkinnedMeshRenderer 权重

原版经 `AvatarBlendShapeProxy` 的 `SyncBlendShapeValue` 会把同组（Group）权重做优先级/互斥归一化，
导致眨眼被同组基础眼型分摊（幅度小）、口型与嘴型在优先级间跳变。现在改为直接驱动：

- 激活时保存每个 `SkinnedMeshRenderer` 的 blendshape 当前权重作为基线，**禁用 `AvatarBlendShapeProxy`**（不再被它每帧覆盖）。
- 每帧按 `DirectFaceDriver.cs` 里的 prefab 元数据（`AvatarBlendShape[]` 的 Group / IsNotExclusive）自行合成：
  - 目标形变直接取绝对权重（0~100），不再做优先级缩放；
  - 同组中只要驱动了互斥形变，就把该组其余互斥形变的基础权重置 0（非互斥的修饰形变保留并叠加）；
  - 驱动结束后 `SkinnedMeshRenderer.SetBlendShapeWeight` 直写，只在值变化时写。
- 退出编辑/清空动作/手动清零时逐个还原基线权重并重新启用 proxy。
- 与 Animator 完全独立（编辑模式关闭 Animator 仍工作）。

### VMD 表情：MMD morph → Gogh blendshape 直映射

VMD morph 段解析为 `MorphFrames / MorphTracks`，`VmdParser.SampleMorphs` 线性插值（clamp 0~1），
`ApplyVmdFrame` 同帧调用 `MmdFaceMap.Build` 得到 blendshape 名 → 0~100，交给上述直控驱动写入。

映射表在 `FaceExpressionPatch.cs`（`MmdFaceMap`）：

| MMD morph | Gogh blendshape（比例） |
|---|---|
| あ / あ２ / ワ / 大口 / 叫び | FACE_LIPSYNC_A |
| い | FACE_LIPSYNC_I |
| う | FACE_LIPSYNC_U |
| え / えー | FACE_LIPSYNC_E |
| お | FACE_LIPSYNC_O |
| まばたき | FACE_EYE_Close |
| ウィンク / ウィンク左 / ウィンク２ | FACE_EYE_Close + FACE_EYE_Close_L |
| ウィンク右 / ウィンク２右 | FACE_EYE_Close + FACE_EYE_Close_R |
| 笑い | FACE_EYE_Smile + FACE_MOUTH_Smile + BROWS_Surprise |
| 大笑い | FACE_EYE_Smile + FACE_MOUTH_Smile_Open + BROWS_Surprise |
| にっこり / にこり / にこり2 | FACE_EYE_Smile(0.8) + FACE_MOUTH_Smile |
| にやり / にやり２ / 口角上げ | FACE_MOUTH_Smile |
| なごみ | FACE_EYE_Smile(0.5) + FACE_MOUTH_Smile(0.8) |
| 笑い目 | FACE_EYE_Smile |
| 口角下げ | FACE_MOUTH_Sulk |
| 口横広げ | FACE_MOUTH_Wide |
| 怒り / 怒る | FACE_EYE_Gallant + BROWS_Anger |
| 真面目 | FACE_EYE_Gallant(0.8) |
| 困る / 悲しい | FACE_EYE_Droop + BROWS_Trouble |
| びっくり | FACE_EYE_Bank + FACE_MOUTH_Small + BROWS_Form |
| じと目 | FACE_EYE_Jitome_UP |
| 上 / 上左 / 上右 | EYE_Iris_Up |
| 下 / 下左 / 下右 | EYE_Iris_Down |
| 瞳小 / 瞳大 | EYE_Iris_Small / EYE_Iris_Wide |

未映射：`照れ`、`涙`、`星目`、`見開き`、`怒り口`、`眉太` 等（Gogh 无对应 blendshape）。

## 2. 手动表情面板（逐 blendshape 直控）

主面板「表情编辑」打开右侧子面板：4 页 × 9 行共 36 个常用 blendshape（口型 A/E/I/O/U、嘴型、眼型、
眉、瞳），每行 `- / 数值 / +`（0~100，步进 10，可输入），上一页/下一页切换，「清除全部」清零。

- 手动值写入 `ModelMotion.ManualDirect`（blendshape 全名 → 权重），与 VMD 直映合并，同名 blendshape 手动优先。
- 直接走 `SkinnedMeshRenderer` 直控，同样不受 proxy 归一化影响；每模型独立保存。

## 3. 映射比例调试面板

主面板「映射比例调试」打开第三个子面板（分页 9 条/页）：列出全部 `MMD morph → Gogh blendshape` 映射对（共 72 条），
每行 `- / 数值 / +` 调整该条的 Scale（0~10，步进 0.1，可直接输入）。改动实时重算当前已导入 VMD 的权重并立即生效；
自动保存到 `UserData/AvatarPoseEditor/face_scales.json`（启动/打开面板时自动读回），「重置」恢复默认并写回文件。
**静态预览（试1 / 试0）**：每行末尾「试1」按钮会把该条映射按 `morph=1 × Scale` 直接作用到当前角色脸上（隔离 VMD 与手动表情，
只显示这一条），同时改 Scale 会实时重算权重；再点「试0」回到 0。底部状态行显示当前预览的 Scale / 最终权重（0~100）。
退出编辑/退出面板/切模型时自动关闭预览。这样无需播放 VMD 就能逐条看形变效果并调比例。

调好后可直接把 `face_scales.json` 发给我，把数值烘进 `FaceExpressionPatch.cs` 的 DefaultScale。

## 4. 重定向（比例/变形）：虚拟 MMD 骨架 + 四肢 IK

标准 MMD 骨架（`MmdSkeleton.cs`，静止偏移来自 `VMDサイジング用ボーン.pmx`）每帧按 VMD 的 FK 旋转/位移做正向运动学：
- 腿：`左/右足ＩＫ` 位置轨（相对第 0 帧的位移 × 比例）作为脚踝目标，放在 Gogh 静止脚位上的偏移；
- 臂：手相对肩的 MMD 向量（×比例）作为手目标，锚定在 Gogh 当前上臂位置；
- Gogh 端用位置法两骨 IK（`SolveTwoBoneIK` 已改为关节位置求解，不再假设骨骼本地 +Y 为骨轴）追踪目标，
  肘/膝极点取虚拟 MMD 肘/膝方向，手/脚世界朝向按 MMD FK 世界旋转 × Gogh bind 朝向 覆盖；
- 比例默认自动测量（Gogh 踝高 / MMD 足ＩＫ静止高度 ≈ 0.0729），手臂/腿 IK 权重 0~1 可与 FK 混合；
- 配置存 `UserData/AvatarPoseEditor/retarget.json`。

主面板「重定向调试」面板：比例 Scale（默认自动，可手动改）、手臂 IK、腿部 IK 权重、自动比例开关、重置。
改动即时重算当前已导入 VMD 的当前帧，便于对比 FK 与 IK 效果。

### 旋转死区 / 范围压缩（`retarget.json`）

发生在旋转重定向输出层（对每根骨头的 `restLocal⁻¹ · q` 求角 θ 并重映射后乘回 `restLocal`）：
- `DeadZoneDeg`（默认 2.5°）：θ ≤ 死区 → 归零；
- `DeadZoneEndDeg`（默认 5°）：死区到该角度之间 smoothstep 平滑淡入；
- `AngleGain`（默认 1.0）：增益；
- `MaxAngleDeg`（默认 150°）：超过 85% 后指数软饱和到上限；
- 内置按部位修正：手指 ×0.8、肩 ×1.6 且 ×0.95、脊柱/颈/头 ×0.8 且上限 ≤100°、髋上限 ≤120°；
- `BoneOverrides` 可按骨骼名覆盖（`HumanBodyBones` 枚举名，如 `"LeftUpperArm": {"DeadZoneDeg": 4, "MaxAngleDeg": 130}`）。

IK 默认权重为 0（走原逻辑）；重定向调试面板可拉开对比。

## 5. 数据驱动表情直控（face_map.json）

- 手动「表情编辑」面板现在列出**全部 111 个模型形变**（前 36 个常用表情+其余全部，13 页 ×9 行），
  直接写 SkinnedMeshRenderer 权重，可 `- / 数值 / +` 自由手控。
- 「映射比例调试」面板改为可编辑映射表（不再只是改比例）：
  - 每行：morph → 形变、Scale +/输入、`试1/试0` 静态预览、`删`；
  - 底部「新增映射」：`选morph`（标准 MMD morph 列表 + 当前 VMD 里出现的所有 morph 名）→ `选形变`（全部 111 个模型形变）→ 比例 → `添加`；
  - `重置` 恢复默认 Scale；`默认映射` 恢复内置 72 条默认绑定；
  - 全部绑定与 Scale 保存到 `UserData/AvatarPoseEditor/face_map.json`（自动加载；文件不存在时用内置默认 +
    兼容读取旧的 `face_scales.json` 比例）。
- VMD 播放时直接按 `face_map.json`：VMD morph 权重 × Scale × 100 相加到目标形变（0~100 clamp），
  同组互斥规则由直控驱动处理。

### 形变动作预览

- 「表情编辑」面板每行新增 `试1/试0`：单击把该 Gogh 形变按权重 100 单独作用到角色脸上（隔离 VMD 与其他表情），
  再点回到 0；直接改数值/`+`/`-` 也会实时预览。
- 「映射比例调试」→「选形变」列表每行右侧也有 `试` 按钮：点一下立即预览该形变（权重 100），
  可逐行点着看哪个最像目标动作；选中目标或关闭选择器时自动结束预览。
- 所有形变预览都走同一套直控驱动（临时禁用 proxy 写 renderer，结束后恢复）。

## 6. 重定向/死区：默认停用

`retarget.json` 中 `ArmIkWeight=0, LegIkWeight=0`（走原旋转重定向 + 原足 IK + 原 0.065 根位移），
`DeadZoneEnabled=false`（跳过角度死区/限幅）。代码全部保留：把权重拉到 1 / 打开 `DeadZoneEnabled` 即可重新启用调参。

## 7. 多映射预设 + 整条 morph 组合预览

- `face_map.json` 升级为多预设结构：
  ```json
  { "Active": "默认", "Presets": [ { "Name": "默认", "Bindings": [ {"Morph":"笑い","BlendShape":"...","Scale":1,"DefaultScale":1} ] }, ... ] }
  ```
  旧版单列表格式（`Bindings` 顶层）仍兼容读取。
- 「映射比例调试」面板顶部新增预设栏：`< 预设名 (n/m) > 新建 删`
  - `<` / `>` 切换预设；`新建` 复制当前预设为新预设（自动命名「预设2/3…」，可在 json 改名）；`删` 删除当前预设（至少保留 1 个）；
  - 每套预设独立维护绑定与 Scale，切换立即生效并保存。
- 同一 VMD morph 可以绑定多个 Gogh 形变（多条 binding，播放时按 Scale×100 相加，clamp 100）。
- 映射列表每行的 `试1/试0` 改为**整条 morph 组合预览**：把该 morph 的所有绑定按 Scale 合成后一次性作用到脸上
  （morph=1），同一 morph 的所有行同时显示 `试0`；底部信息行显示组合结果（如 `笑い → 眼笑 80 + 嘴笑 100 + 眉惊 100`）。
  调任一行的 Scale 时若正在预览该 morph，会实时重算组合。
- 「表情编辑」面板的 `试1/试0` 仍是单形变 100 隔离预览；「选形变」列表的 `试` 也是单形变预览。

### 按 Gogh 形变名前缀分类

「表情编辑」和「选形变」选择器都加了**类别切换** `<类  类别: 名称 (k/n)  类>`，按 Gogh 自己的字段名分组，不再把 111 个形变一路翻 13 页：

- 常用（36 个高频表情）
- 口型 LIPSYNC（`FACE_LIPSYNC_*`）
- 嘴型 MOUTH（`FACE_MOUTH_*`）
- 眼型 EYE（`FACE_EYE_*`、`EYE_EYE_*`）
- 眉 BROWS（`BROWS_*`）
- 虹膜/瞳孔 IRIS（`EYE_Iris_*`、`EYE_Pupil_*`、`EYE_Iris_Pupil_*`）
- 睫毛/高光 LASH（`EYE_Eyelash_*`、`EYE_EyeHighlight_*`）
- 牙 TOOTH / 胡须 BEARD / 体型 BODY / 腮红 CHEEK / 其他 OTHERS（`OTHERS_*`）

每个类别内部仍按 9 行一页分页；选择器里每行照旧带 `试` 单形变预览。

### 一对多编辑（morph 列表 + morph 编辑器）

- 映射面板列表现在按 **VMD morph** 聚合，一行一个 morph：`morph  (N 形变)` + `试1`（整组组合预览）+ `编辑` + `删`（删整条 morph）。
- 点「编辑」打开 morph 编辑器面板（标题 `编辑 morph: 名称`）：
  - 上方列表是该 morph 当前绑定的所有 Gogh 形变，每行 `形变名 | - | Scale | + | 删`，可单独调比例或删掉某个形变；
  - 底部「选形变」→ 从 111 个形变里挑一个（带 `试` 单独预览）→ 比例 → `添加`，可反复添加任意多个 Gogh 形变；
  - 右上 `试1/试0` 按该 morph 的全部形变合并结果（morph=1）预览，改任一行的 Scale 时实时重算。
- 映射面板底部「新增映射」仍可快速新建 morph→形变；会归到对应 morph 行下。
- 修复了上一版行/页控件重叠：表情编辑行 y=-74、映射行 y=-104 之前写反导致覆盖；模型列表弹窗也移到主面板下方不再压住表情面板。
- 所有面板（含 morph 编辑器）顶部标题栏可拖动。

## 8. 面板拖动与布局

所有面板（主面板、表情编辑、映射比例调试、重定向调试、选择器）均可按住**顶部标题栏**拖动，
拖动范围限制在屏幕内；面板宽度已加宽（表情 320 / 映射 420 / 重定向 300 / 选择器 340）避免控件和长形变名重叠，
并且鼠标在任意面板上时不会误触骨骼/旋转环操作。初始布局：主面板 20，表情 360，映射 780，重定向/选择器 1320（1920 参考宽）。

## 已知局限

- VMD 插值曲线（贝塞尔）仍按线性插值处理（原版行为）。
- 直控模式下 proxy 被禁用期间，游戏自身的表情快捷键/面捕输入不生效（退出即恢复）。
- `上/下`（视线）暂映射到 `EYE_Iris_Up/Down`；如观感不对可改 `FaceExpressionPatch.cs` 对应常量。
- 各映射比例可在 `FaceExpressionPatch.cs` 调整；也可用手动面板现场找合适权重后写回映射表。

## 构建

```bash
dotnet build
```

引用游戏目录 `MelonLoader/net6` 与 `MelonLoader/Il2CppAssemblies` 下的 MelonLoader / Il2CppInterop / 游戏 interop 程序集。

## 源码目录与依赖方向

```
Core/Game/   AvatarLocator.cs  GameReflect.cs        namespace AvatarPoseEditor（跨层基础设施）
Core/UI/     NativeUi.cs  Ui.cs  NativeFileDialogs.cs
Main.cs  Log.cs
MMDLoader/   VmdParser.cs  VrmPoseParser.cs  BoneMapper.cs  MmdSkeleton.cs
             FaceExpressionPatch.cs  RetargetConfig.cs      namespace AvatarPoseEditor.MMDLoader
Editor/      PoseEditor.cs（核心状态/定位/编辑模式/撤销）  namespace AvatarPoseEditor.Editor
             PoseEditor.UI.cs（主面板/入口按钮/面板拖动/命中）
             PoseEditor.Overlay.cs（骨骼点+旋转环绘制/鼠标键盘拾取）
             PoseEditor.Edit.cs（旋转/瞄准拖拽、遮挡交互禁用）
             PoseEditor.Motion.cs（VMD 导入/跳帧/播放/ApplyVmdFrame）
             PoseEditor.Music.cs（音乐导入/同步/缓存）
             PoseEditor.Face.cs（表情直控驱动 + 手动表情面板 + 分类）
             PoseEditor.FaceMap.cs（映射预设 / morph 列表 / morph 编辑器）
             PoseEditor.FacePicker.cs（morph/形变选择器 + 分类）
             PoseEditor.Preview.cs（整条 morph 组合预览 / 单形变预览）
             PoseEditor.Retarget.cs（虚拟骨架 IK 重定向 / 死区 / 重定向面板）
             DirectFaceDriver.cs（形变 Group 元数据）
```

依赖单向：`Editor → MMDLoader`；`MMDLoader` 只依赖 Unity 数学类型，不引用 Editor/Core/游戏 interop。
`Main → Editor`；`Core` 只依赖自身公共能力（Log 等）。`build.ps1` 已改为递归编译子目录（排除 obj/bin/_decompiled_backup）。

