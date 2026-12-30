using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarPoseEditor.MMDLoader
{
    /// <summary>
    /// 骨骼名映射与坐标系换算。MMD 日文骨骼名 / VRM 1.0 名 → Unity HumanBodyBones。
    ///
    /// VMD→gogh 采用「世界空间重定向 + identity rest」：
    ///   MMD 骨骼 rest 局部旋转恒为 identity（与 mmd-for-unity 一致），
    ///   VMD 旋转翻 z（左手系→右手系）后按 MMD 父子层级累加得到世界朝向 W_mmd，
    ///   再乘 gogh 骨骼的 bindpose 世界朝向 W_B 得到 gogh 世界朝向，最后转回 local。
    /// 公式：W_gogh = W_mmd · W_B ； local = parent(W_gogh)⁻¹ · W_gogh 。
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
            { "左つま先", HumanBodyBones.LeftToes },
            { "右つま先", HumanBodyBones.RightToes },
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
            { "左つま先", "左足首" },
            { "右つま先", "右足首" },
            { "左足D", "腰キャンセル左" },
            { "左ひざD", "左足D" },
            { "左足首D", "左ひざD" },
            { "左足先EX", "左足首D" },
            { "右足D", "腰キャンセル右" },
            { "右ひざD", "右足D" },
            { "右足首D", "右ひざD" },
            { "右足先EX", "右足首D" },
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

        /// <summary>gogh 各骨骼静止位置（AvatarRoot 本地空间），运行时由 mesh.bindposes 标定，供位置映射用。</summary>
        public static readonly Dictionary<HumanBodyBones, Vector3> GoghRestPos = new Dictionary<HumanBodyBones, Vector3>();

        /// <summary>gogh 骨骼父子关系（HumanBodyBones → 父骨），运行时由 Transform.parent 反查。</summary>
        public static readonly Dictionary<HumanBodyBones, HumanBodyBones> GoghParent = new Dictionary<HumanBodyBones, HumanBodyBones>();

        /// <summary>静止时各骨骼在 gogh 本地空间的旋转（Gogh T-pose bindpose），供历史逻辑使用。</summary>
        public static readonly Dictionary<HumanBodyBones, Quaternion> RestLocal = new Dictionary<HumanBodyBones, Quaternion>();

        /// <summary>MMD 零旋转（A-pose 对齐后）时的 gogh 局部静止旋转，关节面板的限幅零点。</summary>
        public static readonly Dictionary<HumanBodyBones, Quaternion> RestAlignedLocal = new Dictionary<HumanBodyBones, Quaternion>();

        /// <summary>MMD 零旋转时该骨在 AvatarRoot 局部空间的对齐朝向（RestAlign × W_B）。</summary>
        public static readonly Dictionary<HumanBodyBones, Quaternion> RestAlignedWorld = new Dictionary<HumanBodyBones, Quaternion>();

        /// <summary>手指骨（含拇指）在 delta 局部坐标系里的弯曲轴（由静止骨方向与手掌朝下法线算出）。</summary>
        public static readonly Dictionary<HumanBodyBones, Vector3> FingerHingeLocal = new Dictionary<HumanBodyBones, Vector3>();

        public static readonly Dictionary<HumanBodyBones, Vector3> FingerDirLocal = new Dictionary<HumanBodyBones, Vector3>();

        public static readonly Dictionary<HumanBodyBones, Vector3> FingerPalmLocal = new Dictionary<HumanBodyBones, Vector3>();


        // MMD 标准骨架是 A-pose（手指沿手臂向下倾斜约 36.4°，拇指另有自己的倾斜），Gogh 是 T-pose（手指水平）。
        // 这组旋转把 Gogh 手部 rest 朝向映射到 MMD 标准 rest 朝向；手指的 MMD 局部旋转必须先按 R⁻¹ q R 共轭，
        // 否则旋转轴仍停在 MMD 的 A-pose 手部坐标系里，手指就会绕偏掉的轴弯。
        private static readonly Quaternion FingerRestAlignL = new Quaternion(0.0154f, 0.0051f, 0.3123f, 0.9498f);
        private static readonly Quaternion FingerRestAlignR = new Quaternion(0.0154f, -0.0051f, -0.3123f, 0.9498f);
        private static readonly Quaternion ThumbRestAlignL = new Quaternion(0.019f, -0.0516f, 0.3286f, 0.9429f);
        private static readonly Quaternion ThumbRestAlignR = new Quaternion(0.019f, 0.0516f, -0.3286f, 0.9429f);

        private static Quaternion GetFingerRestAlign(HumanBodyBones bone)
        {
            int num = (int)bone;
            bool left = num < 39; // LeftThumbProximal(24)..LeftLittleDistal(38)
            bool thumb = (num >= 24 && num <= 26) || (num >= 39 && num <= 41);
            if (thumb)
            {
                return left ? ThumbRestAlignL : ThumbRestAlignR;
            }
            return left ? FingerRestAlignL : FingerRestAlignR;
        }

        /// <summary>
        /// MMD 标准骨架是 A-pose（整条手臂+手掌沿水平向下约 36° 倾斜），Gogh 是 T-pose。
        /// 对肩/上臂/前臂/手/手指统一在目标世界朝向上乘上这个 rest 对齐旋转，
        /// 让 VMD 的 0 姿态和动作方向与标准 MMD 模型一致（之前只对齐了手指，手臂会整体差几十度）。
        /// </summary>
        /// <summary>暴露给位置映射 IK 使用的手部/上肢 rest 对齐旋转。</summary>
        public static Quaternion RestAlignFor(HumanBodyBones bone)
        {
            return GetUpperLimbRestAlign(bone);
        }

        private static Quaternion GetUpperLimbRestAlign(HumanBodyBones bone)
        {
            switch (bone)
            {
            case HumanBodyBones.LeftShoulder:
            case HumanBodyBones.LeftUpperArm:
            case HumanBodyBones.LeftLowerArm:
            case HumanBodyBones.LeftHand:
                return FingerRestAlignL;
            case HumanBodyBones.RightShoulder:
            case HumanBodyBones.RightUpperArm:
            case HumanBodyBones.RightLowerArm:
            case HumanBodyBones.RightHand:
                return FingerRestAlignR;
            default:
                if (IsFinger(bone))
                {
                    return GetFingerRestAlign(bone);
                }
                return Quaternion.identity;
            }
        }

        public static bool TryVrm(string boneName, out HumanBodyBones h)
        {
            return VrmToHuman.TryGetValue(boneName, out h);
        }

        private static Dictionary<HumanBodyBones, string> _humanToMmd;

        /// <summary>Gogh HumanBodyBones → 对应 MMD 标准骨骼名（反向查 MmdToHuman）。</summary>
        public static bool TryGetMmdName(HumanBodyBones bone, out string mmdName)
        {
            if (_humanToMmd == null)
            {
                Dictionary<HumanBodyBones, string> map = new Dictionary<HumanBodyBones, string>();
                foreach (KeyValuePair<string, HumanBodyBones> kv in MmdToHuman)
                {
                    if (!map.ContainsKey(kv.Value))
                    {
                        map[kv.Value] = kv.Key;
                    }
                }
                _humanToMmd = map;
            }
            return _humanToMmd.TryGetValue(bone, out mmdName);
        }

        /// <summary>MMD 旋转 → Unity 旋转：180° 绕 Y（翻转 x 与 z）。MMD 左手系 X=左/Z=朝观察者，Unity 右手系 X=右/Z=朝屏幕内。</summary>
        public static Quaternion MmdToUnityQuat(Quaternion q)
        {
            return new Quaternion(-q.x, q.y, -q.z, q.w);
        }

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
        /// <summary>保存 gogh 静止骨骼位置（AvatarRoot 本地空间）。</summary>
        public static void SetupRestPositions(Dictionary<HumanBodyBones, Vector3> restPos)
        {
            GoghRestPos.Clear();
            if (restPos == null)
            {
                return;
            }
            foreach (KeyValuePair<HumanBodyBones, Vector3> item in restPos)
            {
                GoghRestPos[item.Key] = item.Value;
            }
        }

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
            RestLocal.Clear();
            RestAlignedLocal.Clear();
            RestAlignedWorld.Clear();
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in GoghWorld)
            {
                HumanBodyBones bone = kv.Key;
                if (GoghParent.TryGetValue(bone, out HumanBodyBones pb) && GoghWorld.TryGetValue(pb, out Quaternion pw))
                {
                    RestLocal[bone] = Quaternion.Inverse(pw) * kv.Value;
                }
                else
                {
                    RestLocal[bone] = kv.Value;
                }
                Quaternion alignedWorld = GetUpperLimbRestAlign(bone) * kv.Value;
                RestAlignedWorld[bone] = alignedWorld;
                if (GoghParent.TryGetValue(bone, out HumanBodyBones apb) && GoghWorld.TryGetValue(apb, out Quaternion apw))
                {
                    Quaternion parentAligned = GetUpperLimbRestAlign(apb) * apw;
                    RestAlignedLocal[bone] = Quaternion.Inverse(parentAligned) * alignedWorld;
                }
                else
                {
                    RestAlignedLocal[bone] = alignedWorld;
                }
            }
        }

        /// <summary>
        /// 标定手指弯曲轴：用每根指骨的静止方向与手掌法线（T-pose 手心朝下）求铰链轴；
        /// 拇指用自己拇指骨的静止方向单独算，不套用四指的 ±Z 轴。
        /// </summary>
        public static void SetupFingerHinges(Dictionary<HumanBodyBones, Transform> boneMap)
        {
            FingerHingeLocal.Clear();
            FingerDirLocal.Clear();
            FingerPalmLocal.Clear();
            if (boneMap == null)
            {
                return;
            }
            foreach (KeyValuePair<HumanBodyBones, Transform> kv in boneMap)
            {
                HumanBodyBones bone = kv.Key;
                Transform t = kv.Value;
                if (!IsFinger(bone) || t == null)
                {
                    continue;
                }
                if (!GoghWorld.TryGetValue(bone, out Quaternion wb))
                {
                    continue;
                }
                Vector3 palmNormal = Vector3.down;
                Vector3 dir = Vector3.zero;
                HumanBodyBones next;
                if (TryFingerNext(bone, out next) && boneMap.TryGetValue(next, out Transform nextT) && nextT != null)
                {
                    dir = wb * nextT.localPosition;
                }
                if (dir.sqrMagnitude < 1e-10f && t.childCount > 0)
                {
                    dir = wb * t.GetChild(0).localPosition;
                }
                if (dir.sqrMagnitude < 1e-10f)
                {
                    continue;
                }
                dir.Normalize();
                Vector3 hinge = Vector3.Cross(dir, palmNormal);
                if (hinge.sqrMagnitude < 1e-6f)
                {
                    hinge = (bone == HumanBodyBones.LeftHand ? Vector3.forward : Vector3.forward)
                        * ((bone == HumanBodyBones.LeftThumbProximal || bone == HumanBodyBones.LeftThumbIntermediate || bone == HumanBodyBones.LeftThumbDistal
                            || bone == HumanBodyBones.LeftIndexProximal || bone == HumanBodyBones.LeftIndexIntermediate || bone == HumanBodyBones.LeftIndexDistal
                            || bone == HumanBodyBones.LeftMiddleProximal || bone == HumanBodyBones.LeftMiddleIntermediate || bone == HumanBodyBones.LeftMiddleDistal
                            || bone == HumanBodyBones.LeftRingProximal || bone == HumanBodyBones.LeftRingIntermediate || bone == HumanBodyBones.LeftRingDistal
                            || bone == HumanBodyBones.LeftLittleProximal || bone == HumanBodyBones.LeftLittleIntermediate || bone == HumanBodyBones.LeftLittleDistal) ? 1f : -1f);
                }
                hinge.Normalize();
                Quaternion invWb = Quaternion.Inverse(wb);
                FingerHingeLocal[bone] = invWb * hinge;
                FingerDirLocal[bone] = invWb * dir;
                FingerPalmLocal[bone] = invWb * palmNormal;
            }
        }

        public static bool IsFinger(HumanBodyBones bone)
        {
            int num = (int)bone;
            return (num >= 24 && num <= 53);
        }

        private static bool TryFingerNext(HumanBodyBones bone, out HumanBodyBones next)
        {
            switch (bone)
            {
            case HumanBodyBones.LeftThumbProximal: next = HumanBodyBones.LeftThumbIntermediate; return true;
            case HumanBodyBones.LeftThumbIntermediate: next = HumanBodyBones.LeftThumbDistal; return true;
            case HumanBodyBones.LeftIndexProximal: next = HumanBodyBones.LeftIndexIntermediate; return true;
            case HumanBodyBones.LeftIndexIntermediate: next = HumanBodyBones.LeftIndexDistal; return true;
            case HumanBodyBones.LeftMiddleProximal: next = HumanBodyBones.LeftMiddleIntermediate; return true;
            case HumanBodyBones.LeftMiddleIntermediate: next = HumanBodyBones.LeftMiddleDistal; return true;
            case HumanBodyBones.LeftRingProximal: next = HumanBodyBones.LeftRingIntermediate; return true;
            case HumanBodyBones.LeftRingIntermediate: next = HumanBodyBones.LeftRingDistal; return true;
            case HumanBodyBones.LeftLittleProximal: next = HumanBodyBones.LeftLittleIntermediate; return true;
            case HumanBodyBones.LeftLittleIntermediate: next = HumanBodyBones.LeftLittleDistal; return true;
            case HumanBodyBones.RightThumbProximal: next = HumanBodyBones.RightThumbIntermediate; return true;
            case HumanBodyBones.RightThumbIntermediate: next = HumanBodyBones.RightThumbDistal; return true;
            case HumanBodyBones.RightIndexProximal: next = HumanBodyBones.RightIndexIntermediate; return true;
            case HumanBodyBones.RightIndexIntermediate: next = HumanBodyBones.RightIndexDistal; return true;
            case HumanBodyBones.RightMiddleProximal: next = HumanBodyBones.RightMiddleIntermediate; return true;
            case HumanBodyBones.RightMiddleIntermediate: next = HumanBodyBones.RightMiddleDistal; return true;
            case HumanBodyBones.RightRingProximal: next = HumanBodyBones.RightRingIntermediate; return true;
            case HumanBodyBones.RightRingIntermediate: next = HumanBodyBones.RightRingDistal; return true;
            case HumanBodyBones.RightLittleProximal: next = HumanBodyBones.RightLittleIntermediate; return true;
            case HumanBodyBones.RightLittleIntermediate: next = HumanBodyBones.RightLittleDistal; return true;
            default: next = HumanBodyBones.LastBone; return false;
            }
        }

        /// <summary>
        /// 把 VMD 采样到的「MMD 骨骼名 → 局部旋转（原始，未翻 z）」重定向成 gogh 的 local 旋转。
        /// 世界空间重定向 + identity rest，无需逐骨硬编码朝向。
        /// </summary>
        public static Dictionary<HumanBodyBones, Quaternion> ComputeGoghLocal(Dictionary<string, Quaternion> mmdLocal)
        {
            return ComputeGoghLocalFromWorld(ComputeGoghWorld(mmdLocal));
        }

        /// <summary>MMD 局部旋转 → gogh 各骨骼的目标世界朝向（bindpose 空间）：W_gogh = W_mmd · W_B。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> ComputeGoghWorld(Dictionary<string, Quaternion> mmdLocal)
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

            // 2) 映射到 gogh 世界朝向：W_gogh = W_mmd · RestAlign · W_B
            return ComputeGoghWorldFromMmdWorld(mmdWorld);
        }

        /// <summary>用已求解的虚拟 MMD 世界旋转（含 PMX 付与旋转/IK 结果）映射到 Gogh 世界朝向。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> ComputeGoghWorldFromMmdWorld(Dictionary<string, Quaternion> mmdWorld)
        {
            Dictionary<HumanBodyBones, Quaternion> goghWorld = new Dictionary<HumanBodyBones, Quaternion>();
            if (mmdWorld == null)
            {
                return goghWorld;
            }
            foreach (KeyValuePair<string, HumanBodyBones> kv in MmdToHuman)
            {
                if (!mmdWorld.TryGetValue(kv.Key, out Quaternion mw)) continue;
                if (!GoghWorld.TryGetValue(kv.Value, out Quaternion wb)) continue;
                Quaternion align = GetUpperLimbRestAlign(kv.Value);
                goghWorld[kv.Value] = mw * align * wb;
            }
            return goghWorld;
        }

        /// <summary>gogh 世界朝向 → 相对父骨的 local 旋转。</summary>
        public static Dictionary<HumanBodyBones, Quaternion> ComputeGoghLocalFromWorld(Dictionary<HumanBodyBones, Quaternion> goghWorld)
        {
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
