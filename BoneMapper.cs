using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarPoseEditor
{
    /// <summary>
    /// 骨骼名映射与坐标系换算。MMD 日文骨骼名 / VRM 1.0 名 → Unity HumanBodyBones。
    ///
    /// VMD→gogh 采用「世界空间重定向 + identity rest」：
    ///   MMD 骨骼 rest 局部旋转恒为 identity（与 mmd-for-unity 一致），
    ///   VMD 旋转翻 z（左手系→右手系）后按 MMD 父子层级累加得到世界朝向 W_mmd，
    ///   再乘 gogh 骨骼的 bindpose 世界朝向 W_B 得到 gogh 世界朝向，最后转回 local。
    /// 公式：W_gogh = W_mmd · W_B ； local = parent(W_gogh)⁻¹ · W_gogh 。
    ///
    /// 注意：VMD 只保存旋转增量，不保存源模型静止姿态的骨骼方向。TDA 式源模型是
    /// A-pose（上臂/前臂约向下 37°），而 gogh 的 bindpose 是 T-pose；若直接把 VMD
    /// 世界旋转套到 T-pose 上，手臂会整体偏高，拍手/掐腰都对不上。这里用 TDA 参考
    /// 模型的 A-pose 手臂段方向，对 gogh 重定向用的 W_B 做静止方向校正（仅手臂，
    /// 不改变 T-pose 按钮和身体/腿部）。
    /// </summary>
    public static class BoneMapper
    {
        private static readonly Dictionary<string, HumanBodyBones> MmdToHuman = new Dictionary<string, HumanBodyBones>(StringComparer.Ordinal)
        {
            { "下半身", HumanBodyBones.Hips },
            { "上半身", HumanBodyBones.Spine },
            { "上半身2", HumanBodyBones.Chest },
            { "首", HumanBodyBones.Neck },
            { "頭", HumanBodyBones.Head },
            { "左目", HumanBodyBones.LeftEye },
            { "右目", HumanBodyBones.RightEye },
            { "あご", HumanBodyBones.Jaw },
            { "左肩", HumanBodyBones.LeftShoulder },
            { "右肩", HumanBodyBones.RightShoulder },
            { "左腕", HumanBodyBones.LeftUpperArm },
            { "右腕", HumanBodyBones.RightUpperArm },
            { "左ひじ", HumanBodyBones.LeftLowerArm },
            { "右ひじ", HumanBodyBones.RightLowerArm },
            { "左手首", HumanBodyBones.LeftHand },
            { "右手首", HumanBodyBones.RightHand },
            { "左足", HumanBodyBones.LeftUpperLeg },
            { "右足", HumanBodyBones.RightUpperLeg },
            { "左ひざ", HumanBodyBones.LeftLowerLeg },
            { "右ひざ", HumanBodyBones.RightLowerLeg },
            { "左足首", HumanBodyBones.LeftFoot },
            { "右足首", HumanBodyBones.RightFoot },
            // MMD 的带权重脚趾骨是 足先EX（VRM/MMD 通用映射到 Toes）；左/右つま先 更多是 IK 目标，
            // 但如果 VMD 只带动つま先 轨道，ComputeGoghLocal 会把它作为脚趾旋转的兜底。
            { "左足先EX", HumanBodyBones.LeftToes },
            { "右足先EX", HumanBodyBones.RightToes },
            { "左親指０", HumanBodyBones.LeftThumbProximal },
            { "左親指１", HumanBodyBones.LeftThumbIntermediate },
            { "左親指２", HumanBodyBones.LeftThumbDistal },
            { "右親指０", HumanBodyBones.RightThumbProximal },
            { "右親指１", HumanBodyBones.RightThumbIntermediate },
            { "右親指２", HumanBodyBones.RightThumbDistal },
            { "左人指１", HumanBodyBones.LeftIndexProximal },
            { "左人指２", HumanBodyBones.LeftIndexIntermediate },
            { "左人指３", HumanBodyBones.LeftIndexDistal },
            { "右人指１", HumanBodyBones.RightIndexProximal },
            { "右人指２", HumanBodyBones.RightIndexIntermediate },
            { "右人指３", HumanBodyBones.RightIndexDistal },
            { "左中指１", HumanBodyBones.LeftMiddleProximal },
            { "左中指２", HumanBodyBones.LeftMiddleIntermediate },
            { "左中指３", HumanBodyBones.LeftMiddleDistal },
            { "右中指１", HumanBodyBones.RightMiddleProximal },
            { "右中指２", HumanBodyBones.RightMiddleIntermediate },
            { "右中指３", HumanBodyBones.RightMiddleDistal },
            { "左薬指１", HumanBodyBones.LeftRingProximal },
            { "左薬指２", HumanBodyBones.LeftRingIntermediate },
            { "左薬指３", HumanBodyBones.LeftRingDistal },
            { "右薬指１", HumanBodyBones.RightRingProximal },
            { "右薬指２", HumanBodyBones.RightRingIntermediate },
            { "右薬指３", HumanBodyBones.RightRingDistal },
            { "左小指１", HumanBodyBones.LeftLittleProximal },
            { "左小指２", HumanBodyBones.LeftLittleIntermediate },
            { "左小指３", HumanBodyBones.LeftLittleDistal },
            { "右小指１", HumanBodyBones.RightLittleProximal },
            { "右小指２", HumanBodyBones.RightLittleIntermediate },
            { "右小指３", HumanBodyBones.RightLittleDistal },
        };

        private static readonly Dictionary<string, HumanBodyBones> VrmToHuman = new Dictionary<string, HumanBodyBones>(StringComparer.Ordinal)
        {
            { "hips", HumanBodyBones.Hips },
            { "spine", HumanBodyBones.Spine },
            { "chest", HumanBodyBones.Chest },
            { "upperChest", HumanBodyBones.UpperChest },
            { "neck", HumanBodyBones.Neck },
            { "head", HumanBodyBones.Head },
            { "jaw", HumanBodyBones.Jaw },
            { "leftEye", HumanBodyBones.LeftEye },
            { "rightEye", HumanBodyBones.RightEye },
            { "leftShoulder", HumanBodyBones.LeftShoulder },
            { "rightShoulder", HumanBodyBones.RightShoulder },
            { "leftUpperArm", HumanBodyBones.LeftUpperArm },
            { "rightUpperArm", HumanBodyBones.RightUpperArm },
            { "leftLowerArm", HumanBodyBones.LeftLowerArm },
            { "rightLowerArm", HumanBodyBones.RightLowerArm },
            { "leftHand", HumanBodyBones.LeftHand },
            { "rightHand", HumanBodyBones.RightHand },
            { "leftUpperLeg", HumanBodyBones.LeftUpperLeg },
            { "rightUpperLeg", HumanBodyBones.RightUpperLeg },
            { "leftLowerLeg", HumanBodyBones.LeftLowerLeg },
            { "rightLowerLeg", HumanBodyBones.RightLowerLeg },
            { "leftFoot", HumanBodyBones.LeftFoot },
            { "rightFoot", HumanBodyBones.RightFoot },
            { "leftToes", HumanBodyBones.LeftToes },
            { "rightToes", HumanBodyBones.RightToes },
            { "leftThumbMetacarpal", HumanBodyBones.LeftThumbProximal },
            { "leftThumbProximal", HumanBodyBones.LeftThumbIntermediate },
            { "leftThumbDistal", HumanBodyBones.LeftThumbDistal },
            { "rightThumbMetacarpal", HumanBodyBones.RightThumbProximal },
            { "rightThumbProximal", HumanBodyBones.RightThumbIntermediate },
            { "rightThumbDistal", HumanBodyBones.RightThumbDistal },
            { "leftIndexProximal", HumanBodyBones.LeftIndexProximal },
            { "leftIndexIntermediate", HumanBodyBones.LeftIndexIntermediate },
            { "leftIndexDistal", HumanBodyBones.LeftIndexDistal },
            { "rightIndexProximal", HumanBodyBones.RightIndexProximal },
            { "rightIndexIntermediate", HumanBodyBones.RightIndexIntermediate },
            { "rightIndexDistal", HumanBodyBones.RightIndexDistal },
            { "leftMiddleProximal", HumanBodyBones.LeftMiddleProximal },
            { "leftMiddleIntermediate", HumanBodyBones.LeftMiddleIntermediate },
            { "leftMiddleDistal", HumanBodyBones.LeftMiddleDistal },
            { "rightMiddleProximal", HumanBodyBones.RightMiddleProximal },
            { "rightMiddleIntermediate", HumanBodyBones.RightMiddleIntermediate },
            { "rightMiddleDistal", HumanBodyBones.RightMiddleDistal },
            { "leftRingProximal", HumanBodyBones.LeftRingProximal },
            { "leftRingIntermediate", HumanBodyBones.LeftRingIntermediate },
            { "leftRingDistal", HumanBodyBones.LeftRingDistal },
            { "rightRingProximal", HumanBodyBones.RightRingProximal },
            { "rightRingIntermediate", HumanBodyBones.RightRingIntermediate },
            { "rightRingDistal", HumanBodyBones.RightRingDistal },
            { "leftLittleProximal", HumanBodyBones.LeftLittleProximal },
            { "leftLittleIntermediate", HumanBodyBones.LeftLittleIntermediate },
            { "leftLittleDistal", HumanBodyBones.LeftLittleDistal },
            { "rightLittleProximal", HumanBodyBones.RightLittleProximal },
            { "rightLittleIntermediate", HumanBodyBones.RightLittleIntermediate },
            { "rightLittleDistal", HumanBodyBones.RightLittleDistal },
        };

        /// <summary>
        /// MMD 骨骼父子层级（TDA 式米库 PMX 实测）。value 为父骨名，空串表示根。
        /// 用于世界空间累加 VMD 旋转。中间骨（センター/グルーブ/腰/肩P/肩C/腕捩/手捩/腰キャンセル）
        /// 不在 MmdToHuman 里，但必须在这里登记才能正确累加。
        /// </summary>
        private static readonly Dictionary<string, string> MmdParent = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "センター", "" },
            { "グルーブ", "センター" },
            { "腰", "グルーブ" },
            { "上半身", "腰" },
            { "上半身2", "上半身" },
            { "首", "上半身2" },
            { "頭", "首" },
            { "下半身", "腰" },
            { "腰キャンセル左", "下半身" },
            { "腰キャンセル右", "下半身" },
            { "左足", "腰キャンセル左" },
            { "右足", "腰キャンセル右" },
            { "左ひざ", "左足" },
            { "右ひざ", "右足" },
            { "左足首", "左ひざ" },
            { "右足首", "右ひざ" },
            { "左足D", "腰キャンセル左" },
            { "左ひざD", "左足D" },
            { "左足首D", "左ひざD" },
            // 脚趾变形骨在源模型里跟的是 D 脚链；这里没有实现 append 变换，改挂到普通脚骨，
            // 至少让脚趾随 VMD 的脚部旋转走（D 链通常没有轨道，旧写法会让脚趾基本不动）。
            { "左足先EX", "左足首" },
            { "右足D", "腰キャンセル右" },
            { "右ひざD", "右足D" },
            { "右足首D", "右ひざD" },
            { "右足先EX", "右足首" },
            { "左つま先", "左足首" },
            { "右つま先", "右足首" },
            { "左肩P", "上半身2" },
            { "右肩P", "上半身2" },
            { "左肩", "左肩P" },
            { "右肩", "右肩P" },
            { "左肩C", "左肩" },
            { "右肩C", "右肩" },
            { "左腕", "左肩C" },
            { "右腕", "右肩C" },
            { "左腕捩", "左腕" },
            { "右腕捩", "右腕" },
            { "左ひじ", "左腕捩" },
            { "右ひじ", "右腕捩" },
            { "左手捩", "左ひじ" },
            { "右手捩", "右ひじ" },
            { "左手首", "左手捩" },
            { "右手首", "右手捩" },
            { "左親指０", "左手首" },
            { "左親指１", "左親指０" },
            { "左親指２", "左親指１" },
            { "右親指０", "右手首" },
            { "右親指１", "右親指０" },
            { "右親指２", "右親指１" },
            { "左人指１", "左手首" },
            { "左人指２", "左人指１" },
            { "左人指３", "左人指２" },
            { "右人指１", "右手首" },
            { "右人指２", "右人指１" },
            { "右人指３", "右人指２" },
            { "左中指１", "左手首" },
            { "左中指２", "左中指１" },
            { "左中指３", "左中指２" },
            { "右中指１", "右手首" },
            { "右中指２", "右中指１" },
            { "右中指３", "右中指２" },
            { "左薬指１", "左手首" },
            { "左薬指２", "左薬指１" },
            { "左薬指３", "左薬指２" },
            { "右薬指１", "右手首" },
            { "右薬指２", "右薬指１" },
            { "右薬指３", "右薬指２" },
            { "左小指１", "左手首" },
            { "左小指２", "左小指１" },
            { "左小指３", "左小指２" },
            { "右小指１", "右手首" },
            { "右小指２", "右小指１" },
            { "右小指３", "右小指２" },
        };

        /// <summary>gogh 各骨骼 bindpose 世界朝向（W_B），运行时由 mesh.bindposes 标定。</summary>
        public static readonly Dictionary<HumanBodyBones, Quaternion> GoghWorld = new Dictionary<HumanBodyBones, Quaternion>();

        /// <summary>gogh 骨骼父子关系（HumanBodyBones → 父骨），运行时由 Transform.parent 反查。</summary>
        public static readonly Dictionary<HumanBodyBones, HumanBodyBones> GoghParent = new Dictionary<HumanBodyBones, HumanBodyBones>();

        public static bool TryVrm(string boneName, out HumanBodyBones h)
        {
            return VrmToHuman.TryGetValue(boneName, out h);
        }

        /// <summary>MMD 旋转 → Unity 旋转：180° 绕 Y（翻转 x 与 z）。MMD 左手系 X=左/Z=朝观察者，Unity 右手系 X=右/Z=朝屏幕内。</summary>
        public static Quaternion MmdToUnityQuat(Quaternion q)
        {
            return new Quaternion(-q.x, q.y, -q.z, q.w);
        }

        /// <summary>
        /// 标准 MMD 左/右つま先ＩＫ 的静止世界朝向（TDA / Default PMX 的 bone axis，已转换到 Unity 坐标）。
        /// VMD 里的足尖ＩＫ rotation 是相对这根控制骨自身的 local axes，不是直接的世界轴；
        /// 例如约 102° 的 local Y 旋转要共轭到世界 X 才是脚趾上下（而不是左右扭）。
        /// </summary>
        public static readonly Quaternion ToeIkTargetRest = new Quaternion(-0.501004f, -0.498849f, -0.501148f, 0.498994f);

        /// <summary>VRM→Unity 四元数：共轭 (x,y,z,w) → (-x,-y,-z,w)。</summary>
        public static Quaternion VrmToUnity(Quaternion q)
        {
            return new Quaternion(-q.x, -q.y, -q.z, q.w);
        }

        /// <summary>MMD 位置 → Unity 的缩放。标准是 0.08（1 MMD 单位 = 8cm），但 gogh 骨骼偏小，用 0.065 让足IK 步幅/センター 位移匹配 gogh 的身材（可调）。</summary>
        public const float MmdScale = 0.065f;

        /// <summary>MMD 位置 → Unity：180° 绕 Y（翻转 x 与 z）并缩放 MmdScale。</summary>
        public static Vector3 MmdPosToUnity(Vector3 p)
        {
            return new Vector3(-p.x, p.y, -p.z) * MmdScale;
        }

        /// <summary>
        /// 标定 gogh：记录每根骨骼的 bindpose 世界朝向 W_B 与父子关系。
        /// </summary>
        public static void SetupRetarget(Dictionary<HumanBodyBones, Quaternion> goghWorld, Dictionary<HumanBodyBones, HumanBodyBones> goghParent)
        {
            GoghWorld.Clear();
            GoghParent.Clear();
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in goghWorld)
            {
                GoghWorld[kv.Key] = kv.Value;
            }
            foreach (KeyValuePair<HumanBodyBones, HumanBodyBones> kv in goghParent)
            {
                GoghParent[kv.Key] = kv.Value;
            }
        }

        /// <summary>
        /// 把 gogh 手臂骨的 W_B 校正到 TDA 式源模型的 A-pose 静止段方向。
        /// 源方向来自 TDA PMX 静止位置（左/右：肩→上臂、上臂→肘、肘→腕、腕→中指根），
        /// 已换算到 gogh 的 root-local（MMD X/Z 翻转）坐标。
        /// 只改重定向用 GoghWorld，不改 _bindPoseLocal，所以 T-pose 按钮仍是原 T-pose。
        /// </summary>
        public static void ApplyArmAposeCorrection(Dictionary<HumanBodyBones, Quaternion> world, Dictionary<HumanBodyBones, Vector3> bindPositions)
        {
            ApplyArmApose(world, bindPositions, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, new Vector3(-0.96864f, -0.24808f, -0.01353f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, new Vector3(-0.79422f, -0.60751f, -0.01203f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, new Vector3(-0.79627f, -0.60467f, 0.01825f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, new Vector3(-0.79950f, -0.59768f, 0.05988f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, new Vector3(0.96864f, -0.24808f, -0.01353f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, new Vector3(0.79422f, -0.60751f, -0.01203f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, new Vector3(0.79627f, -0.60467f, 0.01825f));
            ApplyArmApose(world, bindPositions, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, new Vector3(0.79950f, -0.59768f, 0.05988f));
        }

        private static void ApplyArmApose(Dictionary<HumanBodyBones, Quaternion> world, Dictionary<HumanBodyBones, Vector3> bindPositions,
            HumanBodyBones bone, HumanBodyBones child, Vector3 sourceDirection)
        {
            if (world == null || bindPositions == null) return;
            if (!world.TryGetValue(bone, out Quaternion w)) return;
            if (!bindPositions.TryGetValue(bone, out Vector3 p0) || !bindPositions.TryGetValue(child, out Vector3 p1)) return;
            Vector3 targetDirection = p1 - p0;
            if (targetDirection.sqrMagnitude < 1e-8f) return;
            targetDirection.Normalize();
            Quaternion fix = Quaternion.FromToRotation(targetDirection, sourceDirection.normalized);
            world[bone] = fix * w;
            Log.Msg("[APE] arm A-pose fix " + bone + " angle=" + Quaternion.Angle(Quaternion.identity, fix).ToString("F1")
                + " targetDir=" + targetDirection + " sourceDir=" + sourceDirection);
        }

        /// <summary>
        /// 把 VMD 采样到的「MMD 骨骼名 → 局部旋转（原始，未翻 z）」重定向成 gogh 的 local 旋转。
        /// 世界空间重定向 + identity rest，无需逐骨硬编码朝向。
        /// </summary>
        public static Dictionary<HumanBodyBones, Quaternion> ComputeGoghLocal(Dictionary<string, Quaternion> mmdLocal)
        {
            // 1) 沿 MMD 层级累加世界朝向（翻 z 每个局部旋转）
            Dictionary<string, Quaternion> mmdWorld = new Dictionary<string, Quaternion>();
            foreach (KeyValuePair<string, string> kv in MmdParent)
            {
                AccumulateWorld(kv.Key, mmdLocal, mmdWorld);
            }
            // 兜底：有些 VMD 骨不在 MmdParent（如グルーブ），也累加一次
            foreach (KeyValuePair<string, Quaternion> kv in mmdLocal)
            {
                if (!mmdWorld.ContainsKey(kv.Key))
                {
                    AccumulateWorld(kv.Key, mmdLocal, mmdWorld);
                }
            }

            // 2) 映射到 gogh 世界朝向：W_gogh = W_mmd · W_B
            Dictionary<HumanBodyBones, Quaternion> goghWorld = new Dictionary<HumanBodyBones, Quaternion>();
            foreach (KeyValuePair<string, HumanBodyBones> kv in MmdToHuman)
            {
                if (!mmdWorld.TryGetValue(kv.Key, out Quaternion mw)) continue;
                if (!GoghWorld.TryGetValue(kv.Value, out Quaternion wb)) continue;
                goghWorld[kv.Value] = mw * wb;
            }

            // 脚趾兜底：有些 VMD 没有 足先EX 轨道，只把脚趾骨叫 つま先。没有 足先EX 时用它。
            if (!goghWorld.ContainsKey(HumanBodyBones.LeftToes) && mmdLocal.ContainsKey("左つま先")
                && mmdWorld.TryGetValue("左つま先", out Quaternion leftToeWorld)
                && GoghWorld.TryGetValue(HumanBodyBones.LeftToes, out Quaternion leftToeBind))
            {
                goghWorld[HumanBodyBones.LeftToes] = leftToeWorld * leftToeBind;
            }
            if (!goghWorld.ContainsKey(HumanBodyBones.RightToes) && mmdLocal.ContainsKey("右つま先")
                && mmdWorld.TryGetValue("右つま先", out Quaternion rightToeWorld)
                && GoghWorld.TryGetValue(HumanBodyBones.RightToes, out Quaternion rightToeBind))
            {
                goghWorld[HumanBodyBones.RightToes] = rightToeWorld * rightToeBind;
            }

            // 3) 转回 local：local = parent(W_gogh)⁻¹ · W_gogh
            Dictionary<HumanBodyBones, Quaternion> result = new Dictionary<HumanBodyBones, Quaternion>();
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in goghWorld)
            {
                HumanBodyBones b = kv.Key;
                if (GoghParent.TryGetValue(b, out HumanBodyBones pb) && goghWorld.TryGetValue(pb, out Quaternion pw))
                {
                    result[b] = Quaternion.Inverse(pw) * kv.Value;
                }
                else
                {
                    result[b] = kv.Value;
                }
            }
            return result;
        }

        private static Quaternion AccumulateWorld(string name, Dictionary<string, Quaternion> mmdLocal, Dictionary<string, Quaternion> cache)
        {
            if (cache.TryGetValue(name, out Quaternion cached))
            {
                return cached;
            }
            Quaternion local = Quaternion.identity;
            if (mmdLocal.TryGetValue(name, out Quaternion raw))
            {
                local = MmdToUnityQuat(raw);
            }
            if (MmdParent.TryGetValue(name, out string parent) && !string.IsNullOrEmpty(parent))
            {
                cache[name] = AccumulateWorld(parent, mmdLocal, cache) * local;
            }
            else
            {
                cache[name] = local;
            }
            return cache[name];
        }
    }
}
