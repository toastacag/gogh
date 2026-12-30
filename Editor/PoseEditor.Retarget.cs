using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppProject.AvatarCustomScene;
using Il2CppTMPro;
using AvatarPoseEditor.MMDLoader;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using FaceProxy = Il2CppProject.AvatarCustomScene.AvatarBlendShapeProxy.AvatarBlendShapeProxy;
using Object = UnityEngine.Object;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
/// <summary>记录播放起点时双脚的世界位置与 足ＩＫ 第 0 帧位置，作为 IK 的相对基准。</summary>
        private void CaptureLegIkRest(Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st)
        {
            st.FootRestL = st.FootRestR = Vector3.zero;
            st.IkRestL = st.IkRestR = Vector3.zero;
            if (boneMap == null)
            {
                return;
            }
            if (boneMap.TryGetValue(HumanBodyBones.LeftFoot, out Transform lf) && !AvatarLocator.IsNull(lf))
            {
                st.FootRestL = lf.position;
            }
            if (boneMap.TryGetValue(HumanBodyBones.RightFoot, out Transform rf) && !AvatarLocator.IsNull(rf))
            {
                st.FootRestR = rf.position;
            }
            if (st.Motion != null)
            {
                st.IkRestL = VmdParser.SampleBonePos(st.Motion, "左足ＩＫ", 0f);
                st.IkRestR = VmdParser.SampleBonePos(st.Motion, "右足ＩＫ", 0f);
            }
        }
/// <summary>用 足ＩＫ 目标位置驱动双腿 2 骨 IK（脚摆位 + 膝盖弯曲）。</summary>
        private void ApplyLegIK(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame)
        {
            ApplyLegIKOne(m, boneMap, frame, "左足ＩＫ", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, st.IkRestL, st.FootRestL);
            ApplyLegIKOne(m, boneMap, frame, "右足ＩＫ", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, st.IkRestR, st.FootRestR);
        }
private void ApplyLegIKOne(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, float frame, string ikName, HumanBodyBones upBone, HumanBodyBones lowBone, HumanBodyBones footBone, Vector3 ikRest, Vector3 footRest)
        {
            if (boneMap == null || !m.BoneTracks.TryGetValue(ikName, out List<VmdBoneFrame> track) || track == null || track.Count == 0)
            {
                return;
            }
            if (!boneMap.TryGetValue(upBone, out Transform upper) || !boneMap.TryGetValue(lowBone, out Transform lower) || !boneMap.TryGetValue(footBone, out Transform foot))
            {
                return;
            }
            if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
            {
                return;
            }
            // 足ＩＫ 是 MMD 世界坐标；乘以头像根旋转（hipsT.parent.rotation）转到 gogh 场景空间
            Transform hipsT = null;
            boneMap.TryGetValue(HumanBodyBones.Hips, out hipsT);
            bool hasRoot = !AvatarLocator.IsNull(hipsT) && !AvatarLocator.IsNull(hipsT.parent);
            Vector3 delta = BoneMapper.MmdPosToUnity(VmdParser.SampleBonePos(m, ikName, frame) - ikRest);
            if (hasRoot)
            {
                delta = hipsT.parent.rotation * delta;
            }
            Vector3 target = footRest + delta;
            Vector3 pole = !AvatarLocator.IsNull(hipsT) ? hipsT.forward : Vector3.forward;
            SolveTwoBoneIK(upper, lower, foot, target, pole);
        }
/// <summary>2 骨 IK（位置法，不假设骨骼本地轴）：把末端摆到 target，pole 控制肘/膝弯曲方向。</summary>
        /// <summary>采样角色脚下的支撑平面（点 + 法线，朝角色上方）。优先用当前站立姿态的脚趾点拟合，异常时退回 AvatarRoot 的 up 平面。</summary>
private void SampleGroundPlane()
	{
		if (AvatarLocator.IsNull(AvatarRoot))
		{
			_groundPlaneValid = false;
			return;
		}
		Transform root = AvatarRoot;
		_groundPlaneNormal = root.up.normalized;
		_groundPlanePoint = root.position;
		float scale = Mathf.Abs(root.lossyScale.y);
		if (scale < 0.0001f)
		{
			scale = 1f;
		}
		_groundPlaneScale = scale;
		_groundPlaneValid = true;
	}
private static HumanBodyBones ToeBoneForFoot(HumanBodyBones footBone)
	{
		return (footBone == HumanBodyBones.LeftFoot) ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes;
	}
/// <summary>
/// 把脚 IK 目标沿地面法线夹到不低于地面（单一目标先夹紧再解算，避免解算后再二次修正造成抽动/浮空）。
/// 同时考虑脚掌目标朝向下的脚趾最低高度。
/// </summary>
private Vector3 ClampFootTargetToFloor(Vector3 target, ModelMotion st, Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Quaternion> goghWorld, HumanBodyBones footBone)
	{
		if (!_rtFloorCollisionEnabled || !_groundPlaneValid)
		{
			return target;
		}
		Transform root = (st != null && !AvatarLocator.IsNull(st.Root)) ? st.Root : AvatarRoot;
		if (AvatarLocator.IsNull(root))
		{
			return target;
		}
		Vector3 normal = _groundPlaneNormal;
		Vector3 point = _groundPlanePoint + normal * _rtFloorOffset;
		float scale = Mathf.Abs(root.lossyScale.y);
		if (scale < 0.0001f)
		{
			scale = 1f;
		}
		float minHeight = MmdSkeleton.GoghRestFootHeight * scale;
		Quaternion footRot = root.rotation;
		if (goghWorld != null && goghWorld.TryGetValue(footBone, out var footWorld))
		{
			footRot = root.rotation * footWorld;
		}
		HumanBodyBones toeBone = ToeBoneForFoot(footBone);
		if (boneMap != null && boneMap.TryGetValue(footBone, out Transform foot) && boneMap.TryGetValue(toeBone, out Transform toe) && !AvatarLocator.IsNull(foot) && !AvatarLocator.IsNull(toe) && toe.parent == foot)
		{
			Vector3 toeOffset = footRot * (toe.localPosition * scale);
			float toeMinAnkle = MmdSkeleton.GoghRestToeHeight * scale - Vector3.Dot(toeOffset, normal);
			if (toeMinAnkle > minHeight)
			{
				minHeight = toeMinAnkle;
			}
		}
		float current = Vector3.Dot(target - point, normal);
		if (current < minHeight)
		{
			target += normal * (minHeight - current);
		}
		return target;
	}
private void ApplyFloorCollisionFix(Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, Dictionary<HumanBodyBones, Quaternion> goghWorld)
	{
		EnsureRetargetLoaded();
		if (!_rtFloorCollisionEnabled || !_groundPlaneValid || boneMap == null)
		{
			return;
		}
		Transform root = (st != null && !AvatarLocator.IsNull(st.Root)) ? st.Root : AvatarRoot;
		if (AvatarLocator.IsNull(root))
		{
			return;
		}
		Vector3 normal = _groundPlaneNormal;
		Vector3 point = _groundPlanePoint + normal * _rtFloorOffset;
		float scale = Mathf.Abs(root.lossyScale.y);
		if (scale < 0.0001f)
		{
			scale = 1f;
		}
		Quaternion rootRot = root.rotation;
		ApplyFootFloorOne(boneMap, goghWorld, rootRot, point, normal, scale, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, MmdSkeleton.GoghRestFootHeight, MmdSkeleton.GoghRestToeHeight);
		ApplyFootFloorOne(boneMap, goghWorld, rootRot, point, normal, scale, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, MmdSkeleton.GoghRestFootHeight, MmdSkeleton.GoghRestToeHeight);
	}
private void ApplyFootFloorOne(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, Vector3 planePoint, Vector3 planeNormal, float scale, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, HumanBodyBones toeBone, float footRestHeight, float toeRestHeight)
	{
		if (!boneMap.TryGetValue(upperBone, out Transform upper) || !boneMap.TryGetValue(lowerBone, out Transform lower) || !boneMap.TryGetValue(footBone, out Transform foot))
		{
			return;
		}
		if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		boneMap.TryGetValue(toeBone, out Transform toe);
		if (AvatarLocator.IsNull(toe))
		{
			toe = null;
		}
		for (int i = 0; i < 3; i++)
		{
			float footH = Vector3.Dot(foot.position - planePoint, planeNormal);
			float need = footRestHeight * scale - footH;
			if (toe != null)
			{
				float toeH = Vector3.Dot(toe.position - planePoint, planeNormal);
				need = Mathf.Max(need, toeRestHeight * scale - toeH);
			}
			if (need <= 0.0005f)
			{
				break;
			}
			Vector3 target = foot.position + planeNormal * need;
			Vector3 pole = lower.position - upper.position;
			Vector3 legDir = (foot.position - upper.position).normalized;
			if ((pole - legDir * Vector3.Dot(pole, legDir)).sqrMagnitude < 1e-5f)
			{
				pole = rootRot * Vector3.forward;
			}
			SolveTwoBoneIK(upper, lower, foot, target, pole);
			if (goghWorld != null && goghWorld.TryGetValue(footBone, out var footWorld))
			{
				foot.rotation = rootRot * footWorld;
			}
			if (toe != null && goghWorld != null && goghWorld.TryGetValue(toeBone, out var toeWorld))
			{
				toe.rotation = rootRot * toeWorld;
			}
		}
	}
private void ApplyFootWorldFix(Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, Dictionary<HumanBodyBones, Quaternion> goghWorld)
	{
		if (boneMap == null || goghWorld == null)
		{
			return;
		}
		Quaternion rootRot = Quaternion.identity;
		Transform root = (st != null && !AvatarLocator.IsNull(st.Root)) ? st.Root : AvatarRoot;
		if (!AvatarLocator.IsNull(root))
		{
			rootRot = root.rotation;
		}
		ApplyFootWorldOne(boneMap, goghWorld, rootRot, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes);
		ApplyFootWorldOne(boneMap, goghWorld, rootRot, HumanBodyBones.RightFoot, HumanBodyBones.RightToes);
	}
private void ApplyFootWorldOne(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, HumanBodyBones footBone, HumanBodyBones toeBone)
	{
		if (!boneMap.TryGetValue(footBone, out Transform foot) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		if (!goghWorld.TryGetValue(footBone, out var value))
		{
			return;
		}
		foot.rotation = rootRot * value;
		if (boneMap.TryGetValue(toeBone, out Transform toe) && !AvatarLocator.IsNull(toe) && goghWorld.TryGetValue(toeBone, out var value2))
		{
			toe.rotation = rootRot * value2;
		}
	}
private void SolveTwoBoneIK(Transform upper, Transform lower, Transform foot, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position;
            Vector3 b = lower.position;
            Vector3 c = foot.position;
            float l1 = Vector3.Distance(a, b);
            float l2 = Vector3.Distance(b, c);
            if (l1 < 0.0001f || l2 < 0.0001f)
            {
                return;
            }
            Vector3 toTarget = target - a;
            float dist = toTarget.magnitude;
            if (dist < 1e-5f)
            {
                return;
            }
            Vector3 dir = toTarget / dist;
            float d = Mathf.Clamp(dist, Mathf.Abs(l1 - l2) + 0.0001f, l1 + l2 - 0.0001f);
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float proj = l1 * cosA;
            float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - proj * proj));
            Vector3 perp = pole - dir * Vector3.Dot(pole, dir);
            if (perp.sqrMagnitude < 1e-6f)
            {
                perp = b - a - dir * Vector3.Dot(b - a, dir);
                if (perp.sqrMagnitude < 1e-6f)
                {
                    perp = Vector3.Cross(dir, Vector3.up);
                }
            }
            perp.Normalize();
            Vector3 midTarget = a + dir * proj + perp * h;
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, midTarget - upper.position) * upper.rotation;
            Vector3 finalTarget = a + dir * d;
            Vector3 curLower = lower.position;
            Vector3 curEnd = foot.position;
            lower.rotation = Quaternion.FromToRotation(curEnd - curLower, finalTarget - curLower) * lower.rotation;
        }
private bool _rtLoaded;
private bool _rtUseAutoScale = true;
private float _rtScale = 0.0725f;
private float _rtArmIkWeight = 0f;
private float _rtLegIkWeight = 0f;
// 实验分支：全骨骼纯位置映射（跳过所有骨骼后处理）
private bool _rtAllBonePositionMapEnabled = true;
private MmdPose _mmdRestPose;
// 非蒙皮腿部辅助骨（仅控制/调试，不加入 SkinnedMeshRenderer）
private GameObject _legHelperRoot;
private Transform _hFootL;
private Transform _hFootR;
private Transform _hToeL;
private Transform _hToeR;
private Transform _hKneeL;
private Transform _hKneeR;
private Transform _hShinL;
private Transform _hShinR;
private Transform[] _upperHelperTransforms;
private static readonly string[] UpperHelperMmdNames = new string[]
{
	"センター", "グルーブ", "腰", "下半身", "上半身", "上半身2", "首", "頭",
	"腰キャンセル左", "腰キャンセル右",
	"左肩P", "左肩", "左肩C", "左腕", "左腕捩", "左ひじ", "左手捩", "左手首",
	"右肩P", "右肩", "右肩C", "右腕", "右腕捩", "右ひじ", "右手捩", "右手首"
};
private static readonly int[] UpperHelperParentIndices = new int[]
{
	-1, 0, 1, 2, 2, 4, 5, 6,
	3, 3,
	5, 10, 11, 12, 13, 14, 15, 16,
	5, 18, 19, 20, 21, 22, 23, 24
};
// 实验分支：位置映射（虚拟 MMD 关节位置 → Gogh 静止位置按比例映射）
private bool _rtPositionMapEnabled = true;
private float _rtPositionMapArmWeight = 1f;
private float _rtPositionMapLegWeight = 1f;
private Vector3 _rtPositionMapArmScale = Vector3.one;
private Vector3 _rtPositionMapLegScale = Vector3.one;
private float _rtAutoScale = 0.0725f;
private float _rtLegScale = 0.0708f;
private float _rtArmScale = 0.0824f;
private float _rtDeadZoneDeg = 2.5f;
private float _rtDeadZoneEndDeg = 5f;
private float _rtAngleGain = 1f;
private float _rtMaxAngleDeg = 150f;
private bool _rtDeadZoneEnabled;
private bool _rtLimbLimitEnabled = true;
private float _rtArmRatio = 0.75f;
private float _rtArmMaxAngleDeg = 90f;
private float _rtForearmRatio = 0.85f;
private float _rtForearmMaxAngleDeg = 110f;
private float _rtHandRatio = 0.85f;
private float _rtHandMaxAngleDeg = 70f;
private float _rtFingerRatio = 1f;
private float _rtFingerMaxAngleDeg = 90f;
private readonly InputField[] _rtLimbInputs = new InputField[8];
private TextMeshProUGUI _rtLimbToggleLabel;
private bool _rtFloorCollisionEnabled = true;
private bool _rtFingerJointLimitEnabled = true;
private float _rtFingerMinDeg = -5f;
private float _rtFingerProximalMaxDeg = 90f;
private float _rtFingerIntermediateMaxDeg = 105f;
private float _rtFingerDistalMaxDeg = 80f;
private float _rtThumbProximalMaxDeg = 60f;
private float _rtThumbIntermediateMaxDeg = 70f;
private float _rtThumbDistalMaxDeg = 80f;
private TextMeshProUGUI _rtFingerToggleLabel;
private bool _rtInertiaEnabled = true;
private float _rtInertiaStiffness = 110f;
private float _rtInertiaDamping = 16f;
private float _rtInertiaAmount = 0.6f;
private readonly InputField[] _rtInertiaInputs = new InputField[3];
private TextMeshProUGUI _rtInertiaToggleLabel;
private float _rtFloorOffset;
private float _rtCenterYDamping;
private InputField _rtCenterDampInput;
private float _rtHeelHeight;
private InputField _rtHeelInput;
private float _rtHipsLegMinKneeDeg = 25f;
private InputField _rtFloorInput;
private TextMeshProUGUI _rtFloorToggleLabel;
private bool _rtArmAvoidEnabled = true;
private float _rtArmAvoidSoftAngleDeg = 60f;
private float _rtArmAvoidMinAngleDeg = 25f;
private float _rtArmAvoidHeadOffset = 0.09f;
private float _rtArmAvoidHeadRadius = 0.11f;
private float _rtArmAvoidTorsoRadius = 0.07f;
private float _rtArmAvoidArmRadius = 0.02f;
private float _rtArmAvoidDepthScale = 0.03f;
private float _rtArmAvoidLegRadius = 0.04f;
private TextMeshProUGUI _rtArmAvoidToggleLabel;
private readonly InputField[] _rtArmAvoidInputs = new InputField[3];
private Vector3 _groundPlanePoint;
private Vector3 _groundPlaneNormal = Vector3.up;
private float _groundPlaneScale = 1f;
private bool _groundPlaneValid;
private Dictionary<string, BoneDeadZoneConfig> _rtBoneOverrides = new Dictionary<string, BoneDeadZoneConfig>(StringComparer.Ordinal);
// 关节限幅面板
private GameObject _jointPanel;
private readonly InputField[] _jointMaxInputs = new InputField[3];
private TextMeshProUGUI _jointNameLabel;
private TextMeshProUGUI _jointAngleLabel;
private TextMeshProUGUI _jointPreviewLabel;
private Dictionary<string, JointAxisLimitConfig> _jointAxisLimits = new Dictionary<string, JointAxisLimitConfig>(StringComparer.Ordinal);
private Quaternion _jointPreviewSavedRot;
private HumanBodyBones _jointPreviewSavedBone;
private bool _jointPreviewHasSaved;
private List<HumanBodyBones> _jointList = new List<HumanBodyBones>();
private int _jointIndex;
private HumanBodyBones _jointSelected;
private bool _jointPreview;
private int _jointPreviewAxis;
private GameObject _rtPanel;
private InputField _rtScaleInput;
private InputField _rtArmInput;
private InputField _rtLegInput;
private TextMeshProUGUI _rtAutoLabel;
private TextMeshProUGUI _rtInfoLabel;
private TextMeshProUGUI _btnVirtualSkelLabel;
private static bool IsFingerBone(HumanBodyBones bone)
	{
		int num = (int)bone;
		if ((num >= 24 && num <= 38) || (num >= 39 && num <= 53))
		{
			return true;
		}
		return false;
	}
private void GetBoneDeadZone(HumanBodyBones bone, out float dead0, out float deadEnd, out float gain, out float maxAngle)
	{
		dead0 = _rtDeadZoneDeg;
		deadEnd = _rtDeadZoneEndDeg;
		gain = _rtAngleGain;
		maxAngle = _rtMaxAngleDeg;
		if (IsFingerBone(bone))
		{
			dead0 *= 0.8f;
			deadEnd *= 0.8f;
		}
		else if (bone == HumanBodyBones.LeftShoulder || bone == HumanBodyBones.RightShoulder)
		{
			dead0 *= 1.6f;
			deadEnd *= 1.6f;
			gain *= 0.95f;
		}
		else if (bone == HumanBodyBones.Spine || bone == HumanBodyBones.Chest || bone == HumanBodyBones.UpperChest || bone == HumanBodyBones.Neck || bone == HumanBodyBones.Head)
		{
			dead0 *= 0.8f;
			deadEnd *= 0.8f;
			gain *= 0.95f;
			maxAngle = Mathf.Min(maxAngle, 100f);
		}
		else if (bone == HumanBodyBones.Hips)
		{
			maxAngle = Mathf.Min(maxAngle, 120f);
		}
		if (_rtBoneOverrides != null && _rtBoneOverrides.TryGetValue(bone.ToString(), out var value) && value != null)
		{
			if (value.DeadZoneDeg.HasValue)
			{
				dead0 = value.DeadZoneDeg.Value;
			}
			if (value.DeadZoneEndDeg.HasValue)
			{
				deadEnd = value.DeadZoneEndDeg.Value;
			}
			if (value.Gain.HasValue)
			{
				gain = value.Gain.Value;
			}
			if (value.MaxAngleDeg.HasValue)
			{
				maxAngle = value.MaxAngleDeg.Value;
			}
		}
		dead0 = Mathf.Max(0f, dead0);
		deadEnd = Mathf.Max(dead0, deadEnd);
		gain = Mathf.Max(0f, gain);
		maxAngle = Mathf.Clamp(maxAngle, 1f, 180f);
	}
private Quaternion ApplyBoneDeadZone(HumanBodyBones bone, Quaternion rotation)
	{
		if (!_rtDeadZoneEnabled)
		{
			return rotation;
		}
		if (!BoneMapper.RestLocal.TryGetValue(bone, out var value))
		{
			return rotation;
		}
		Quaternion quaternion = Quaternion.Inverse(value) * rotation;
		if (quaternion.w < 0f)
		{
			quaternion = new Quaternion(0f - quaternion.x, 0f - quaternion.y, 0f - quaternion.z, 0f - quaternion.w);
		}
		float num = Mathf.Clamp(quaternion.w, -1f, 1f);
		float num2 = 2f * Mathf.Acos(num) * 57.29578f;
		if (num2 < 0.01f)
		{
			return rotation;
		}
		GetBoneDeadZone(bone, out var dead0, out var deadEnd, out var gain, out var maxAngle);
		float num3;
		if (num2 <= dead0)
		{
			num3 = 0f;
		}
		else
		{
			float num4 = num2 - dead0;
			float num5 = Mathf.Max(0.01f, deadEnd - dead0);
			float num6 = Mathf.Clamp01(num4 / num5);
			float num7 = num6 * num6 * (3f - 2f * num6);
			num3 = num4 * num7 * gain;
			float num8 = maxAngle * 0.85f;
			if (num3 > num8)
			{
				float num9 = maxAngle - num8;
				num3 = num8 + num9 * (1f - Mathf.Exp(0f - (num3 - num8) / num9));
			}
		}
		if (num3 <= 0.001f)
		{
			return value;
		}
		Quaternion quaternion2 = Quaternion.Slerp(Quaternion.identity, quaternion, num3 / num2);
		return value * quaternion2;
	}
private Quaternion ApplyBoneRotation(HumanBodyBones bone, Quaternion rotation)
	{
		Quaternion rotation2 = ApplyBoneDeadZone(bone, rotation);
		rotation2 = ApplyFingerJointLimit(bone, rotation2);
		return ApplyLimbRotationLimit(bone, rotation2);
	}
private float GetFingerJointMax(HumanBodyBones bone)
	{
		switch (bone)
		{
		case HumanBodyBones.LeftThumbProximal:
		case HumanBodyBones.RightThumbProximal:
			return _rtThumbProximalMaxDeg;
		case HumanBodyBones.LeftThumbIntermediate:
		case HumanBodyBones.RightThumbIntermediate:
			return _rtThumbIntermediateMaxDeg;
		case HumanBodyBones.LeftThumbDistal:
		case HumanBodyBones.RightThumbDistal:
			return _rtThumbDistalMaxDeg;
		case HumanBodyBones.LeftIndexProximal:
		case HumanBodyBones.RightIndexProximal:
		case HumanBodyBones.LeftMiddleProximal:
		case HumanBodyBones.RightMiddleProximal:
		case HumanBodyBones.LeftRingProximal:
		case HumanBodyBones.RightRingProximal:
		case HumanBodyBones.LeftLittleProximal:
		case HumanBodyBones.RightLittleProximal:
			return _rtFingerProximalMaxDeg;
		case HumanBodyBones.LeftIndexIntermediate:
		case HumanBodyBones.RightIndexIntermediate:
		case HumanBodyBones.LeftMiddleIntermediate:
		case HumanBodyBones.RightMiddleIntermediate:
		case HumanBodyBones.LeftRingIntermediate:
		case HumanBodyBones.RightRingIntermediate:
		case HumanBodyBones.LeftLittleIntermediate:
		case HumanBodyBones.RightLittleIntermediate:
			return _rtFingerIntermediateMaxDeg;
		default:
			return _rtFingerDistalMaxDeg;
		}
	}
private static bool IsThumbFinger(HumanBodyBones bone)
	{
		return bone == HumanBodyBones.LeftThumbProximal || bone == HumanBodyBones.LeftThumbIntermediate || bone == HumanBodyBones.LeftThumbDistal
			|| bone == HumanBodyBones.RightThumbProximal || bone == HumanBodyBones.RightThumbIntermediate || bone == HumanBodyBones.RightThumbDistal;
	}
private static bool IsFingerProximal(HumanBodyBones bone)
	{
		switch (bone)
		{
		case HumanBodyBones.LeftThumbProximal:
		case HumanBodyBones.RightThumbProximal:
		case HumanBodyBones.LeftIndexProximal:
		case HumanBodyBones.RightIndexProximal:
		case HumanBodyBones.LeftMiddleProximal:
		case HumanBodyBones.RightMiddleProximal:
		case HumanBodyBones.LeftRingProximal:
		case HumanBodyBones.RightRingProximal:
		case HumanBodyBones.LeftLittleProximal:
		case HumanBodyBones.RightLittleProximal:
			return true;
		default:
			return false;
		}
	}
private Quaternion ApplyFingerJointLimit(HumanBodyBones bone, Quaternion rotation)
	{
		if (!_rtFingerJointLimitEnabled || !BoneMapper.IsFinger(bone))
		{
			return rotation;
		}
		if (!BoneMapper.RestLocal.TryGetValue(bone, out var rest))
		{
			return rotation;
		}
		Vector3 axis;
		if (BoneMapper.FingerDirLocal.TryGetValue(bone, out var dir) && BoneMapper.FingerPalmLocal.TryGetValue(bone, out var palm))
		{
			axis = Vector3.Cross(dir, palm).normalized;
		}
		else if (BoneMapper.FingerHingeLocal.TryGetValue(bone, out axis))
		{
			axis.Normalize();
		}
		else
		{
			return rotation;
		}
		Quaternion delta = Quaternion.Inverse(rest) * rotation;
		if (delta.w < 0f)
		{
			delta = new Quaternion(0f - delta.x, 0f - delta.y, 0f - delta.z, 0f - delta.w);
		}
		float angle = 2f * Mathf.Atan2(delta.x * axis.x + delta.y * axis.y + delta.z * axis.z, delta.w) * 57.29578f;
		float maxAngle = GetFingerJointMax(bone);
		float minAngle = _rtFingerMinDeg;
		float softStart = maxAngle * 0.75f;
		float angle2 = angle;
		if (angle < minAngle)
		{
			// 反折方向保留硬下限
			angle2 = minAngle;
		}
		else if (angle > softStart)
		{
			if (maxAngle <= softStart + 0.01f)
			{
				angle2 = maxAngle;
			}
			else
			{
				float cap = maxAngle - softStart;
				float excess = angle - softStart;
				float excessOut = cap * (1f - Mathf.Exp(-excess / Mathf.Max(0.01f, cap)));
				angle2 = softStart + excessOut;
			}
		}
		// 在限制范围内保留 MMD 原始局部旋转方向（不再强制投影到单一弯曲轴）；
		// 只有进入软压缩区/超出下限时，才按比例缩放原始旋转（保留旋转轴方向）。
		if (Mathf.Abs(angle2 - angle) < 0.01f)
		{
			return rotation;
		}
		float scaleRatio = (Mathf.Abs(angle) > 0.001f) ? (angle2 / angle) : 1f;
		scaleRatio = Mathf.Max(0f, scaleRatio);
		Quaternion delta2 = Quaternion.Slerp(Quaternion.identity, delta, scaleRatio);
		return rest * delta2;
	}
private bool TryGetLimbLimit(HumanBodyBones bone, out float ratio, out float maxAngle)
	{
		if (IsFingerBone(bone))
		{
			ratio = _rtFingerRatio;
			maxAngle = _rtFingerMaxAngleDeg;
			return true;
		}
		if (bone == HumanBodyBones.LeftHand || bone == HumanBodyBones.RightHand)
		{
			ratio = _rtHandRatio;
			maxAngle = _rtHandMaxAngleDeg;
			return true;
		}
		if (bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm)
		{
			ratio = _rtForearmRatio;
			maxAngle = _rtForearmMaxAngleDeg;
			return true;
		}
		if (bone == HumanBodyBones.LeftShoulder || bone == HumanBodyBones.RightShoulder || bone == HumanBodyBones.LeftUpperArm || bone == HumanBodyBones.RightUpperArm)
		{
			ratio = _rtArmRatio;
			maxAngle = _rtArmMaxAngleDeg;
			return true;
		}
		ratio = 1f;
		maxAngle = 180f;
		return false;
	}
/// <summary>
/// 上肢/手指软膝盖限幅：小角度完全 1:1 保持；超过“起始角 = 最大角 × 比例”后按指数曲线平滑压缩，
/// 渐近逼近最大角，不再对整个旋转范围统一乘比例或硬截断。
/// </summary>
private Quaternion ApplyLimbRotationLimit(HumanBodyBones bone, Quaternion rotation)
	{
		if (!_rtLimbLimitEnabled)
		{
			return rotation;
		}
		if (!TryGetLimbLimit(bone, out var ratio, out var maxAngle))
		{
			return rotation;
		}
		if (!BoneMapper.RestLocal.TryGetValue(bone, out var value))
		{
			return rotation;
		}
		Quaternion quaternion = Quaternion.Inverse(value) * rotation;
		if (quaternion.w < 0f)
		{
			quaternion = new Quaternion(0f - quaternion.x, 0f - quaternion.y, 0f - quaternion.z, 0f - quaternion.w);
		}
		float num = Mathf.Clamp(quaternion.w, -1f, 1f);
		float num2 = 2f * Mathf.Acos(num) * 57.29578f;
		if (num2 < 0.01f)
		{
			return rotation;
		}
		float startAngle = Mathf.Clamp01(ratio) * maxAngle;
		float num3;
		if (startAngle >= maxAngle - 0.01f)
		{
			// 起始比例 >= 1：保持硬上限语义
			num3 = Mathf.Min(num2, maxAngle);
		}
		else if (num2 <= startAngle)
		{
			return rotation;
		}
		else
		{
			float cap = maxAngle - startAngle;
			float excess = num2 - startAngle;
			float excessOut = cap * (1f - Mathf.Exp(-excess / Mathf.Max(0.01f, cap)));
			num3 = startAngle + excessOut;
		}
		if (num3 < 0f)
		{
			num3 = 0f;
		}
		if (Mathf.Abs(num3 - num2) < 0.01f)
		{
			return rotation;
		}
		Quaternion quaternion2 = Quaternion.Slerp(Quaternion.identity, quaternion, num3 / num2);
		return value * quaternion2;
	}
private static Vector3 MmdVec(Vector3 p)
	{
		return new Vector3(0f - p.x, p.y, 0f - p.z);
	}
private string RetargetConfigPath()
	{
		EnsurePoseDir();
		return (_poseDir != null) ? Path.Combine(_poseDir, "retarget.json") : "retarget.json";
	}
private void EnsureRetargetLoaded()
	{
		if (_rtLoaded)
		{
			return;
		}
		_rtLoaded = true;
		try
		{
			string path = RetargetConfigPath();
			if (!File.Exists(path))
			{
				return;
			}
			RetargetConfig retargetConfig = System.Text.Json.JsonSerializer.Deserialize<RetargetConfig>(File.ReadAllText(path));
			if (retargetConfig != null)
			{
				_rtUseAutoScale = retargetConfig.UseAutoScale;
				_rtScale = Mathf.Clamp(retargetConfig.Scale, 0.01f, 0.3f);
				_rtArmIkWeight = Mathf.Clamp01(retargetConfig.ArmIkWeight);
				_rtLegIkWeight = Mathf.Clamp01(retargetConfig.LegIkWeight);
				_rtAllBonePositionMapEnabled = retargetConfig.AllBonePositionMapEnabled;
				_rtPositionMapEnabled = retargetConfig.PositionMapEnabled;
				_rtPositionMapArmWeight = Mathf.Clamp01(retargetConfig.PositionMapArmWeight);
				_rtPositionMapLegWeight = Mathf.Clamp01(retargetConfig.PositionMapLegWeight);
				_rtPositionMapArmScale = new Vector3(
					Mathf.Clamp(retargetConfig.PositionMapArmScaleX, -3f, 3f),
					Mathf.Clamp(retargetConfig.PositionMapArmScaleY, -3f, 3f),
					Mathf.Clamp(retargetConfig.PositionMapArmScaleZ, -3f, 3f));
				_rtPositionMapLegScale = new Vector3(
					Mathf.Clamp(retargetConfig.PositionMapLegScaleX, -3f, 3f),
					Mathf.Clamp(retargetConfig.PositionMapLegScaleY, -3f, 3f),
					Mathf.Clamp(retargetConfig.PositionMapLegScaleZ, -3f, 3f));
				_rtDeadZoneDeg = Mathf.Clamp(retargetConfig.DeadZoneDeg, 0f, 45f);
				_rtDeadZoneEndDeg = Mathf.Clamp(retargetConfig.DeadZoneEndDeg, 0f, 90f);
				_rtAngleGain = Mathf.Clamp(retargetConfig.AngleGain, 0f, 3f);
				_rtMaxAngleDeg = Mathf.Clamp(retargetConfig.MaxAngleDeg, 5f, 180f);
				_rtDeadZoneEnabled = retargetConfig.DeadZoneEnabled;
				_rtLimbLimitEnabled = retargetConfig.LimbLimitEnabled;
				_rtArmRatio = Mathf.Clamp(retargetConfig.ArmRatio, 0f, 3f);
				_rtArmMaxAngleDeg = Mathf.Clamp(retargetConfig.ArmMaxAngleDeg, 0f, 180f);
				_rtForearmRatio = Mathf.Clamp(retargetConfig.ForearmRatio, 0f, 3f);
				_rtForearmMaxAngleDeg = Mathf.Clamp(retargetConfig.ForearmMaxAngleDeg, 0f, 180f);
				_rtHandRatio = Mathf.Clamp(retargetConfig.HandRatio, 0f, 3f);
				_rtHandMaxAngleDeg = Mathf.Clamp(retargetConfig.HandMaxAngleDeg, 0f, 180f);
				_rtFingerRatio = Mathf.Clamp(retargetConfig.FingerRatio, 0f, 3f);
				_rtFingerMaxAngleDeg = Mathf.Clamp(retargetConfig.FingerMaxAngleDeg, 0f, 180f);
				_rtFingerJointLimitEnabled = retargetConfig.FingerJointLimitEnabled;
				_rtFingerMinDeg = Mathf.Clamp(retargetConfig.FingerMinDeg, -45f, 0f);
				_rtFingerProximalMaxDeg = Mathf.Clamp(retargetConfig.FingerProximalMaxDeg, 0f, 120f);
				_rtFingerIntermediateMaxDeg = Mathf.Clamp(retargetConfig.FingerIntermediateMaxDeg, 0f, 120f);
				_rtFingerDistalMaxDeg = Mathf.Clamp(retargetConfig.FingerDistalMaxDeg, 0f, 120f);
				_rtThumbProximalMaxDeg = Mathf.Clamp(retargetConfig.ThumbProximalMaxDeg, 0f, 120f);
				_rtThumbIntermediateMaxDeg = Mathf.Clamp(retargetConfig.ThumbIntermediateMaxDeg, 0f, 120f);
				_rtThumbDistalMaxDeg = Mathf.Clamp(retargetConfig.ThumbDistalMaxDeg, 0f, 120f);
				_musicOffset = Mathf.Clamp(retargetConfig.MusicOffset, -30f, 30f);
				_rtArmAvoidEnabled = retargetConfig.ArmAvoidEnabled;
				_rtArmAvoidSoftAngleDeg = Mathf.Clamp(retargetConfig.ArmAvoidSoftAngleDeg, 5f, 150f);
				_rtArmAvoidMinAngleDeg = Mathf.Clamp(retargetConfig.ArmAvoidMinAngleDeg, 0f, 140f);
				_rtArmAvoidHeadOffset = Mathf.Clamp(retargetConfig.ArmAvoidHeadOffset, -0.5f, 0.5f);
				_rtArmAvoidHeadRadius = Mathf.Clamp(retargetConfig.ArmAvoidHeadRadius, 0.02f, 0.5f);
				_rtArmAvoidTorsoRadius = Mathf.Clamp(retargetConfig.ArmAvoidTorsoRadius, 0.02f, 0.5f);
				_rtArmAvoidArmRadius = Mathf.Clamp(retargetConfig.ArmAvoidArmRadius, 0.005f, 0.2f);
				_rtArmAvoidDepthScale = Mathf.Clamp(retargetConfig.ArmAvoidDepthScale, 0.005f, 0.2f);
				_rtArmAvoidLegRadius = Mathf.Clamp(retargetConfig.ArmAvoidLegRadius, 0.005f, 0.2f);
#if APE_NO_INERTIA
				_rtInertiaEnabled = false;
#else
				_rtInertiaEnabled = retargetConfig.InertiaEnabled;
#endif
				_rtInertiaStiffness = Mathf.Clamp(retargetConfig.InertiaStiffness, 5f, 500f);
				_rtInertiaDamping = Mathf.Clamp(retargetConfig.InertiaDamping, 0f, 100f);
				_rtInertiaAmount = Mathf.Clamp(retargetConfig.InertiaAmount, 0f, 1.5f);
				_rtFloorCollisionEnabled = retargetConfig.FloorCollisionEnabled;
				_rtFloorOffset = Mathf.Clamp(retargetConfig.FloorOffset, -1f, 1f);
				_rtCenterYDamping = Mathf.Clamp01(retargetConfig.CenterYDamping);
				_rtHeelHeight = Mathf.Clamp(retargetConfig.HeelHeight, 0f, 0.5f);
				_rtHipsLegMinKneeDeg = Mathf.Clamp(retargetConfig.HipsLegMinKneeDeg, 0f, 90f);
				_camScale = Mathf.Clamp(retargetConfig.CameraScale, 0.005f, 2f);
				_camBindCenter = retargetConfig.CameraBindCenter;
				_camOffset = new Vector3(
					Mathf.Clamp(retargetConfig.CameraOffsetX, -10f, 10f),
					Mathf.Clamp(retargetConfig.CameraOffsetY, -10f, 10f),
					Mathf.Clamp(retargetConfig.CameraOffsetZ, -10f, 10f));
				_rtBoneOverrides = retargetConfig.BoneOverrides ?? new Dictionary<string, BoneDeadZoneConfig>(StringComparer.Ordinal);
				_jointAxisLimits = retargetConfig.JointAxisLimits ?? new Dictionary<string, JointAxisLimitConfig>(StringComparer.Ordinal);
				ApplyJointLimitSettingsToSolver();
			}
		}
		catch (Exception)
		{
		}
	}
private void SaveRetargetConfig()
	{
		try
		{
			RetargetConfig retargetConfig = new RetargetConfig
			{
				UseAutoScale = _rtUseAutoScale,
				Scale = _rtScale,
				ArmIkWeight = _rtArmIkWeight,
				LegIkWeight = _rtLegIkWeight,
				AllBonePositionMapEnabled = _rtAllBonePositionMapEnabled,
				PositionMapEnabled = _rtPositionMapEnabled,
				PositionMapArmWeight = _rtPositionMapArmWeight,
				PositionMapLegWeight = _rtPositionMapLegWeight,
				PositionMapArmScaleX = _rtPositionMapArmScale.x,
				PositionMapArmScaleY = _rtPositionMapArmScale.y,
				PositionMapArmScaleZ = _rtPositionMapArmScale.z,
				PositionMapLegScaleX = _rtPositionMapLegScale.x,
				PositionMapLegScaleY = _rtPositionMapLegScale.y,
				PositionMapLegScaleZ = _rtPositionMapLegScale.z,
				DeadZoneDeg = _rtDeadZoneDeg,
				DeadZoneEndDeg = _rtDeadZoneEndDeg,
				AngleGain = _rtAngleGain,
				MaxAngleDeg = _rtMaxAngleDeg,
				DeadZoneEnabled = _rtDeadZoneEnabled,
				LimbLimitEnabled = _rtLimbLimitEnabled,
				ArmRatio = _rtArmRatio,
				ArmMaxAngleDeg = _rtArmMaxAngleDeg,
				ForearmRatio = _rtForearmRatio,
				ForearmMaxAngleDeg = _rtForearmMaxAngleDeg,
				HandRatio = _rtHandRatio,
				HandMaxAngleDeg = _rtHandMaxAngleDeg,
				FingerRatio = _rtFingerRatio,
				FingerMaxAngleDeg = _rtFingerMaxAngleDeg,
				FingerJointLimitEnabled = _rtFingerJointLimitEnabled,
				FingerMinDeg = _rtFingerMinDeg,
				FingerProximalMaxDeg = _rtFingerProximalMaxDeg,
				FingerIntermediateMaxDeg = _rtFingerIntermediateMaxDeg,
				FingerDistalMaxDeg = _rtFingerDistalMaxDeg,
				ThumbProximalMaxDeg = _rtThumbProximalMaxDeg,
				ThumbIntermediateMaxDeg = _rtThumbIntermediateMaxDeg,
				ThumbDistalMaxDeg = _rtThumbDistalMaxDeg,
				MusicOffset = _musicOffset,
				ArmAvoidEnabled = _rtArmAvoidEnabled,
				ArmAvoidSoftAngleDeg = _rtArmAvoidSoftAngleDeg,
				ArmAvoidMinAngleDeg = _rtArmAvoidMinAngleDeg,
				ArmAvoidHeadOffset = _rtArmAvoidHeadOffset,
				ArmAvoidHeadRadius = _rtArmAvoidHeadRadius,
				ArmAvoidTorsoRadius = _rtArmAvoidTorsoRadius,
				ArmAvoidArmRadius = _rtArmAvoidArmRadius,
				ArmAvoidDepthScale = _rtArmAvoidDepthScale,
				ArmAvoidLegRadius = _rtArmAvoidLegRadius,
				InertiaEnabled = _rtInertiaEnabled,
				InertiaStiffness = _rtInertiaStiffness,
				InertiaDamping = _rtInertiaDamping,
				InertiaAmount = _rtInertiaAmount,
				FloorCollisionEnabled = _rtFloorCollisionEnabled,
				FloorOffset = _rtFloorOffset,
				CenterYDamping = _rtCenterYDamping,
				HeelHeight = _rtHeelHeight,
				HipsLegMinKneeDeg = _rtHipsLegMinKneeDeg,
				CameraScale = _camScale,
				CameraBindCenter = _camBindCenter,
				CameraOffsetX = _camOffset.x,
				CameraOffsetY = _camOffset.y,
				CameraOffsetZ = _camOffset.z,
				JointAxisLimits = _jointAxisLimits,
				BoneOverrides = _rtBoneOverrides
			};
			string path = RetargetConfigPath();
			string directoryName = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(retargetConfig, new System.Text.Json.JsonSerializerOptions
			{
				WriteIndented = true
			}));
		}
		catch (Exception)
		{
		}
	}
private float EffectiveRetargetScale()
	{
		EnsureRetargetLoaded();
		return _rtUseAutoScale ? _rtLegScale : _rtScale;
	}
private float EffectiveRootScale()
	{
		if (_rtArmIkWeight <= 0.001f && _rtLegIkWeight <= 0.001f)
		{
			return 0.065f;
		}
		return EffectiveRetargetScale();
	}
private void UpdateAutoRetargetScale()
	{
		if (AvatarLocator.IsNull(AvatarRoot) || _boneMap == null)
		{
			return;
		}
		if (_boneMap.TryGetValue(HumanBodyBones.LeftFoot, out var value) && !AvatarLocator.IsNull(value))
		{
			Vector3 vector = Quaternion.Inverse(AvatarRoot.rotation) * (value.position - AvatarRoot.position);
			float num = vector.y / MmdSkeleton.FootIkRestY;
			if (num > 0.03f && num < 0.15f)
			{
				_rtAutoScale = num;
			}
		}
		if (_boneMap.TryGetValue(HumanBodyBones.LeftUpperLeg, out var value2) && _boneMap.TryGetValue(HumanBodyBones.LeftLowerLeg, out var value3) && _boneMap.TryGetValue(HumanBodyBones.LeftFoot, out var value4) && !AvatarLocator.IsNull(value2) && !AvatarLocator.IsNull(value3) && !AvatarLocator.IsNull(value4))
		{
			float num2 = Vector3.Distance(value2.position, value3.position) + Vector3.Distance(value3.position, value4.position);
			float num3 = num2 / MmdSkeleton.MmdLegChainLength;
			if (num3 > 0.03f && num3 < 0.15f)
			{
				_rtLegScale = num3;
				_rtAutoScale = num3;
			}
		}
		if (_boneMap.TryGetValue(HumanBodyBones.LeftUpperArm, out var value5) && _boneMap.TryGetValue(HumanBodyBones.LeftLowerArm, out var value6) && _boneMap.TryGetValue(HumanBodyBones.LeftHand, out var value7) && !AvatarLocator.IsNull(value5) && !AvatarLocator.IsNull(value6) && !AvatarLocator.IsNull(value7))
		{
			float num4 = Vector3.Distance(value5.position, value6.position) + Vector3.Distance(value6.position, value7.position);
			float num5 = num4 / MmdSkeleton.MmdArmChainLength;
			if (num5 > 0.03f && num5 < 0.15f)
			{
				_rtArmScale = num5;
			}
		}
	}
private float EffectiveArmScale()
	{
		float num = EffectiveRetargetScale();
		if (_rtLegScale < 0.0001f)
		{
			return num * 1.16f;
		}
		return num * (_rtArmScale / _rtLegScale);
	}
private void ApplyLimbIkRetarget(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame, Dictionary<HumanBodyBones, Quaternion> goghWorld)
	{
		EnsureRetargetLoaded();
		bool posArm = _rtPositionMapEnabled && _rtPositionMapArmWeight > 0.001f;
		bool posLeg = _rtPositionMapEnabled && _rtPositionMapLegWeight > 0.001f;
		bool oldArm = _rtArmIkWeight > 0.001f;
		bool oldLeg = _rtLegIkWeight > 0.001f;
		if (!posArm && !posLeg && !oldArm && !oldLeg)
		{
			ApplyLegIK(m, boneMap, st, frame);
			return;
		}
		if (st == null || AvatarLocator.IsNull(st.Root))
		{
			st = CurrentMotion();
		}
		if (st == null || AvatarLocator.IsNull(st.Root))
		{
			return;
		}
		EnsureRetargetLoaded();
		MmdPose mmdPose = MmdSkeleton.Evaluate(m, frame);
		if (st.MmdBasePos == null)
		{
			MmdPose mmdPose2 = MmdSkeleton.Evaluate(m, 0f);
			st.MmdBasePos = new Dictionary<string, Vector3>(StringComparer.Ordinal);
			foreach (KeyValuePair<string, Vector3> item in mmdPose2.Pos)
			{
				st.MmdBasePos[item.Key] = item.Value;
			}
		}
		float num = EffectiveRetargetScale();
		float armScale = EffectiveArmScale();
		Vector3 rootPos = st.Root.position;
		Quaternion rootRot = st.Root.rotation;
		if (posLeg)
		{
			ApplyPositionMapLeg(boneMap, mmdPose, "左足ＩＫ", "左足", "左ひざ", "左足首", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, RestPosOr(HumanBodyBones.LeftFoot, MmdSkeleton.GoghRestFootLocalL), rootPos, rootRot, num, _rtPositionMapLegScale, _rtPositionMapLegWeight, st, goghWorld);
			ApplyPositionMapLeg(boneMap, mmdPose, "右足ＩＫ", "右足", "右ひざ", "右足首", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, RestPosOr(HumanBodyBones.RightFoot, MmdSkeleton.GoghRestFootLocalR), rootPos, rootRot, num, _rtPositionMapLegScale, _rtPositionMapLegWeight, st, goghWorld);
		}
		else if (oldLeg)
		{
			ApplyLegIkTarget(boneMap, mmdPose, st, "左足ＩＫ", "左足", "左ひざ", "左足首", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, MmdSkeleton.GoghRestFootLocalL, rootPos, rootRot, num, _rtLegIkWeight, goghWorld);
			ApplyLegIkTarget(boneMap, mmdPose, st, "右足ＩＫ", "右足", "右ひざ", "右足首", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, MmdSkeleton.GoghRestFootLocalR, rootPos, rootRot, num, _rtLegIkWeight, goghWorld);
		}
		else
		{
			ApplyLegIK(m, boneMap, st, frame);
		}
		if (posArm)
		{
			ApplyPositionMapArm(boneMap, mmdPose, "左腕", "左ひじ", "左手首", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, rootPos, rootRot, armScale, _rtPositionMapArmScale, _rtPositionMapArmWeight);
			ApplyPositionMapArm(boneMap, mmdPose, "右腕", "右ひじ", "右手首", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rootPos, rootRot, armScale, _rtPositionMapArmScale, _rtPositionMapArmWeight);
		}
		else if (oldArm)
		{
			ApplyArmIkTarget(boneMap, mmdPose, "左腕", "左ひじ", "左手首", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, rootRot, armScale, _rtArmIkWeight);
			ApplyArmIkTarget(boneMap, mmdPose, "右腕", "右ひじ", "右手首", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rootRot, armScale, _rtArmIkWeight);
		}
	}
private Vector3 RestPosOr(HumanBodyBones bone, Vector3 fallback)
	{
		if (BoneMapper.GoghRestPos.TryGetValue(bone, out var value) && value.sqrMagnitude > 1e-8f)
		{
			return value;
		}
		return fallback;
	}
private void ApplyPositionMapArm(Dictionary<HumanBodyBones, Transform> boneMap, MmdPose pose, string upperName, string elbowName, string handName, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, Vector3 rootPos, Quaternion rootRot, float baseScale, Vector3 axisScale, float weight)
	{
		if (!boneMap.TryGetValue(upperBone, out var upper) || !boneMap.TryGetValue(lowerBone, out var lower) || !boneMap.TryGetValue(handBone, out var hand) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(hand))
		{
			return;
		}
		if (!pose.Pos.TryGetValue(handName, out var handMmd) || !pose.Pos.TryGetValue(upperName, out var upperMmd))
		{
			return;
		}
		// 虚拟骨骼：手相对上臂的关节位置向量，按各轴比例 × 臂长比例映射到 Gogh，再作为 IK 目标
		// 默认各轴 1.0 时等价于按虚拟骨骼 → Gogh 静止臂长的比例映射；单独调低某轴可压缩该方向伸手。
		Vector3 mapped = Vector3.Scale(handMmd - upperMmd, axisScale) * baseScale;
		Vector3 target = upper.position + rootRot * mapped;
		if (weight < 0.999f)
		{
			target = Vector3.Lerp(hand.position, target, weight);
		}
		Vector3 pole = rootRot * Vector3.forward;
		if (pose.Pos.TryGetValue(elbowName, out var elbowPos) && pose.Pos.TryGetValue(upperName, out var upperPos))
		{
			Vector3 vector2 = elbowPos - upperPos;
			if (vector2.sqrMagnitude > 1e-6f)
			{
				pole = rootRot * vector2.normalized;
			}
		}
		Quaternion localRotation = upper.localRotation;
		Quaternion localRotation2 = lower.localRotation;
		SolveTwoBoneIK(upper, lower, hand, target, pole);
		if (weight < 0.999f)
		{
			upper.localRotation = Quaternion.Slerp(localRotation, upper.localRotation, weight);
			lower.localRotation = Quaternion.Slerp(localRotation2, lower.localRotation, weight);
		}
		// IK 会重写肩/肘的局部旋转，把前面的软压缩限幅重新套到 IK 结果上，
		// 否则位置映射会绕过上肢软膝盖压缩。
		ApplyPostIkLimbLimit(upperBone, upper);
		ApplyPostIkLimbLimit(lowerBone, lower);
		if (pose.Rot.TryGetValue(handName, out var handRot) && BoneMapper.GoghWorld.TryGetValue(handBone, out var handWorld))
		{
			Quaternion desired = rootRot * handRot * BoneMapper.RestAlignFor(handBone) * handWorld;
			if (weight >= 0.999f)
			{
				hand.rotation = desired;
			}
			else
			{
				hand.rotation = Quaternion.Slerp(hand.rotation, desired, weight);
			}
			ApplyPostIkLimbLimit(handBone, hand);
		}
	}
private void ApplyPostIkLimbLimit(HumanBodyBones bone, Transform t)
	{
		if (AvatarLocator.IsNull(t))
		{
			return;
		}
		Quaternion cur = t.localRotation;
		Quaternion limited = ApplyLimbRotationLimit(bone, cur);
		if (limited != cur)
		{
			t.localRotation = limited;
		}
	}
private bool IsAllMapArmRegion(HumanBodyBones bone)
	{
		if (BoneMapper.IsFinger(bone))
		{
			return true;
		}
		return bone == HumanBodyBones.LeftUpperArm || bone == HumanBodyBones.RightUpperArm
			|| bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm
			|| bone == HumanBodyBones.LeftHand || bone == HumanBodyBones.RightHand;
	}
private Dictionary<HumanBodyBones, Vector3> BuildAlignedRestPositions()
	{
		Dictionary<HumanBodyBones, Vector3> result = new Dictionary<HumanBodyBones, Vector3>();
		HashSet<HumanBodyBones> visiting = new HashSet<HumanBodyBones>();
		Vector3 Resolve(HumanBodyBones bone)
		{
			if (result.TryGetValue(bone, out var cached))
			{
				return cached;
			}
			if (!BoneMapper.GoghRestPos.TryGetValue(bone, out var restPos))
			{
				return Vector3.zero;
			}
			Vector3 value;
			if (BoneMapper.GoghParent.TryGetValue(bone, out var parentBone)
				&& BoneMapper.GoghRestPos.TryGetValue(parentBone, out var parentRest)
				&& visiting.Add(bone)
				&& (result.ContainsKey(parentBone) || BoneMapper.GoghRestPos.ContainsKey(parentBone)))
			{
				Vector3 parentAligned = Resolve(parentBone);
				Quaternion parentAlign = BoneMapper.RestAlignFor(parentBone);
				value = parentAligned + parentAlign * (restPos - parentRest);
				visiting.Remove(bone);
			}
			else
			{
				value = restPos;
			}
			result[bone] = value;
			return value;
		}
		foreach (HumanBodyBones bone in BoneMapper.GoghRestPos.Keys)
		{
			Resolve(bone);
		}
		return result;
	}
private Quaternion AllMapBaseWorldRot(HumanBodyBones bone, Transform t, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot)
	{
		if (goghWorld != null && goghWorld.TryGetValue(bone, out var gw))
		{
			return rootRot * gw;
		}
		return !AvatarLocator.IsNull(t) ? t.rotation : Quaternion.identity;
	}
private void AllMapAim(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, HumanBodyBones bone, HumanBodyBones childBone, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, float maxAimDeg = 180f)
	{
		if (!boneMap.TryGetValue(bone, out Transform t) || AvatarLocator.IsNull(t))
		{
			return;
		}
		t.rotation = AllMapBaseWorldRot(bone, t, goghWorld, rootRot);
		if (!boneMap.TryGetValue(childBone, out Transform child) || AvatarLocator.IsNull(child) || !targets.TryGetValue(childBone, out var childTarget))
		{
			return;
		}
		Vector3 cur = child.position - t.position;
		Vector3 want = childTarget - t.position;
		if (cur.sqrMagnitude > 1e-10f && want.sqrMagnitude > 1e-10f)
		{
			Quaternion delta = Quaternion.FromToRotation(cur, want);
			if (maxAimDeg < 179f)
			{
				delta = Quaternion.RotateTowards(Quaternion.identity, delta, maxAimDeg);
			}
			t.rotation = delta * t.rotation;
		}
	}
private void AllMapSetBase(Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones bone, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot)
	{
		if (boneMap.TryGetValue(bone, out Transform t) && !AvatarLocator.IsNull(t))
		{
			t.rotation = AllMapBaseWorldRot(bone, t, goghWorld, rootRot);
		}
	}
private void AllMapFingerChain(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, HumanBodyBones proximal, HumanBodyBones intermediate, HumanBodyBones distal, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot)
	{
		AllMapAim(boneMap, targets, proximal, intermediate, goghWorld, rootRot);
		AllMapAim(boneMap, targets, intermediate, distal, goghWorld, rootRot);
		AllMapSetBase(boneMap, distal, goghWorld, rootRot);
	}
private void AlignAllMapArmLowerRoll(Transform lower, Transform hand, HumanBodyBones lowerBone, MmdPose pose, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot)
	{
		if (AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(hand) || hand.parent != lower || pose == null || goghWorld == null)
		{
			return;
		}
		if (!pose.Rot.TryGetValue(lowerBone == HumanBodyBones.LeftLowerArm ? "左ひじ" : "右ひじ", out _))
		{
			return;
		}
		if (!BoneMapper.GoghWorld.TryGetValue(lowerBone, out _))
		{
			return;
		}
		if (!goghWorld.TryGetValue(lowerBone, out var lowerPoseWorld))
		{
			return;
		}
		Vector3 localHandVec = hand.localPosition;
		if (localHandVec.sqrMagnitude < 1e-10f)
		{
			return;
		}
		// 前臂 bone 对应 MMD 左ひじ/右ひじ，不包含 手捩 的扭转；
		// 手捩/手首的旋转已经包含在 rawLocal[hand] 里，这里不能再把它加到前臂 roll 上。
		Quaternion refWorld = rootRot * lowerPoseWorld;
		Vector3 curDir = hand.position - lower.position;
		if (curDir.sqrMagnitude < 1e-10f)
		{
			return;
		}
		Vector3 rawDir = refWorld * localHandVec.normalized;
		lower.rotation = Quaternion.FromToRotation(rawDir, curDir.normalized) * refWorld;
	}
private void AllMapArmIk(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, Dictionary<HumanBodyBones, Quaternion> rawLocal, MmdPose pose, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot)
	{
		if (!boneMap.TryGetValue(upperBone, out Transform upper) || !boneMap.TryGetValue(lowerBone, out Transform lower) || !boneMap.TryGetValue(handBone, out Transform hand) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(hand))
		{
			return;
		}
		if (!targets.TryGetValue(handBone, out var targetHand))
		{
			return;
		}
		float l1 = Vector3.Distance(upper.position, lower.position);
		float l2 = Vector3.Distance(lower.position, hand.position);
		if (l1 < 0.0001f || l2 < 0.0001f)
		{
			return;
		}
		Vector3 toTarget = targetHand - upper.position;
		float dist = toTarget.magnitude;
		if (dist < 1e-5f)
		{
			return;
		}
		Vector3 dir = toTarget / dist;
		float maxReach = (l1 + l2) * 0.999f;
		float minReach = Mathf.Abs(l1 - l2) + 0.0005f;
		float clampedDist = Mathf.Clamp(dist, minReach, maxReach);
		// 手臂同样使用虚拟骨架的肘内角做接近伸直时的软目标距离，避免目标跨 maxReach 边界时肘部直/弯抽动。
		string armUpperName = upperBone == HumanBodyBones.LeftUpperArm ? "左腕" : "右腕";
		string armElbowName = upperBone == HumanBodyBones.LeftUpperArm ? "左ひじ" : "右ひじ";
		string armHandName = upperBone == HumanBodyBones.LeftUpperArm ? "左手首" : "右手首";
		float virtualElbowInteriorDeg = ComputeVirtualKneeInteriorDeg(pose, armUpperName, armElbowName, armHandName);
		if (virtualElbowInteriorDeg > 0.5f)
		{
			float interior = Mathf.Clamp(virtualElbowInteriorDeg, 1f, 180f) * Mathf.Deg2Rad;
			float cosI = Mathf.Cos(interior);
			float dAngle = Mathf.Sqrt(Mathf.Max(1e-8f, l1 * l1 + l2 * l2 - 2f * l1 * l2 * cosI));
			dAngle = Mathf.Clamp(dAngle, minReach, maxReach);
			float nearStraight = Mathf.Clamp01((virtualElbowInteriorDeg - 160f) / 20f);
			float blend = nearStraight * nearStraight * (3f - 2f * nearStraight);
			clampedDist = Mathf.Lerp(clampedDist, dAngle, blend);
		}
		targetHand = upper.position + dir * clampedDist;
		// 肘部弯曲方向：以虚拟上臂方向为软目标；虚拟肘部接近共线退化时平滑混合到映射肘目标/前向参考，
		// 避免小动作时肘部 pole 在噪声方向间跳动。
		Quaternion invRootQuat = Quaternion.Inverse(rootRot);
		Vector3 dirLocal = invRootQuat * dir;
		Vector3 fallbackPoleLocal = Vector3.zero;
		if (targets.TryGetValue(lowerBone, out var targetElbow))
		{
			Vector3 p = invRootQuat * (targetElbow - upper.position);
			Vector3 perp = p - dirLocal * Vector3.Dot(p, dirLocal);
			if (perp.sqrMagnitude > 1e-8f)
			{
				fallbackPoleLocal = perp.normalized;
			}
		}
		if (fallbackPoleLocal.sqrMagnitude < 1e-8f)
		{
			Vector3 fwd = Vector3.forward - dirLocal * dirLocal.z;
			if (fwd.sqrMagnitude < 1e-6f)
			{
				fwd = Vector3.up - dirLocal * dirLocal.y;
			}
			if (fwd.sqrMagnitude > 1e-8f)
			{
				fallbackPoleLocal = fwd.normalized;
			}
		}
		Vector3 poleLocal = fallbackPoleLocal;
		if (pose != null && pose.Pos.TryGetValue(armUpperName, out var vArmUpper) && pose.Pos.TryGetValue(armElbowName, out var vArmElbow))
		{
			Vector3 virtualUpperArm = vArmElbow - vArmUpper;
			float vuSq = virtualUpperArm.sqrMagnitude;
			if (vuSq > 1e-8f)
			{
				Vector3 upperPerp = virtualUpperArm - dirLocal * Vector3.Dot(virtualUpperArm, dirLocal);
				float ratio = Mathf.Sqrt(Mathf.Max(0f, upperPerp.sqrMagnitude / vuSq));
				float weight = Mathf.Clamp01((ratio - 0.12f) / 0.30f);
				weight = weight * weight * (3f - 2f * weight);
				if (weight > 0.001f && upperPerp.sqrMagnitude > 1e-10f)
				{
					Vector3 virtualPole = upperPerp.normalized;
					Vector3 blendedPole = virtualPole * weight + fallbackPoleLocal * (1f - weight);
					if (blendedPole.sqrMagnitude > 0.01f)
					{
						poleLocal = blendedPole.normalized;
					}
					else if (fallbackPoleLocal.sqrMagnitude > 1e-8f)
					{
						poleLocal = fallbackPoleLocal;
					}
					else
					{
						poleLocal = virtualPole;
					}
				}
			}
		}
		Vector3 pole = poleLocal.sqrMagnitude > 1e-8f ? rootRot * poleLocal : rootRot * Vector3.forward;
		SolveTwoBoneIK(upper, lower, hand, targetHand, pole);
		AlignAllMapArmLowerRoll(lower, hand, lowerBone, pose, goghWorld, rootRot);
		if (rawLocal != null && rawLocal.TryGetValue(handBone, out var handLocal))
		{
			hand.localRotation = handLocal;
		}
		else if (goghWorld.TryGetValue(handBone, out var handWorld))
		{
			hand.rotation = rootRot * handWorld;
		}
	}
private Quaternion ApplyAllMapAnkleLimit(HumanBodyBones footBone, Quaternion localRotation)
	{
		if (!BoneMapper.RestLocal.TryGetValue(footBone, out var rest))
		{
			return localRotation;
		}
		Quaternion delta = Quaternion.Inverse(rest) * localRotation;
		if (delta.w < 0f)
		{
			delta = new Quaternion(0f - delta.x, 0f - delta.y, 0f - delta.z, 0f - delta.w);
		}
		float angle = 2f * Mathf.Acos(Mathf.Clamp(delta.w, -1f, 1f)) * 57.29578f;
		const float startAngle = 40f;
		const float maxAngle = 60f;
		if (angle <= startAngle)
		{
			return localRotation;
		}
		float cap = maxAngle - startAngle;
		float excess = angle - startAngle;
		float excessOut = cap * (1f - Mathf.Exp(-excess / cap));
		float outAngle = Mathf.Min(angle, startAngle + excessOut);
		Quaternion limited = Quaternion.Slerp(Quaternion.identity, delta, outAngle / angle);
		return rest * limited;
	}
private void ApplyAllMapFootLocal(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Quaternion> rawLocal, HumanBodyBones footBone, HumanBodyBones toeBone, Transform foot)
	{
		if (rawLocal != null)
		{
			if (rawLocal.TryGetValue(footBone, out var footLocal))
			{
				foot.localRotation = ApplyAllMapAnkleLimit(footBone, footLocal);
			}
			if (boneMap.TryGetValue(toeBone, out Transform toe) && !AvatarLocator.IsNull(toe) && rawLocal.TryGetValue(toeBone, out var toeLocal))
			{
				toe.localRotation = toeLocal;
			}
		}
	}
private Transform CreateLegHelper(string name)
	{
		GameObject go = new GameObject(name);
		go.transform.SetParent(_legHelperRoot.transform, false);
		return go.transform;
	}
private void EnsureLegHelperBones()
	{
		if (_legHelperRoot != null)
		{
			return;
		}
		_legHelperRoot = new GameObject("APE_LegHelpers");
		UnityEngine.Object.DontDestroyOnLoad(_legHelperRoot);
		_hFootL = CreateLegHelper("APE_FootIKGoal_L");
		_hFootR = CreateLegHelper("APE_FootIKGoal_R");
		_hToeL = CreateLegHelper("APE_ToeIKGoal_L");
		_hToeR = CreateLegHelper("APE_ToeIKGoal_R");
		_hKneeL = CreateLegHelper("APE_KneeHinge_L");
		_hKneeR = CreateLegHelper("APE_KneeHinge_R");
		_hShinL = CreateLegHelper("APE_ShinRollRef_L");
		_hShinR = CreateLegHelper("APE_ShinRollRef_R");
		_upperHelperTransforms = new Transform[UpperHelperMmdNames.Length];
		for (int i = 0; i < UpperHelperMmdNames.Length; i++)
		{
			_upperHelperTransforms[i] = CreateLegHelper("APE_" + UpperHelperMmdNames[i]);
		}
	}
private void UpdateUpperHipHelpers(MmdPose pose, Vector3 hipsWorld, Quaternion rootRot, float scale)
	{
		EnsureLegHelperBones();
		if (_upperHelperTransforms == null || pose == null)
		{
			return;
		}
		Vector3 virtualHips = pose.Pos.TryGetValue("下半身", out var hp) ? hp : Vector3.zero;
		for (int i = 0; i < _upperHelperTransforms.Length; i++)
		{
			Transform h = _upperHelperTransforms[i];
			if (AvatarLocator.IsNull(h))
			{
				continue;
			}
			string name = UpperHelperMmdNames[i];
			if (!pose.Pos.TryGetValue(name, out var local))
			{
				continue;
			}
			Vector3 worldPos = hipsWorld + rootRot * ((local - virtualHips) * scale);
			Quaternion worldRot = rootRot * (pose.Rot.TryGetValue(name, out var mmdRot) ? mmdRot : Quaternion.identity);
			h.SetPositionAndRotation(worldPos, worldRot);
		}
	}
private Transform GetFootHelper(bool isLeft) => isLeft ? _hFootL : _hFootR;
private Transform GetToeHelper(bool isLeft) => isLeft ? _hToeL : _hToeR;
private Transform GetKneeHelper(bool isLeft) => isLeft ? _hKneeL : _hKneeR;
private Transform GetShinHelper(bool isLeft) => isLeft ? _hShinL : _hShinR;
private void SetKneeHingeHelper(bool isLeft, Vector3 axis)
	{
		EnsureLegHelperBones();
		Transform h = GetKneeHelper(isLeft);
		if (h != null && axis.sqrMagnitude > 1e-8f)
		{
			h.rotation = Quaternion.FromToRotation(Vector3.right, axis.normalized);
		}
	}
private void UpdateLegHelperTargets(bool isLeft, Vector3 targetFoot, Transform lower, Transform foot, Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones toeBone, Vector3 hingeAxisWorld)
	{
		EnsureLegHelperBones();
		Transform footHelper = GetFootHelper(isLeft);
		if (footHelper != null)
		{
			footHelper.position = targetFoot;
			footHelper.rotation = foot.rotation;
		}
		Transform kneeHelper = GetKneeHelper(isLeft);
		if (kneeHelper != null)
		{
			kneeHelper.position = lower.position;
			if (hingeAxisWorld.sqrMagnitude > 1e-8f)
			{
				kneeHelper.rotation = Quaternion.FromToRotation(Vector3.right, hingeAxisWorld.normalized);
			}
		}
		if (boneMap.TryGetValue(toeBone, out Transform toe) && !AvatarLocator.IsNull(toe))
		{
			Transform toeHelper = GetToeHelper(isLeft);
			if (toeHelper != null)
			{
				toeHelper.position = toe.position;
				toeHelper.rotation = toe.rotation;
			}
		}
	}
/// <summary>
/// 使用虚拟骨架的 roll 参考辅助点（大腿/小腿各一个偏轴参考点）重建 Gogh 腿骨完整旋转。
/// 三个不共线参考（骨起点、骨子节点、roll 辅助点）确定完整 3D 朝向，折叠/伸直时都不会退化。
/// </summary>
private bool AlignAllMapLegRollByVirtualRef(Transform upper, Transform lower, Transform foot, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, Quaternion rootRot, MmdPose vpose, string vHipName, string vKneeName)
{
	if (vpose == null || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
	{
		return false;
	}
	bool okUpper = false;
	if (vpose.RollRefPos.TryGetValue(vHipName, out var hipRef) && vpose.Pos.TryGetValue(vHipName, out var vHip))
	{
		Vector3 rollDir = hipRef - vHip;
		if (rollDir.sqrMagnitude > 1e-10f)
		{
			okUpper = SetAllMapLegBoneWorldFromRollRef(upper, upperBone, lowerBone, lower.position, rootRot, rollDir.normalized);
		}
	}
	bool okLower = false;
	if (vpose.RollRefPos.TryGetValue(vKneeName, out var kneeRef) && vpose.Pos.TryGetValue(vKneeName, out var vKnee))
	{
		Vector3 rollDir = kneeRef - vKnee;
		if (rollDir.sqrMagnitude > 1e-10f)
		{
			okLower = SetAllMapLegBoneWorldFromRollRef(lower, lowerBone, footBone, foot.position, rootRot, rollDir.normalized);
		}
	}
	return okUpper && okLower;
}
private static Vector3 AllMapForwardPerp(Vector3 dir)
{
	Vector3 d = dir.sqrMagnitude > 1e-10f ? dir.normalized : Vector3.down;
	Vector3 f = Vector3.forward - d * Vector3.Dot(Vector3.forward, d);
	if (f.sqrMagnitude < 1e-6f)
	{
		f = Vector3.right - d * Vector3.Dot(Vector3.right, d);
	}
	if (f.sqrMagnitude < 1e-8f)
	{
		f = Vector3.up - d * Vector3.Dot(Vector3.up, d);
	}
	return f.sqrMagnitude > 1e-8f ? f.normalized : Vector3.forward;
}
private static bool SetAllMapLegBoneWorldFromRollRef(Transform bone, HumanBodyBones boneId, HumanBodyBones childId, Vector3 childWorldPos, Quaternion rootRot, Vector3 rollDirLocal)
{
	if (AvatarLocator.IsNull(bone) || !BoneMapper.GoghWorld.TryGetValue(boneId, out var wb))
	{
		return false;
	}
	if (!BoneMapper.GoghRestPos.TryGetValue(boneId, out var restPos) || !BoneMapper.GoghRestPos.TryGetValue(childId, out var restChild))
	{
		return false;
	}
	Vector3 restDirLocal = restChild - restPos;
	if (restDirLocal.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	restDirLocal.Normalize();
	Vector3 restMarkerLocal = AllMapForwardPerp(restDirLocal);
	Vector3 actualDirW = childWorldPos - bone.position;
	if (actualDirW.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	actualDirW.Normalize();
	Vector3 restDirW = rootRot * restDirLocal;
	Vector3 restMarkerW = rootRot * restMarkerLocal;
	Vector3 actualRollW = rootRot * rollDirLocal;
	actualRollW -= actualDirW * Vector3.Dot(actualRollW, actualDirW);
	if (actualRollW.sqrMagnitude < 1e-8f)
	{
		actualRollW = restMarkerW - actualDirW * Vector3.Dot(restMarkerW, actualDirW);
	}
	if (actualRollW.sqrMagnitude < 1e-8f)
	{
		return false;
	}
	actualRollW.Normalize();
	Quaternion qSwing = Quaternion.FromToRotation(restDirW, actualDirW);
	Vector3 swungMarker = qSwing * restMarkerW;
	swungMarker -= actualDirW * Vector3.Dot(swungMarker, actualDirW);
	if (swungMarker.sqrMagnitude < 1e-8f)
	{
		bone.rotation = qSwing * (rootRot * wb);
		return true;
	}
	swungMarker.Normalize();
	// 绕骨轴显式 twist，避免 roll 参考方向接近相反时 FromToRotation 选任意轴把骨方向带偏、脚被甩飞。
	float twistDeg = Vector3.SignedAngle(swungMarker, actualRollW, actualDirW);
	Quaternion qTwist = Quaternion.AngleAxis(twistDeg, actualDirW);
	bone.rotation = qTwist * qSwing * (rootRot * wb);
	return true;
}
/// <summary>
/// 腿平面 roll 约束：只在虚拟腿折叠退化（虚拟髋膝方向在垂直平面投影接近 0）时，
/// 把大腿/小腿的扭转(roll)作为软目标逐步混向腿平面法线；正常弯曲时保持 IK/虚拟 roll，
/// 避免像之前那样全局强制重建 roll 导致正常行走姿态出现大幅扭转。
/// </summary>
private bool AlignAllMapLegRollByPlane(Transform upper, Transform lower, Transform foot, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, Quaternion rootRot, Vector3 pole, float planeWeight, Vector3 hingeAxisWorld)
{
	if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot) || planeWeight <= 0.001f)
	{
		return false;
	}
	Vector3 lineDir = foot.position - upper.position;
	if (lineDir.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	lineDir.Normalize();
	Vector3 planeNormal = Vector3.Cross(pole, lineDir);
	if (planeNormal.sqrMagnitude < 1e-8f)
	{
		return false;
	}
	planeNormal.Normalize();
	Vector3 signRef = hingeAxisWorld.sqrMagnitude > 1e-8f ? hingeAxisWorld : rootRot * Vector3.right;
	if (Vector3.Dot(planeNormal, signRef) < 0f)
	{
		planeNormal = -planeNormal;
	}
	Vector3 thighDirW = lower.position - upper.position;
	Vector3 shinDirW = foot.position - lower.position;
	if (thighDirW.sqrMagnitude < 1e-10f || shinDirW.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	thighDirW.Normalize();
	shinDirW.Normalize();
	float weight = Mathf.Clamp01(planeWeight);
	bool okUpper = BuildAllMapLegBonePlaneWorld(upperBone, lowerBone, thighDirW, planeNormal, rootRot, out var targetUpper) && BlendAllMapLegBoneRollToward(upper, upperBone, targetUpper, thighDirW, weight);
	bool okLower = BuildAllMapLegBonePlaneWorld(lowerBone, footBone, shinDirW, planeNormal, rootRot, out var targetLower) && BlendAllMapLegBoneRollToward(lower, lowerBone, targetLower, shinDirW, weight);
	return okUpper && okLower;
}
private static bool BuildAllMapLegBonePlaneWorld(HumanBodyBones boneId, HumanBodyBones childId, Vector3 actualDirW, Vector3 planeNormalWorld, Quaternion rootRot, out Quaternion targetWorld)
{
	targetWorld = Quaternion.identity;
	if (!BoneMapper.GoghWorld.TryGetValue(boneId, out var wb))
	{
		return false;
	}
	if (!BoneMapper.GoghRestPos.TryGetValue(boneId, out var restPos) || !BoneMapper.GoghRestPos.TryGetValue(childId, out var restChild))
	{
		return false;
	}
	Vector3 restDirLocal = restChild - restPos;
	if (restDirLocal.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	restDirLocal.Normalize();
	Vector3 restDirW = rootRot * restDirLocal;
	Vector3 restHingeLocal = Vector3.right - restDirLocal * restDirLocal.x;
	if (restHingeLocal.sqrMagnitude < 1e-6f)
	{
		restHingeLocal = Vector3.forward - restDirLocal * restDirLocal.z;
	}
	if (restHingeLocal.sqrMagnitude < 1e-8f)
	{
		return false;
	}
	restHingeLocal.Normalize();
	Vector3 restHingeW = rootRot * restHingeLocal;
	Vector3 targetHingeW = planeNormalWorld - actualDirW * Vector3.Dot(planeNormalWorld, actualDirW);
	if (targetHingeW.sqrMagnitude < 1e-8f)
	{
		return false;
	}
	targetHingeW.Normalize();
	Quaternion restOrientW = rootRot * wb;
	Quaternion qSwing = Quaternion.FromToRotation(restDirW, actualDirW);
	Vector3 swungHinge = qSwing * restHingeW;
	Vector3 swungPerp = swungHinge - actualDirW * Vector3.Dot(swungHinge, actualDirW);
	if (swungPerp.sqrMagnitude > 1e-8f)
	{
		swungPerp.Normalize();
		float twistDeg = Vector3.SignedAngle(swungPerp, targetHingeW, actualDirW);
		Quaternion qTwist = Quaternion.AngleAxis(twistDeg, actualDirW);
		targetWorld = qTwist * qSwing * restOrientW;
	}
	else
	{
		targetWorld = qSwing * restOrientW;
	}
	return true;
}
private static bool BlendAllMapLegBoneRollToward(Transform bone, HumanBodyBones boneId, Quaternion targetWorld, Vector3 axisWorld, float weight)
{
	if (AvatarLocator.IsNull(bone) || !BoneMapper.GoghWorld.TryGetValue(boneId, out var wb) || axisWorld.sqrMagnitude < 1e-10f)
	{
		return false;
	}
	if (weight >= 0.999f)
	{
		bone.rotation = targetWorld;
		return true;
	}
	Vector3 hingeLocal = Quaternion.Inverse(wb) * Vector3.right;
	Vector3 curHinge = bone.rotation * hingeLocal;
	Vector3 targetHinge = targetWorld * hingeLocal;
	curHinge -= axisWorld * Vector3.Dot(curHinge, axisWorld);
	targetHinge -= axisWorld * Vector3.Dot(targetHinge, axisWorld);
	if (curHinge.sqrMagnitude < 1e-8f || targetHinge.sqrMagnitude < 1e-8f)
	{
		return false;
	}
	curHinge.Normalize();
	targetHinge.Normalize();
	float angle = Vector3.SignedAngle(curHinge, targetHinge, axisWorld);
	if (Mathf.Abs(angle) < 0.001f)
	{
		return true;
	}
	bone.rotation = Quaternion.AngleAxis(angle * weight, axisWorld) * bone.rotation;
	return true;
}
private void ApplyAllMapAnkleJointLimit(Transform foot, HumanBodyBones footBone)
	{
		if (AvatarLocator.IsNull(foot) || !BoneMapper.RestLocal.TryGetValue(footBone, out var rest))
		{
			return;
		}
		Quaternion delta = Quaternion.Inverse(rest) * foot.localRotation;
		if (delta.w < 0f)
		{
			delta = new Quaternion(0f - delta.x, 0f - delta.y, 0f - delta.z, 0f - delta.w);
		}
		float angle = 2f * Mathf.Acos(Mathf.Clamp(delta.w, -1f, 1f)) * 57.29578f;
		float maxDeg = footBone == HumanBodyBones.LeftFoot ? MmdSkeleton.AnkleMaxAngleDegL : MmdSkeleton.AnkleMaxAngleDegR;
		if (angle <= maxDeg || angle < 0.01f)
		{
			return;
		}
		Quaternion limited = Quaternion.RotateTowards(Quaternion.identity, delta, maxDeg);
		foot.localRotation = rest * limited;
	}
private void ApplyAllMapFootFromSolved(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, Dictionary<HumanBodyBones, Quaternion> rawLocal, HumanBodyBones footBone, HumanBodyBones toeBone, Transform foot)
	{
		if (goghWorld != null && goghWorld.TryGetValue(footBone, out var footWorld))
		{
			foot.rotation = rootRot * footWorld;
		}
		else if (rawLocal != null && rawLocal.TryGetValue(footBone, out var footLocal))
		{
			foot.localRotation = ApplyAllMapAnkleLimit(footBone, footLocal);
		}
		if (boneMap.TryGetValue(toeBone, out Transform toe) && !AvatarLocator.IsNull(toe))
		{
			if (goghWorld != null && goghWorld.TryGetValue(toeBone, out var toeWorld))
			{
				toe.rotation = rootRot * toeWorld;
			}
			else if (rawLocal != null && rawLocal.TryGetValue(toeBone, out var toeLocal))
			{
				toe.localRotation = toeLocal;
			}
		}
	}
private static bool IsFiniteQuat(Quaternion q)
	{
		return !float.IsNaN(q.x) && !float.IsNaN(q.y) && !float.IsNaN(q.z) && !float.IsNaN(q.w)
			&& !float.IsInfinity(q.x) && !float.IsInfinity(q.y) && !float.IsInfinity(q.z) && !float.IsInfinity(q.w);
	}
private static float ComputeVirtualKneeInteriorDeg(MmdPose pose, string hipName, string kneeName, string ankleName)
	{
		if (pose == null || !pose.Pos.TryGetValue(hipName, out var h) || !pose.Pos.TryGetValue(kneeName, out var k) || !pose.Pos.TryGetValue(ankleName, out var a))
		{
			return 0f;
		}
		Vector3 v1 = h - k;
		Vector3 v2 = a - k;
		if (v1.sqrMagnitude < 1e-10f || v2.sqrMagnitude < 1e-10f)
		{
			return 0f;
		}
		return Vector3.Angle(v1, v2);
	}
private void AlignAllMapFootToVirtualToe(Dictionary<HumanBodyBones, Transform> boneMap, MmdPose pose, Transform foot, HumanBodyBones footBone, HumanBodyBones toeBone, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, bool isLeft)
	{
		if (pose == null || AvatarLocator.IsNull(foot) || !boneMap.TryGetValue(toeBone, out Transform toe) || AvatarLocator.IsNull(toe))
		{
			return;
		}
		string ankleV = isLeft ? "左足首" : "右足首";
		string toeV = isLeft ? "左つま先" : "右つま先";
		if (!pose.Pos.TryGetValue(ankleV, out var va) || !pose.Pos.TryGetValue(toeV, out var vt))
		{
			return;
		}
		Vector3 dirV = vt - va;
		Vector3 localToe = toe.localPosition;
		if (dirV.sqrMagnitude < 1e-10f || localToe.sqrMagnitude < 1e-10f)
		{
			return;
		}
		Vector3 curDir = foot.rotation * localToe.normalized;
		Vector3 targetDir = rootRot * dirV.normalized;
		if (curDir.sqrMagnitude > 1e-10f && targetDir.sqrMagnitude > 1e-10f)
		{
			foot.rotation = Quaternion.FromToRotation(curDir, targetDir) * foot.rotation;
		}
		if (goghWorld != null && goghWorld.TryGetValue(toeBone, out var toeWorld))
		{
			toe.rotation = rootRot * toeWorld;
		}
	}
private void AllMapLegIk(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, HumanBodyBones toeBone, Dictionary<HumanBodyBones, Quaternion> rawLocal, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, ModelMotion st, bool isLeft, Vector3 hingeAxisWorld, MmdPose vpose, float virtualKneeInteriorDeg)
	{
		if (!boneMap.TryGetValue(upperBone, out Transform upper) || !boneMap.TryGetValue(lowerBone, out Transform lower) || !boneMap.TryGetValue(footBone, out Transform foot) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		if (!targets.TryGetValue(footBone, out var targetFoot))
		{
			return;
		}
		float l1 = Vector3.Distance(upper.position, lower.position);
		float l2 = Vector3.Distance(lower.position, foot.position);
		if (l1 < 0.0001f || l2 < 0.0001f)
		{
			return;
		}
		Vector3 toTarget = targetFoot - upper.position;
		float dist = toTarget.magnitude;
		if (dist < 1e-5f)
		{
			return;
		}
		Vector3 dir = toTarget / dist;
		float maxReach = (l1 + l2) * 0.999f;
		float minKneeInteriorDeg = Mathf.Max(isLeft ? MmdSkeleton.KneeMinInteriorDegL : MmdSkeleton.KneeMinInteriorDegR, _rtHipsLegMinKneeDeg);
		minKneeInteriorDeg = Mathf.Clamp(minKneeInteriorDeg, 1f, 175f);
		float cosMin = Mathf.Cos(Mathf.Max(1f, minKneeInteriorDeg) * Mathf.Deg2Rad);
		float dMinKnee = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 + l2 * l2 - 2f * l1 * l2 * cosMin));
		float minReach = Mathf.Max(Mathf.Abs(l1 - l2) + 0.0005f, dMinKnee);
		float clampedDist = Mathf.Clamp(dist, minReach, maxReach);
		if (virtualKneeInteriorDeg >= 0f)
		{
			// 接近伸直和深度折叠两端都用虚拟膝盖角反算 Gogh 距离：
			// 两端都是两骨三角的奇异区（cosA→±1，膝盖高度对距离平方根敏感），
			// 直接用映射脚目标距离会让膝盖在直/弯或折/伸之间抽动。
			float interior = Mathf.Clamp(virtualKneeInteriorDeg, Mathf.Max(1f, minKneeInteriorDeg), 180f) * Mathf.Deg2Rad;
			float cosI = Mathf.Cos(interior);
			float dAngle = Mathf.Sqrt(Mathf.Max(1e-8f, l1 * l1 + l2 * l2 - 2f * l1 * l2 * cosI));
			dAngle = Mathf.Clamp(dAngle, minReach, maxReach);
			float nearStraight = Mathf.Clamp01((virtualKneeInteriorDeg - 160f) / 20f);
			nearStraight = nearStraight * nearStraight * (3f - 2f * nearStraight);
			float nearFold = Mathf.Clamp01((50f - virtualKneeInteriorDeg) / 35f);
			nearFold = nearFold * nearFold * (3f - 2f * nearFold);
			float blend = Mathf.Max(nearStraight, nearFold);
			clampedDist = Mathf.Lerp(clampedDist, dAngle, blend);
		}
		targetFoot = upper.position + dir * clampedDist;
		// 膝盖弯曲方向：虚拟骨架“髋→膝”方向是软目标（投影到 Gogh 髋→脚方向的垂直平面）。
		// 当虚拟腿与髋脚连线接近共线（如 MMD 大小腿不等长导致的完全折叠）时，
		// 该方向在垂直平面上的分量趋于 0，此时平滑退化到由骨盆朝向决定的前方膝弯平面，
		// 而不是让噪声/铰链轴把膝盖甩到侧面。
		Quaternion invRootQuat = Quaternion.Inverse(rootRot);
		Vector3 dirLocal = invRootQuat * dir;
		Vector3 pelvisForwardLocal = Vector3.forward;
		if (vpose != null && vpose.Rot.TryGetValue("下半身", out var pelvisRot))
		{
			pelvisForwardLocal = pelvisRot * Vector3.forward;
		}
		Vector3 forwardPerp = pelvisForwardLocal - dirLocal * Vector3.Dot(pelvisForwardLocal, dirLocal);
		if (forwardPerp.sqrMagnitude < 1e-6f)
		{
			forwardPerp = Vector3.forward - dirLocal * dirLocal.z;
		}
		if (forwardPerp.sqrMagnitude < 1e-8f)
		{
			forwardPerp = Vector3.up - dirLocal * dirLocal.y;
		}
		Vector3 pelvisPoleLocal = forwardPerp.sqrMagnitude > 1e-8f ? forwardPerp.normalized : Vector3.zero;
		Vector3 poleLocal = pelvisPoleLocal;
		// 只有虚拟腿深度折叠（膝盖内角很小）时，虚拟大腿 roll 才不稳定、需要腿平面 roll 软目标；
		// 接近伸直时投影比例也小但 pole 的微小噪声不能拿去重建 roll，否则会把正常行走的腿扭起来。
		float foldWeight = Mathf.Clamp01((60f - virtualKneeInteriorDeg) / 40f);
		float planeTwistWeight = foldWeight * foldWeight * (3f - 2f * foldWeight);
		string vHipName = isLeft ? "左足" : "右足";
		string vKneeName = isLeft ? "左ひざ" : "右ひざ";
		if (vpose != null && vpose.Pos.TryGetValue(vHipName, out var vHipPos) && vpose.Pos.TryGetValue(vKneeName, out var vKneePos))
		{
			Vector3 virtualThigh = vKneePos - vHipPos;
			float vtSq = virtualThigh.sqrMagnitude;
			if (vtSq > 1e-8f)
			{
				Vector3 thighPerp = virtualThigh - dirLocal * Vector3.Dot(virtualThigh, dirLocal);
				float ratio = Mathf.Sqrt(Mathf.Max(0f, thighPerp.sqrMagnitude / vtSq));
				float thighWeight = Mathf.Clamp01((ratio - 0.12f) / 0.30f);
				thighWeight = thighWeight * thighWeight * (3f - 2f * thighWeight);
				if (thighWeight > 0.001f && thighPerp.sqrMagnitude > 1e-10f)
				{
					Vector3 thighPole = thighPerp.normalized;
					Vector3 blendedPole = thighPole * thighWeight + pelvisPoleLocal * (1f - thighWeight);
					if (blendedPole.sqrMagnitude > 0.01f)
					{
						poleLocal = blendedPole.normalized;
					}
					else if (pelvisPoleLocal.sqrMagnitude > 1e-8f)
					{
						poleLocal = pelvisPoleLocal;
					}
					else
					{
						poleLocal = thighPole;
					}
				}
			}
		}
		Vector3 pole = poleLocal.sqrMagnitude > 1e-8f ? rootRot * poleLocal : Vector3.zero;
		EnsureLegHelperBones();
		Transform kneeHelperRef = GetKneeHelper(isLeft);
		Vector3 hingeAxis = kneeHelperRef != null ? kneeHelperRef.right : hingeAxisWorld;
		if (pole.sqrMagnitude < 1e-8f)
		{
			pole = Vector3.Cross(dir, hingeAxis);
		}
		if (pole.sqrMagnitude < 1e-8f)
		{
			Vector3 fwd = rootRot * Vector3.forward;
			pole = fwd - dir * Vector3.Dot(fwd, dir);
		}
		if (pole.sqrMagnitude < 1e-8f)
		{
			return;
		}
		Quaternion fallbackUpper = upper.localRotation;
		Quaternion fallbackLower = lower.localRotation;
		SolveTwoBoneIK(upper, lower, foot, targetFoot, pole);
		if (!AlignAllMapLegRollByVirtualRef(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, vpose, vHipName, vKneeName))
		{
			AlignAllMapLegRollByPlane(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, pole, planeTwistWeight, hingeAxis);
		}
		ApplyAllMapFootFromSolved(boneMap, goghWorld, rootRot, rawLocal, footBone, toeBone, foot);
		AlignAllMapFootToVirtualToe(boneMap, vpose, foot, footBone, toeBone, goghWorld, rootRot, isLeft);
		ApplyAllMapAnkleJointLimit(foot, footBone);
		if (!IsFiniteQuat(upper.localRotation) || !IsFiniteQuat(lower.localRotation))
		{
			upper.localRotation = fallbackUpper;
			lower.localRotation = fallbackLower;
		}
		UpdateLegHelperTargets(isLeft, targetFoot, lower, foot, boneMap, toeBone, hingeAxisWorld);
		// 脚腕/脚尖地板约束：
		// - 脚踝本身穿地时才整体抬脚；
		// - 脚尖穿地时直接用方向限制脚掌俯仰（把脚尖方向垂直分量夹到允许值），不抬整只脚。
		if (_groundPlaneValid)
		{
			Transform toe = null;
			boneMap.TryGetValue(toeBone, out toe);
			if (AvatarLocator.IsNull(toe))
			{
				toe = null;
			}
			Vector3 normal = _groundPlaneNormal;
			Vector3 planePoint = _groundPlanePoint + normal * _rtFloorOffset;
			float scale = _groundPlaneScale > 0.0001f ? _groundPlaneScale : 1f;
			float footMin = MmdSkeleton.GoghRestFootHeight * scale;
			float toeMin = MmdSkeleton.GoghRestToeHeight * scale;
			float heelRemaining = Mathf.Clamp(_rtHeelHeight, 0f, 0.5f);
			for (int i = 0; i < 4; i++)
			{
				float footH = Vector3.Dot(foot.position - planePoint, normal);
				float footNeed = footMin - footH;
				if (footNeed > 0.0005f)
				{
					targetFoot += normal * footNeed;
					Vector3 to2 = targetFoot - upper.position;
					float d2 = to2.magnitude;
					if (d2 > 1e-5f)
					{
						float cd = Mathf.Clamp(d2, minReach, maxReach);
						targetFoot = upper.position + to2 / d2 * cd;
					}
					SolveTwoBoneIK(upper, lower, foot, targetFoot, pole);
					if (!AlignAllMapLegRollByVirtualRef(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, vpose, vHipName, vKneeName))
					{
						AlignAllMapLegRollByPlane(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, pole, planeTwistWeight, hingeAxis);
					}
					ApplyAllMapFootFromSolved(boneMap, goghWorld, rootRot, rawLocal, footBone, toeBone, foot);
					AlignAllMapFootToVirtualToe(boneMap, vpose, foot, footBone, toeBone, goghWorld, rootRot, isLeft);
					ApplyAllMapAnkleJointLimit(foot, footBone);
					UpdateLegHelperTargets(isLeft, targetFoot, lower, foot, boneMap, toeBone, hingeAxisWorld);
					continue;
				}
				if (toe != null)
				{
					if (heelRemaining > 0.0005f)
					{
						float toePen = toeMin - Vector3.Dot(toe.position - planePoint, normal);
						if (toePen > 0.0005f)
						{
							float lift = Mathf.Min(toePen, heelRemaining);
							heelRemaining -= lift;
							targetFoot += normal * lift;
							Vector3 to3 = targetFoot - upper.position;
							float d3 = to3.magnitude;
							if (d3 > 1e-5f)
							{
								float cd3 = Mathf.Clamp(d3, minReach, maxReach);
								targetFoot = upper.position + to3 / d3 * cd3;
							}
							SolveTwoBoneIK(upper, lower, foot, targetFoot, pole);
							if (!AlignAllMapLegRollByVirtualRef(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, vpose, vHipName, vKneeName))
							{
								AlignAllMapLegRollByPlane(upper, lower, foot, upperBone, lowerBone, footBone, rootRot, pole, planeTwistWeight, hingeAxis);
							}
							ApplyAllMapFootFromSolved(boneMap, goghWorld, rootRot, rawLocal, footBone, toeBone, foot);
							AlignAllMapFootToVirtualToe(boneMap, vpose, foot, footBone, toeBone, goghWorld, rootRot, isLeft);
							ApplyAllMapAnkleJointLimit(foot, footBone);
							UpdateLegHelperTargets(isLeft, targetFoot, lower, foot, boneMap, toeBone, hingeAxisWorld);
							continue;
						}
					}
					Vector3 v = toe.position - foot.position;
					float vLen = v.magnitude;
					if (vLen > 1e-5f)
					{
						// toeMin >= footH + v.normal  <=>  v/|v| 的垂直分量 >= (toeMin-footH)/vLen
						float vmin = (toeMin - footH) / vLen;
						if (vmin < 1f)
						{
							vmin = Mathf.Max(vmin, -0.98f);
							float curVNorm = Vector3.Dot(v, normal) / vLen;
							if (curVNorm < vmin - 1e-6f)
							{
								Vector3 horizComp = v - normal * Vector3.Dot(v, normal);
								Vector3 hdir;
								if (horizComp.sqrMagnitude > 1e-10f)
								{
									hdir = horizComp.normalized;
								}
								else
								{
									Vector3 fwd = rootRot * Vector3.forward;
									fwd -= normal * Vector3.Dot(fwd, normal);
									if (fwd.sqrMagnitude < 1e-6f)
									{
										fwd = rootRot * Vector3.right;
										fwd -= normal * Vector3.Dot(fwd, normal);
									}
									hdir = fwd.sqrMagnitude > 1e-8f ? fwd.normalized : Vector3.forward;
								}
								float horizMag = Mathf.Sqrt(Mathf.Max(0f, 1f - vmin * vmin));
								Vector3 targetDir = hdir * horizMag + normal * vmin;
								Vector3 curDir = v / vLen;
								Vector3 axis = Vector3.Cross(curDir, targetDir);
								if (axis.sqrMagnitude > 1e-12f)
								{
									float angDeg = Mathf.Atan2(axis.magnitude, Vector3.Dot(curDir, targetDir)) * Mathf.Rad2Deg;
									foot.rotation = Quaternion.AngleAxis(angDeg, axis.normalized) * foot.rotation;
									if (goghWorld != null && goghWorld.TryGetValue(toeBone, out var toeWorld))
									{
										toe.rotation = rootRot * toeWorld;
									}
									ApplyAllMapAnkleJointLimit(foot, footBone);
									UpdateLegHelperTargets(isLeft, targetFoot, lower, foot, boneMap, toeBone, hingeAxisWorld);
								}
							}
						}
					}
				}
				break;
			}
		}
	}
/// <summary>
/// 初始脚目标沿地面法线夹到脚底最低高度，避免脚目标本身穿地后干扰 Hips 腿长反馈。
/// 后续 AllMapLegIk 内部还会按实际脚/脚趾高度做精确地板修正。
/// </summary>
private void ClampAllMapFootTargetsToFloor(Dictionary<HumanBodyBones, Vector3> targets)
{
	if (!_groundPlaneValid || targets == null)
	{
		return;
	}
	Vector3 normal = _groundPlaneNormal.normalized;
	Vector3 point = _groundPlanePoint + normal * _rtFloorOffset;
	float scale = _groundPlaneScale > 0.0001f ? _groundPlaneScale : 1f;
	float minHeight = MmdSkeleton.GoghRestFootHeight * scale;
	ClampOneFootTargetToFloor(targets, HumanBodyBones.LeftFoot, point, normal, minHeight);
	ClampOneFootTargetToFloor(targets, HumanBodyBones.RightFoot, point, normal, minHeight);
}
private static void ClampOneFootTargetToFloor(Dictionary<HumanBodyBones, Vector3> targets, HumanBodyBones footBone, Vector3 point, Vector3 normal, float minHeight)
{
	if (targets.TryGetValue(footBone, out var target))
	{
		float current = Vector3.Dot(target - point, normal);
		if (current < minHeight)
		{
			targets[footBone] = target + normal * (minHeight - current);
		}
	}
}
/// <summary>
/// 连续接地权重：不做 grounded/airborne 硬状态判断，只按脚目标离地高度平滑衰减。
/// 脚底在地面高度时权重 1，离地超过 contactMargin 后权重 0，中间 smoothstep。
/// </summary>
private float AllMapFootGroundWeight(Vector3 footPoint)
{
	if (!_groundPlaneValid)
	{
		return 1f;
	}
	Vector3 normal = _groundPlaneNormal.normalized;
	Vector3 planePoint = _groundPlanePoint + normal * _rtFloorOffset;
	float scale = _groundPlaneScale > 0.0001f ? _groundPlaneScale : 1f;
	float footRestH = MmdSkeleton.GoghRestFootHeight * scale;
	float margin = 0.08f * scale;
	float h = Vector3.Dot(footPoint - planePoint, normal) - footRestH;
	if (h <= 0f)
	{
		return 1f;
	}
	if (h >= margin || margin < 0.0001f)
	{
		return 0f;
	}
	float t = 1f - h / margin;
	return t * t * (3f - 2f * t);
}
/// <summary>
/// Hips + 双脚软联合求解（第二阶段：可达约束改为软目标，IK 只近似靠近脚目标）。
/// 变量为 Hips 三维修正量 delta 与左右脚目标：
/// - VMD Hips / 脚目标作为软目标；
/// - 腿长可达区间作为带接地权重的软约束，按权重在 Hips 与脚目标之间分摊误差：
///   贴地脚主要由 Hips 吸收（脚目标基本不动），抬起的脚主要由脚目标自身投影；
/// - 地板单边投影在每轮迭代内执行，和可达约束一起收敛，而不是 IK 后再硬修。
/// 求解完成后 Hips/脚目标已基本满足约束，腿部 IK 只需要逼近收敛后的目标。
/// </summary>
private void SolveAllMapHipsSoft(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, MmdPose vpose, Quaternion rootRot)
{
	if (boneMap == null || targets == null || _rtHipsLegMinKneeDeg <= 0.01f)
	{
		return;
	}
	if (!boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hips) || AvatarLocator.IsNull(hips))
	{
		return;
	}
	if (!boneMap.TryGetValue(HumanBodyBones.LeftUpperLeg, out Transform leftUpper) || !boneMap.TryGetValue(HumanBodyBones.LeftLowerLeg, out Transform leftLower) || !boneMap.TryGetValue(HumanBodyBones.LeftFoot, out Transform leftFoot) || AvatarLocator.IsNull(leftUpper) || AvatarLocator.IsNull(leftLower) || AvatarLocator.IsNull(leftFoot))
	{
		return;
	}
	if (!boneMap.TryGetValue(HumanBodyBones.RightUpperLeg, out Transform rightUpper) || !boneMap.TryGetValue(HumanBodyBones.RightLowerLeg, out Transform rightLower) || !boneMap.TryGetValue(HumanBodyBones.RightFoot, out Transform rightFoot) || AvatarLocator.IsNull(rightUpper) || AvatarLocator.IsNull(rightLower) || AvatarLocator.IsNull(rightFoot))
	{
		return;
	}
	if (!targets.TryGetValue(HumanBodyBones.LeftFoot, out var leftTarget) || !targets.TryGetValue(HumanBodyBones.RightFoot, out var rightTarget))
	{
		return;
	}
	Vector3 normal = _groundPlaneValid ? _groundPlaneNormal.normalized : Vector3.up;
	float minKneeInteriorDeg = Mathf.Clamp(_rtHipsLegMinKneeDeg, 1f, 175f);
	float cosMin = Mathf.Cos(minKneeInteriorDeg * Mathf.Deg2Rad);
	float leftL1 = Vector3.Distance(leftUpper.position, leftLower.position);
	float leftL2 = Vector3.Distance(leftLower.position, leftFoot.position);
	float rightL1 = Vector3.Distance(rightUpper.position, rightLower.position);
	float rightL2 = Vector3.Distance(rightLower.position, rightFoot.position);
	if (leftL1 < 0.0001f || leftL2 < 0.0001f || rightL1 < 0.0001f || rightL2 < 0.0001f)
	{
		return;
	}
	float leftMinReach = Mathf.Max(Mathf.Abs(leftL1 - leftL2) + 0.0005f, Mathf.Sqrt(Mathf.Max(0f, leftL1 * leftL1 + leftL2 * leftL2 - 2f * leftL1 * leftL2 * cosMin)));
	float rightMinReach = Mathf.Max(Mathf.Abs(rightL1 - rightL2) + 0.0005f, Mathf.Sqrt(Mathf.Max(0f, rightL1 * rightL1 + rightL2 * rightL2 - 2f * rightL1 * rightL2 * cosMin)));
	float leftMaxReach = (leftL1 + leftL2) * 0.998f;
	float rightMaxReach = (rightL1 + rightL2) * 0.998f;
	if (leftMinReach >= leftMaxReach || rightMinReach >= rightMaxReach)
	{
		return;
	}
	Vector3 leftFootTarget = leftTarget;
	Vector3 rightFootTarget = rightTarget;
	Vector3 leftUpper0 = leftUpper.position;
	Vector3 rightUpper0 = rightUpper.position;
	Vector3 delta = Vector3.zero;
	float totalLegLen = Mathf.Max(leftL1 + leftL2, rightL1 + rightL2);
	float maxHorizontal = totalLegLen * 0.20f;
	float maxUp = totalLegLen * 0.35f;
	float maxDown = totalLegLen * 0.35f;
	Vector3 floorPoint = _groundPlanePoint + normal * _rtFloorOffset;
	float floorScale = _groundPlaneScale > 0.0001f ? _groundPlaneScale : 1f;
	float footMinHeight = MmdSkeleton.GoghRestFootHeight * floorScale;
	float kneeRadius = 0.018f * floorScale;
	Quaternion invRoot = Quaternion.Inverse(rootRot);
	const int iterations = 24;
	const float anchorPull = 0.015f;
	const float relaxation = 0.6f;
	for (int iter = 0; iter < iterations; iter++)
	{
		// 软锚定：每轮把 Hips 修正拉回 VMD 期望位置一点，避免根位置长期漂移。
		delta *= 1f - anchorPull;
		float leftWeight = AllMapFootGroundWeight(leftFootTarget);
		float rightWeight = AllMapFootGroundWeight(rightFootTarget);
		ApplySoftLegReach(ref delta, ref leftFootTarget, leftUpper0, normal, leftMinReach, leftMaxReach, leftWeight, relaxation);
		if (_groundPlaneValid)
		{
			ClampOneFootPointToFloor(ref leftFootTarget, floorPoint, normal, footMinHeight);
		}
		ApplySoftLegReach(ref delta, ref rightFootTarget, rightUpper0, normal, rightMinReach, rightMaxReach, rightWeight, relaxation);
		if (_groundPlaneValid)
		{
			ClampOneFootPointToFloor(ref rightFootTarget, floorPoint, normal, footMinHeight);
		}
		// 膝盖地板碰撞约束反馈给 Hips：膝盖低于地面半径时沿地板法线抬 Hips，后续迭代会重新分配脚目标/腿长误差。
		if (_groundPlaneValid)
		{
			ApplySoftKneeFloorConstraint(ref delta, leftUpper0, leftFootTarget, leftL1, leftL2, leftMinReach, leftMaxReach, vpose, true, invRoot, rootRot, normal, floorPoint, kneeRadius, relaxation);
			ApplySoftKneeFloorConstraint(ref delta, rightUpper0, rightFootTarget, rightL1, rightL2, rightMinReach, rightMaxReach, vpose, false, invRoot, rootRot, normal, floorPoint, kneeRadius, relaxation);
		}
		// 限制根修正范围：水平少量、上下适度。
		float alongNormal = Vector3.Dot(delta, normal);
		Vector3 horizontal = delta - normal * alongNormal;
		float horizontalMag = horizontal.magnitude;
		if (horizontalMag > maxHorizontal && horizontalMag > 1e-6f)
		{
			horizontal *= maxHorizontal / horizontalMag;
		}
		alongNormal = Mathf.Clamp(alongNormal, -maxDown, maxUp);
		delta = horizontal + normal * alongNormal;
	}
	targets[HumanBodyBones.LeftFoot] = leftFootTarget;
	targets[HumanBodyBones.RightFoot] = rightFootTarget;
	if (delta.sqrMagnitude > 0.00000001f)
	{
		hips.position += delta;
	}
}
private static Vector3 ComputeAllMapLegPoleLocalForSolver(MmdPose vpose, bool isLeft, Vector3 dirLocal)
{
	Vector3 pelvisForwardLocal = Vector3.forward;
	if (vpose != null && vpose.Rot.TryGetValue("下半身", out var pelvisRot))
	{
		pelvisForwardLocal = pelvisRot * Vector3.forward;
	}
	Vector3 forwardPerp = pelvisForwardLocal - dirLocal * Vector3.Dot(pelvisForwardLocal, dirLocal);
	if (forwardPerp.sqrMagnitude < 1e-6f)
	{
		forwardPerp = Vector3.forward - dirLocal * dirLocal.z;
	}
	if (forwardPerp.sqrMagnitude < 1e-8f)
	{
		forwardPerp = Vector3.up - dirLocal * dirLocal.y;
	}
	Vector3 pelvisPoleLocal = forwardPerp.sqrMagnitude > 1e-8f ? forwardPerp.normalized : Vector3.zero;
	if (vpose == null)
	{
		return pelvisPoleLocal;
	}
	string vHipName = isLeft ? "左足" : "右足";
	string vKneeName = isLeft ? "左ひざ" : "右ひざ";
	if (vpose.Pos.TryGetValue(vHipName, out var vHipPos) && vpose.Pos.TryGetValue(vKneeName, out var vKneePos))
	{
		Vector3 virtualThigh = vKneePos - vHipPos;
		float vtSq = virtualThigh.sqrMagnitude;
		if (vtSq > 1e-8f)
		{
			Vector3 thighPerp = virtualThigh - dirLocal * Vector3.Dot(virtualThigh, dirLocal);
			float ratio = Mathf.Sqrt(Mathf.Max(0f, thighPerp.sqrMagnitude / vtSq));
			float thighWeight = Mathf.Clamp01((ratio - 0.12f) / 0.30f);
			thighWeight = thighWeight * thighWeight * (3f - 2f * thighWeight);
			if (thighWeight > 0.001f && thighPerp.sqrMagnitude > 1e-10f)
			{
				Vector3 blended = thighPerp.normalized * thighWeight + pelvisPoleLocal * (1f - thighWeight);
				if (blended.sqrMagnitude > 0.01f)
				{
					return blended.normalized;
				}
			}
		}
	}
	return pelvisPoleLocal;
}
private static void ApplySoftKneeFloorConstraint(ref Vector3 delta, Vector3 upper0, Vector3 footTarget, float l1, float l2, float minReach, float maxReach, MmdPose vpose, bool isLeft, Quaternion invRoot, Quaternion rootRot, Vector3 normal, Vector3 floorPoint, float kneeRadius, float relaxation)
{
	Vector3 upper = upper0 + delta;
	Vector3 toTarget = footTarget - upper;
	float dist = toTarget.magnitude;
	if (dist < 1e-5f)
	{
		return;
	}
	Vector3 dir = toTarget / dist;
	float d = Mathf.Clamp(dist, minReach, maxReach);
	float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
	float proj = l1 * cosA;
	float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - proj * proj));
	Vector3 dirLocal = invRoot * dir;
	Vector3 poleLocal = ComputeAllMapLegPoleLocalForSolver(vpose, isLeft, dirLocal);
	Vector3 poleWorld = rootRot * poleLocal;
	Vector3 knee = upper + dir * proj + poleWorld * h;
	float kneeHeight = Vector3.Dot(knee - floorPoint, normal);
	float pen = kneeRadius - kneeHeight;
	if (pen > 0.0005f && poleLocal.sqrMagnitude > 1e-8f)
	{
		delta += normal * (pen * relaxation);
	}
}
private static void ClampOneFootPointToFloor(ref Vector3 foot, Vector3 point, Vector3 normal, float minHeight)
{
	float current = Vector3.Dot(foot - point, normal);
	if (current < minHeight)
	{
		foot += normal * (minHeight - current);
	}
}
private static void ApplySoftLegReach(ref Vector3 delta, ref Vector3 foot, Vector3 upper0, Vector3 normal, float minReach, float maxReach, float weight, float relaxation)
{
	Vector3 upper = upper0 + delta;
	Vector3 toTarget = foot - upper;
	float alongNormal = Vector3.Dot(toTarget, normal);
	if (alongNormal > 0.001f)
	{
		// 脚目标在 Hips 上方（跳跃收腿等），不作为支撑约束，但关节可达约束仍由后续 IK 软处理。
		return;
	}
	float dist = toTarget.magnitude;
	if (dist < 1e-5f)
	{
		return;
	}
	float targetDist = Mathf.Clamp(dist, minReach, maxReach);
	float diff = dist - targetDist;
	if (Mathf.Abs(diff) < 0.0001f)
	{
		return;
	}
	// 要让距离变成 targetDist：Hips 沿 +dir*(dist-targetDist)，脚目标沿 -dir*(dist-targetDist)。
	// 按接地权重分摊：贴地脚主要由 Hips 吸收误差，抬起的脚主要由脚目标自身投影；
	// 即使抬起的脚(weight≈0)也应用关节活动范围约束，避免完全折叠超出膝盖下限。
	Vector3 dir = toTarget / dist;
	float total = diff * Mathf.Lerp(0.5f, 1f, weight) * relaxation;
	float hipShare = weight;
	float footShare = 1f - weight;
	delta += dir * (total * hipShare);
	foot -= dir * (total * footShare);
}
private void OverrideAllMapFootTargets(VmdMotion m, MmdPose pose, ModelMotion st, Dictionary<HumanBodyBones, Vector3> alignedRest, Dictionary<HumanBodyBones, Vector3> targets, Vector3 rootPos, Quaternion rootRot, float legScale)
	{
		if (m == null || st == null || st.MmdBasePos == null || alignedRest == null)
		{
			return;
		}
		OverrideOne(m, pose, st, alignedRest, targets, "左足ＩＫ", "左足首", HumanBodyBones.LeftFoot, MmdSkeleton.GoghRestFootLocalL, rootPos, rootRot, legScale);
		OverrideOne(m, pose, st, alignedRest, targets, "右足ＩＫ", "右足首", HumanBodyBones.RightFoot, MmdSkeleton.GoghRestFootLocalR, rootPos, rootRot, legScale);
	}
private void OverrideOne(VmdMotion m, MmdPose pose, ModelMotion st, Dictionary<HumanBodyBones, Vector3> alignedRest, Dictionary<HumanBodyBones, Vector3> targets, string ikName, string ankleName, HumanBodyBones footBone, Vector3 fallbackRest, Vector3 rootPos, Quaternion rootRot, float legScale)
	{
		if (!m.BoneTracks.ContainsKey(ikName) || !pose.Pos.TryGetValue(ikName, out var ikPos) || !st.MmdBasePos.TryGetValue(ikName, out var ikBase))
		{
			return;
		}
		// 脚目标回到原始 VMD 足ＩＫ目标：当虚拟骨架因自身腿长比例把不可达目标截断到 minReach 球壳时，
		// 截断后的脚踝会离原始目标很远（2560 的“被挤浮空”）。Gogh 应在自己的腿长比例上软求解原始目标，
		// 而不是继承虚拟骨架的硬截断位置；虚拟骨架只提供滚转/膝盖方向参考。
		Vector3 footPos = ikPos;
		Vector3 restLocal = alignedRest.TryGetValue(footBone, out var r) ? r : fallbackRest;
		// 保留第 0 帧脚相对身体中心的水平站位偏移；之前只保留每只脚相对自身第0帧的位移，
		// 会把 VMD 起始帧的前后/左右站位吃掉，导致像ラビットホール这样起始步幅大的动作脚整体偏后。
		Vector3 baseLocal = restLocal;
		if (_mmdRestPose != null
			&& _mmdRestPose.Pos.TryGetValue("センター", out var centerRest)
			&& st.MmdBasePos.TryGetValue("センター", out var center0)
			&& _mmdRestPose.Pos.TryGetValue(ikName, out var ikRest))
		{
			Vector3 baseOffset = (ikBase - ikRest) - (center0 - centerRest);
			baseOffset.y = 0f;
			baseLocal += Vector3.Scale(baseOffset, _rtPositionMapLegScale) * legScale;
		}
		Vector3 delta = Vector3.Scale(footPos - ikBase, _rtPositionMapLegScale) * legScale;
		// 垂直方向按静止骨架 rest 的绝对偏移解释，保留动作起始的下蹲/抬脚高度，避免相对第0帧归零造成腿长失真。
		if (_mmdRestPose != null && _mmdRestPose.Pos.TryGetValue(ikName, out var ikRestPos))
		{
			delta.y = (footPos.y - ikRestPos.y) * _rtPositionMapLegScale.y * legScale;
		}
		targets[footBone] = rootPos + rootRot * (baseLocal + delta);
	}
private static void ResetAllMapLegTemporalState(ModelMotion st)
	{
		if (st == null) return;
		st.HasAllMapLegPoleL = false;
		st.HasAllMapLegPoleR = false;
		st.HasAllMapFootRotL = false;
		st.HasAllMapFootRotR = false;
		st.AllMapFootStableCountL = 0;
		st.AllMapFootStableCountR = 0;
	}
private void StabilizeAllMapFootRotation(Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones footBone, Quaternion rootRot, ModelMotion st, bool isLeft)
	{
		if (st == null || !boneMap.TryGetValue(footBone, out Transform foot) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		Transform footHelper = GetFootHelper(isLeft);
		Quaternion desiredWorld = (footHelper != null) ? footHelper.rotation : foot.rotation;
		Quaternion desiredLocal = Quaternion.Inverse(rootRot) * desiredWorld;
		// 脚朝向不再做逐帧限速/稳定计数：直接采用当前求解结果（虚拟脚/脚趾 IK + 脚踝限制），
		// 避免播放时滞后、暂停后重复同一帧还要几秒慢慢转回来的时间状态。
		if (isLeft)
		{
			st.AllMapFootRotL = desiredLocal;
			st.AllMapFootTargetL = desiredLocal;
			st.AllMapFootLastRawL = desiredLocal;
			st.AllMapFootStableCountL = 0;
			st.HasAllMapFootRotL = true;
		}
		else
		{
			st.AllMapFootRotR = desiredLocal;
			st.AllMapFootTargetR = desiredLocal;
			st.AllMapFootLastRawR = desiredLocal;
			st.AllMapFootStableCountR = 0;
			st.HasAllMapFootRotR = true;
		}
		foot.rotation = rootRot * desiredLocal;
		ApplyAllMapAnkleJointLimit(foot, footBone);
	}
private void ApplyAllMapKneeFloorFix(Dictionary<HumanBodyBones, Transform> boneMap, Dictionary<HumanBodyBones, Vector3> targets, Dictionary<HumanBodyBones, Quaternion> rawLocal, Dictionary<HumanBodyBones, Quaternion> goghWorld, Quaternion rootRot, ModelMotion st, Vector3 leftLegHinge, Vector3 rightLegHinge, MmdPose vpose, float leftVirtualKnee, float rightVirtualKnee)
	{
		if (!_groundPlaneValid || boneMap == null)
		{
			return;
		}
		Transform hips = null;
		boneMap.TryGetValue(HumanBodyBones.Hips, out hips);
		if (AvatarLocator.IsNull(hips))
		{
			return;
		}
		Vector3 normal = _groundPlaneNormal;
		Vector3 planePoint = _groundPlanePoint + normal * _rtFloorOffset;
		float scale = _groundPlaneScale > 0.0001f ? _groundPlaneScale : 1f;
		// 膝盖地板接触：只做很小的余量，避免深蹲/半蹲时把整个模型顶起来
		float kneeRadius = 0.018f * scale;
		for (int iter = 0; iter < 2; iter++)
		{
			float maxPen = 0f;
			CheckKneePenetration(boneMap, HumanBodyBones.LeftLowerLeg, planePoint, normal, kneeRadius, ref maxPen);
			CheckKneePenetration(boneMap, HumanBodyBones.RightLowerLeg, planePoint, normal, kneeRadius, ref maxPen);
			if (maxPen <= 0.0005f)
			{
				break;
			}
			hips.position += normal * maxPen;
			AllMapLegIk(boneMap, targets, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, rawLocal, goghWorld, rootRot, st, true, leftLegHinge, vpose, leftVirtualKnee);
			AllMapLegIk(boneMap, targets, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, rawLocal, goghWorld, rootRot, st, false, rightLegHinge, vpose, rightVirtualKnee);
		}
	}
private static void CheckKneePenetration(Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones kneeBone, Vector3 planePoint, Vector3 normal, float kneeRadius, ref float maxPen)
	{
		if (boneMap.TryGetValue(kneeBone, out Transform knee) && !AvatarLocator.IsNull(knee))
		{
			float h = Vector3.Dot(knee.position - planePoint, normal);
			float need = kneeRadius - h;
			if (need > maxPen)
			{
				maxPen = need;
			}
		}
	}
private static Vector3 SampleVirtualSpine(Dictionary<string, Vector3> pos, string[] names, float[] cum, float u)
	{
		float total = cum[cum.Length - 1];
		if (total < 1e-6f)
		{
			return pos.TryGetValue(names[0], out var first) ? first : Vector3.zero;
		}
		float tLen = Mathf.Clamp01(u) * total;
		for (int i = 0; i < names.Length - 1; i++)
		{
			if (tLen <= cum[i + 1] || i == names.Length - 2)
			{
				float seg = cum[i + 1] - cum[i];
				float t = seg > 1e-6f ? Mathf.Clamp01((tLen - cum[i]) / seg) : 0f;
				pos.TryGetValue(names[i], out var a);
				pos.TryGetValue(names[i + 1], out var b);
				return Vector3.Lerp(a, b, t);
			}
		}
		return pos.TryGetValue(names[names.Length - 1], out var last) ? last : Vector3.zero;
	}
/// <summary>
/// 虚拟脊柱小骨链折叠：把 MMD 的 腰→上半身→上半身2→首→頭 按 Gogh 静止骨链长度比例重采样，
/// 生成 Gogh Spine/Chest/Neck/Head 的复合目标位置，避免逐节小骨 aim 在少骨架上折叠。
/// </summary>
private void ApplyCompositeSpineTargets(MmdPose pose, MmdPose restPose, Dictionary<HumanBodyBones, Vector3> alignedRest, Dictionary<HumanBodyBones, Vector3> targets, Vector3 centerPos, Vector3 centerRest, Vector3 centerMapped, Vector3 rootPos, Quaternion rootRot, float legScale)
	{
		string[] vNames = new string[] { "腰", "上半身", "上半身2", "首", "頭" };
		HumanBodyBones[] gBones = new HumanBodyBones[] { HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Neck, HumanBodyBones.Head };
		float[] vCum = new float[vNames.Length];
		for (int i = 1; i < vNames.Length; i++)
		{
			if (!restPose.Pos.TryGetValue(vNames[i], out var r1) || !restPose.Pos.TryGetValue(vNames[i - 1], out var r0))
			{
				return;
			}
			vCum[i] = vCum[i - 1] + Vector3.Distance(r1, r0);
		}
		float[] gCum = new float[gBones.Length];
		for (int i = 1; i < gBones.Length; i++)
		{
			if (!alignedRest.TryGetValue(gBones[i], out var a1) || !alignedRest.TryGetValue(gBones[i - 1], out var a0))
			{
				return;
			}
			gCum[i] = gCum[i - 1] + Vector3.Distance(a1, a0);
		}
		float gTotal = gCum[gBones.Length - 1];
		if (vCum[vNames.Length - 1] < 1e-4f || gTotal < 1e-4f)
		{
			return;
		}
		for (int i = 1; i < gBones.Length; i++)
		{
			float u = gCum[i] / gTotal;
			Vector3 qPose = SampleVirtualSpine(pose.Pos, vNames, vCum, u);
			Vector3 qRest = SampleVirtualSpine(restPose.Pos, vNames, vCum, u);
			Vector3 localDelta = (qPose - centerPos) - (qRest - centerRest);
			Vector3 mapped = Vector3.Scale(localDelta, _rtPositionMapLegScale) * legScale;
			Vector3 targetLocal = alignedRest[gBones[i]] + centerMapped + mapped;
			targets[gBones[i]] = rootPos + rootRot * targetLocal;
		}
	}
/// <summary>
/// 实验分支：全骨骼纯位置映射。所有可映射关节位置来自虚拟 MMD 骨架位置（按区域比例映射到 Gogh 静止骨架），
/// 躯干/指节用朝向目标子关节的 aim，四肢用两骨 IK 够到映射后的手/脚位置；
/// 不执行任何后处理（无限幅/软压缩/地板/惯性/全身避让/脚部锁定）。
/// </summary>
private void ApplyAllBonePositionMap(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame)
	{
		EnsureRetargetLoaded();
		if (m == null || boneMap == null || boneMap.Count == 0)
		{
			return;
		}
		if (st == null || AvatarLocator.IsNull(st.Root))
		{
			st = CurrentMotion();
		}
		if (st == null)
		{
			return;
		}
		Transform root = !AvatarLocator.IsNull(st.Root) ? st.Root : AvatarRoot;
		if (AvatarLocator.IsNull(root))
		{
			return;
		}
		MmdPose pose = MmdSkeleton.EvaluateWithLegIk(m, frame);
		if (st.MmdBasePos == null)
		{
			MmdPose pose0 = MmdSkeleton.Evaluate(m, 0f);
			st.MmdBasePos = new Dictionary<string, Vector3>(StringComparer.Ordinal);
			foreach (KeyValuePair<string, Vector3> item in pose0.Pos)
			{
				st.MmdBasePos[item.Key] = item.Value;
			}
		}
		if (_mmdRestPose == null)
		{
			_mmdRestPose = MmdSkeleton.Evaluate(null, 0f);
		}
		Dictionary<HumanBodyBones, Vector3> alignedRest = BuildAlignedRestPositions();
		if (alignedRest.Count == 0)
		{
			return;
		}
		string centerName = "センター";
		if (!pose.Pos.TryGetValue(centerName, out var centerPos)
			|| !st.MmdBasePos.TryGetValue(centerName, out var centerBase)
			|| !_mmdRestPose.Pos.TryGetValue(centerName, out var centerRest))
		{
			return;
		}
		// 使用完整虚拟求解结果（含 PMX 付与旋转、腿部 IK、脚趾 IK）生成 Gogh 世界/局部旋转
		Dictionary<HumanBodyBones, Quaternion> goghWorld = BoneMapper.ComputeGoghWorldFromMmdWorld(pose.Rot);
		Dictionary<HumanBodyBones, Quaternion> rawLocal = BoneMapper.ComputeGoghLocalFromWorld(goghWorld);
		foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in rawLocal)
		{
			if (boneMap.TryGetValue(kv.Key, out Transform t) && !AvatarLocator.IsNull(t))
			{
				t.localRotation = kv.Value;
			}
		}
		float legScale = EffectiveRetargetScale();
		float armScale = EffectiveArmScale();
		// 垂直方向必须相对静止骨架 rest 解释 VMD 位置偏移，不能按第0帧基准相减：
		// 第0帧可能本身是下蹲/抬脚姿势，按第0帧归零会把之后动作整体垫高并让腿长需求超过模型腿长，
		// 触发 Hips 软求解非线性回拉与“平地抬升”。水平仍用第0帧基准保持角色留在原地附近。
		Vector3 centerDelta = centerPos - centerBase;
		centerDelta.y = centerPos.y - centerRest.y;
		Vector3 centerMapped = Vector3.Scale(centerDelta, _rtPositionMapLegScale) * legScale;
		centerMapped.y *= 1f - Mathf.Clamp01(_rtCenterYDamping);
		Vector3 rootPos = root.position;
		Quaternion rootRot = root.rotation;
		Dictionary<HumanBodyBones, Vector3> targets = new Dictionary<HumanBodyBones, Vector3>();
		foreach (KeyValuePair<HumanBodyBones, Vector3> kv in BoneMapper.GoghRestPos)
		{
			HumanBodyBones hb = kv.Key;
			if (!alignedRest.TryGetValue(hb, out var alignedPos))
			{
				continue;
			}
			if (!BoneMapper.TryGetMmdName(hb, out string mmdName))
			{
				continue;
			}
			if (!pose.Pos.TryGetValue(mmdName, out var mmdPos) || !_mmdRestPose.Pos.TryGetValue(mmdName, out var mmdRest))
			{
				continue;
			}
			Vector3 localDelta = (mmdPos - centerPos) - (mmdRest - centerRest);
			Vector3 mapped;
			if (IsAllMapArmRegion(hb))
			{
				mapped = Vector3.Scale(localDelta, _rtPositionMapArmScale) * armScale;
			}
			else
			{
				mapped = Vector3.Scale(localDelta, _rtPositionMapLegScale) * legScale;
			}
			Vector3 targetLocal = alignedPos + centerMapped + mapped;
			targets[hb] = rootPos + rootRot * targetLocal;
		}
		// 躯干复合骨：把虚拟脊柱小骨链按弧长折叠到 Gogh 的脊柱骨数量
		ApplyCompositeSpineTargets(pose, _mmdRestPose, alignedRest, targets, centerPos, centerRest, centerMapped, rootPos, rootRot, legScale);
		// 腿部位置目标改为虚拟足ＩＫ目标（相对第0帧），而不是全骨骼绝对映射
		OverrideAllMapFootTargets(m, pose, st, alignedRest, targets, rootPos, rootRot, legScale);
		ClampAllMapFootTargetsToFloor(targets);
		// 1) 骨盆位置用全骨骼映射，朝向用虚拟下半身旋转
		if (boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hips) && !AvatarLocator.IsNull(hips))
		{
			if (targets.TryGetValue(HumanBodyBones.Hips, out var hipsTarget))
			{
				hips.position = hipsTarget;
			}
			AllMapSetBase(boneMap, HumanBodyBones.Hips, goghWorld, rootRot);
		}
		// 1.5) 统一约束求解：Hips 平移 + 双脚目标在腿长/膝盖角度下限/脚底地板/膝盖地板约束之间迭代分摊
		SolveAllMapHipsSoft(boneMap, targets, pose, rootRot);
		// 2) 躯干：使用完整虚拟上半身辅助链（上半身/上半身2/首/頭）的直接旋转映射，避免位置 aim 折腰
		Transform hipsAnchorT = null;
		boneMap.TryGetValue(HumanBodyBones.Hips, out hipsAnchorT);
		Vector3 hipsAnchor = !AvatarLocator.IsNull(hipsAnchorT) ? hipsAnchorT.position : rootPos;
		AllMapSetBase(boneMap, HumanBodyBones.Spine, goghWorld, rootRot);
		AllMapSetBase(boneMap, HumanBodyBones.Chest, goghWorld, rootRot);
		AllMapSetBase(boneMap, HumanBodyBones.Neck, goghWorld, rootRot);
		AllMapSetBase(boneMap, HumanBodyBones.Head, goghWorld, rootRot);
		// 3) 腿：实验腿部 IK
		if (!_groundPlaneValid)
		{
			SampleGroundPlane();
		}
		EnsureLegHelperBones();
		Vector3 leftLegHinge = rootRot * ((pose.Rot.TryGetValue("左足", out var leftThighRot) ? leftThighRot : Quaternion.identity) * Vector3.right);
		Vector3 rightLegHinge = rootRot * ((pose.Rot.TryGetValue("右足", out var rightThighRot) ? rightThighRot : Quaternion.identity) * Vector3.right);
		SetKneeHingeHelper(true, leftLegHinge);
		SetKneeHingeHelper(false, rightLegHinge);
		float leftVirtualKnee = ComputeVirtualKneeInteriorDeg(pose, "左足", "左ひざ", "左足首");
		float rightVirtualKnee = ComputeVirtualKneeInteriorDeg(pose, "右足", "右ひざ", "右足首");
		AllMapLegIk(boneMap, targets, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, rawLocal, goghWorld, rootRot, st, true, leftLegHinge, pose, leftVirtualKnee);
		AllMapLegIk(boneMap, targets, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes, rawLocal, goghWorld, rootRot, st, false, rightLegHinge, pose, rightVirtualKnee);
		StabilizeAllMapFootRotation(boneMap, HumanBodyBones.LeftFoot, rootRot, st, true);
		StabilizeAllMapFootRotation(boneMap, HumanBodyBones.RightFoot, rootRot, st, false);
		// 4) 肩使用虚拟肩部辅助链的直接旋转，手臂 IK 后用 腕捩/手捩 对齐前臂 roll
		AllMapSetBase(boneMap, HumanBodyBones.LeftShoulder, goghWorld, rootRot);
		AllMapSetBase(boneMap, HumanBodyBones.RightShoulder, goghWorld, rootRot);
		AllMapArmIk(boneMap, targets, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, rawLocal, pose, goghWorld, rootRot);
		AllMapArmIk(boneMap, targets, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, rawLocal, pose, goghWorld, rootRot);
		// 5) 手指直接使用虚拟求解后的局部旋转重定向（不再用位置 aim 对齐，否则目标缩放会让手指扭成一团）
		ApplyAllMapJointLimits(boneMap);
		try
		{
			UpdateUpperHipHelpers(pose, hipsAnchor, rootRot, legScale);
		}
		catch (Exception ex)
		{
			Log.Warning("[AvatarPoseEditor] 更新上半身辅助骨失败: " + ex.Message);
		}
	}
private void ApplyPositionMapLeg(Dictionary<HumanBodyBones, Transform> boneMap, MmdPose pose, string ikName, string hipName, string kneeName, string footName, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, Vector3 goghRestLocal, Vector3 rootPos, Quaternion rootRot, float baseScale, Vector3 axisScale, float weight, ModelMotion st, Dictionary<HumanBodyBones, Quaternion> goghWorld)
	{
		if (!boneMap.TryGetValue(upperBone, out var upper) || !boneMap.TryGetValue(lowerBone, out var lower) || !boneMap.TryGetValue(footBone, out var foot) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		// VMD 的足ＩＫ位置通道是 MMD 世界坐标（不是相对静止的偏移），必须用第 0 帧作基准相减；
		// 用标准静止骨架基准会把 rest 位置重复叠加导致脚目标跑到身后。
		if (!pose.Pos.TryGetValue(ikName, out var ikPos) || st == null || st.MmdBasePos == null || !st.MmdBasePos.TryGetValue(ikName, out var ikBasePos))
		{
			return;
		}
		Vector3 delta = ikPos - ikBasePos;
		Vector3 mapped = Vector3.Scale(delta, axisScale) * baseScale;
		Vector3 target = rootPos + rootRot * (goghRestLocal + mapped);
		target = ClampFootTargetToFloor(target, st, boneMap, goghWorld, footBone);
		if (weight < 0.999f)
		{
			target = Vector3.Lerp(foot.position, target, weight);
		}
		Vector3 pole = rootRot * Vector3.forward;
		if (pose.Pos.TryGetValue(kneeName, out var kneePos) && pose.Pos.TryGetValue(hipName, out var hipPos))
		{
			Vector3 vector2 = kneePos - hipPos;
			if (vector2.sqrMagnitude > 1e-6f)
			{
				pole = rootRot * vector2.normalized;
			}
		}
		Quaternion localRotation = upper.localRotation;
		Quaternion localRotation2 = lower.localRotation;
		SolveTwoBoneIK(upper, lower, foot, target, pole);
		if (weight < 0.999f)
		{
			upper.localRotation = Quaternion.Slerp(localRotation, upper.localRotation, weight);
			lower.localRotation = Quaternion.Slerp(localRotation2, lower.localRotation, weight);
		}
		if (pose.Rot.TryGetValue(footName, out var footRot) && BoneMapper.GoghWorld.TryGetValue(footBone, out var footWorld))
		{
			Quaternion desired = rootRot * footRot * footWorld;
			if (weight >= 0.999f)
			{
				foot.rotation = desired;
			}
			else
			{
				foot.rotation = Quaternion.Slerp(foot.rotation, desired, weight);
			}
		}
	}
private void ApplyLegIkTarget(Dictionary<HumanBodyBones, Transform> boneMap, MmdPose pose, ModelMotion st, string ikName, string hipName, string kneeName, string footName, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, Vector3 goghFootRestLocal, Vector3 rootPos, Quaternion rootRot, float scale, float weight, Dictionary<HumanBodyBones, Quaternion> goghWorld)
	{
		if (!boneMap.TryGetValue(upperBone, out var upper) || !boneMap.TryGetValue(lowerBone, out var lower) || !boneMap.TryGetValue(footBone, out var foot) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
		{
			return;
		}
		if (!pose.Pos.TryGetValue(ikName, out var value) || st.MmdBasePos == null || !st.MmdBasePos.TryGetValue(ikName, out var value2))
		{
			return;
		}
		Vector3 vector = value - value2;
		Vector3 target = rootPos + rootRot * (goghFootRestLocal + vector * scale);
		target = ClampFootTargetToFloor(target, st, boneMap, goghWorld, footBone);
		Vector3 pole = rootRot * Vector3.forward;
		if (pose.Pos.TryGetValue(kneeName, out var value3) && pose.Pos.TryGetValue(hipName, out var value4))
		{
			Vector3 vector2 = value3 - value4;
			if (vector2.sqrMagnitude > 1E-06f)
			{
				pole = rootRot * vector2.normalized;
			}
		}
		Quaternion localRotation = upper.localRotation;
		Quaternion localRotation2 = lower.localRotation;
		SolveTwoBoneIK(upper, lower, foot, target, pole);
		if (weight < 0.999f)
		{
			upper.localRotation = Quaternion.Slerp(localRotation, upper.localRotation, weight);
			lower.localRotation = Quaternion.Slerp(localRotation2, lower.localRotation, weight);
		}
		if (pose.Rot.TryGetValue(footName, out var value5) && BoneMapper.GoghWorld.TryGetValue(footBone, out var value6))
		{
			Quaternion quaternion = value5 * value6;
			if (weight >= 0.999f)
			{
				foot.rotation = quaternion;
			}
			else
			{
				foot.rotation = Quaternion.Slerp(foot.rotation, quaternion, weight);
			}
		}
	}
private void ApplyArmIkTarget(Dictionary<HumanBodyBones, Transform> boneMap, MmdPose pose, string upperName, string elbowName, string handName, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, Quaternion rootRot, float scale, float weight)
	{
		if (!boneMap.TryGetValue(upperBone, out var upper) || !boneMap.TryGetValue(lowerBone, out var lower) || !boneMap.TryGetValue(handBone, out var hand) || AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(hand))
		{
			return;
		}
		if (!pose.Pos.TryGetValue(handName, out var value) || !pose.Pos.TryGetValue(upperName, out var value2))
		{
			return;
		}
		Vector3 vector = (value - value2) * scale;
		Vector3 target = upper.position + rootRot * vector;
		Vector3 pole = rootRot * Vector3.forward;
		if (pose.Pos.TryGetValue(elbowName, out var value3) && pose.Pos.TryGetValue(upperName, out var value4))
		{
			Vector3 vector2 = value3 - value4;
			if (vector2.sqrMagnitude > 1E-06f)
			{
				pole = rootRot * vector2.normalized;
			}
		}
		Quaternion localRotation = upper.localRotation;
		Quaternion localRotation2 = lower.localRotation;
		SolveTwoBoneIK(upper, lower, hand, target, pole);
		if (weight < 0.999f)
		{
			upper.localRotation = Quaternion.Slerp(localRotation, upper.localRotation, weight);
			lower.localRotation = Quaternion.Slerp(localRotation2, lower.localRotation, weight);
		}
		if (pose.Rot.TryGetValue(handName, out var value5) && BoneMapper.GoghWorld.TryGetValue(handBone, out var value6))
		{
			Quaternion quaternion = value5 * value6;
			if (weight >= 0.999f)
			{
				hand.rotation = quaternion;
			}
			else
			{
				hand.rotation = Quaternion.Slerp(hand.rotation, quaternion, weight);
			}
		}
	}
private void ReapplyRetargetPose()
	{
		foreach (KeyValuePair<Transform, ModelMotion> modelMotion in _modelMotions)
		{
			ModelMotion value = modelMotion.Value;
			if (value != null && value.Motion != null && value.BoneMap != null && value.BoneMap.Count > 0)
			{
				if (!value.BaselineReady)
				{
					EnsureVmdBaseline(value);
				}
				ApplyVmdFrame(value.Motion, value.BoneMap, value, value.Time * 30f);
			}
		}
	}
private void BuildRetargetPanel()
	{
		if ((Object)(object)_rtPanel != (Object)null)
		{
			return;
		}
		EnsureRetargetLoaded();
		_rtPanel = Ui.CreateUIObject("RetargetPanel", _uiRoot.transform);
		RectTransform component = _rtPanel.GetComponent<RectTransform>();
		component.anchorMin = new Vector2(0f, 1f);
		component.anchorMax = new Vector2(0f, 1f);
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(1320f, -20f);
				component.sizeDelta = new Vector2(420f, 310f);
		((Transform)component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _rtPanel.AddComponent<Image>();
		Sprite val2 = NativeUi.BgSprite();
		if ((Object)(object)val2 != (Object)null)
		{
			val.sprite = val2;
			val.type = Image.Type.Sliced;
			val.pixelsPerUnitMultiplier = 2f;
			((Graphic)val).color = Color.white;
		}
		else
		{
			val.sprite = Ui.White();
			((Graphic)val).color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color color = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "BtnRtClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if ((Object)(object)_rtPanel != (Object)null)
			{
				_rtPanel.SetActive(false);
			}
		}, out var labelTmp);
		NativeUi.CreateLabel(_rtPanel.transform, "RtTitle", "重定向 (实验线)", 14f, new Vector2(44f, -10f), new Vector2(210f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "BtnRtReset", "重置", 12f, new Vector2(312f, -8f), new Vector2(86f, 24f), () =>
		{
			ResetRetargetSettings();
		}, out labelTmp);
		NativeUi.CreateLabel(_rtPanel.transform, "RtL0", "比例 Scale", 12f, new Vector2(14f, -48f), new Vector2(130f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "RtMinus0", "-", 13f, new Vector2(148f, -48f), new Vector2(22f, 24f), () =>
		{
			StepRetargetRow(0, -1f);
		}, out labelTmp);
		_rtScaleInput = Ui.CreateInputField("RtInput0", _rtPanel.transform, "0", 12, new Vector2(174f, -48f), new Vector2(56f, 24f), (string text) =>
		{
			OnRetargetInputEnd(0, text);
		});
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "RtPlus0", "+", 13f, new Vector2(236f, -48f), new Vector2(26f, 24f), () =>
		{
			StepRetargetRow(0, 1f);
		}, out labelTmp);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "BtnRtAuto", "自动比例: 开", 12f, new Vector2(14f, -84f), new Vector2(190f, 26f), () =>
		{
			ToggleRetargetAuto();
		}, out _rtAutoLabel);
		NativeUi.CreateLabel(_rtPanel.transform, "RtFloorL", "地面偏移", 12f, new Vector2(14f, -120f), new Vector2(84f, 26f), color, (TextAlignmentOptions)513);
		_rtFloorInput = Ui.CreateInputField("RtFloorInput", _rtPanel.transform, "0.000", 12, new Vector2(100f, -120f), new Vector2(64f, 24f), (string text) =>
		{
			OnFloorOffsetInputEnd(text);
		});
		NativeUi.CreateLabel(_rtPanel.transform, "RtCenterDampL", "重心Y衰减", 12f, new Vector2(180f, -120f), new Vector2(84f, 26f), color, (TextAlignmentOptions)513);
		_rtCenterDampInput = Ui.CreateInputField("RtCenterDampInput", _rtPanel.transform, "0.00", 12, new Vector2(268f, -120f), new Vector2(64f, 24f), (string text) =>
		{
			OnCenterYDampingInputEnd(text);
		});
		NativeUi.CreateLabel(_rtPanel.transform, "RtHeelL", "鞋跟m", 12f, new Vector2(208f, -84f), new Vector2(52f, 26f), color, (TextAlignmentOptions)513);
		_rtHeelInput = Ui.CreateInputField("RtHeelInput", _rtPanel.transform, "0.00", 12, new Vector2(262f, -84f), new Vector2(64f, 24f), (string text) =>
		{
			OnHeelHeightInputEnd(text);
		});
		_rtInfoLabel = NativeUi.CreateLabel(_rtPanel.transform, "RtInfo", "", 11f, new Vector2(14f, -158f), new Vector2(392f, 86f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "BtnVirtualSkel", "虚拟骨架: 关 (F8)", 12f, new Vector2(14f, -252f), new Vector2(190f, 26f), () => ToggleVirtualSkeleton(), out _btnVirtualSkelLabel);
		NativeUi.CreateButton(_rtPanel.transform, primary: false, "BtnJointLimits", "关节限幅", 12f, new Vector2(212f, -252f), new Vector2(190f, 26f), () => ToggleJointPanel(), out _);
		SyncRetargetUI();
		_rtPanel.SetActive(false);
	}
private void ToggleRetargetPanel()
	{
		if ((Object)(object)_rtPanel == (Object)null)
		{
			BuildRetargetPanel();
		}
		if ((Object)(object)_rtPanel == (Object)null)
		{
			return;
		}
		bool flag = !_rtPanel.activeSelf;
		if (flag && _jointPanel != null)
		{
			_jointPanel.SetActive(false);
		}
		_rtPanel.SetActive(flag);
		if (flag)
		{
			UpdateAutoRetargetScale();
			SyncRetargetUI();
		}
	}
private float GetRetargetRowValue(int row)
	{
		return row switch
		{
			0 => _rtUseAutoScale ? _rtAutoScale : _rtScale, 
			1 => _rtArmIkWeight, 
			_ => _rtLegIkWeight, 
		};
	}
private void SetRetargetRowValue(int row, float value)
	{
		switch (row)
		{
		case 0:
			_rtUseAutoScale = false;
			_rtScale = Mathf.Clamp(value, 0.01f, 0.3f);
			break;
		case 1:
			_rtArmIkWeight = Mathf.Clamp01(value);
			break;
		default:
			_rtLegIkWeight = Mathf.Clamp01(value);
			break;
		}
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
	}
private void OnRetargetInputEnd(int row, string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			SetRetargetRowValue(row, scale);
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void StepRetargetRow(int row, float direction)
	{
		float step = (row == 0) ? 0.002f : 0.1f;
		SetRetargetRowValue(row, GetRetargetRowValue(row) + direction * step);
	}
private void ToggleRetargetAuto()
	{
		_rtUseAutoScale = !_rtUseAutoScale;
		UpdateAutoRetargetScale();
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
	}
private void ToggleRetargetLimbLimit()
	{
		_rtLimbLimitEnabled = !_rtLimbLimitEnabled;
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus(_rtLimbLimitEnabled ? "上肢限幅: 开" : "上肢限幅: 关");
	}
private float GetLimbValue(int index)
	{
		return index switch
		{
			0 => _rtArmRatio, 
			1 => _rtArmMaxAngleDeg, 
			2 => _rtForearmRatio, 
			3 => _rtForearmMaxAngleDeg, 
			4 => _rtHandRatio, 
			5 => _rtHandMaxAngleDeg, 
			6 => _rtFingerRatio, 
			_ => _rtFingerMaxAngleDeg, 
		};
	}
private void SetLimbValue(int index, float value)
	{
		bool flag = index % 2 == 1;
		float num = flag ? Mathf.Clamp(value, 0f, 180f) : Mathf.Clamp(value, 0f, 3f);
		switch (index)
		{
		case 0: _rtArmRatio = num; break;
		case 1: _rtArmMaxAngleDeg = num; break;
		case 2: _rtForearmRatio = num; break;
		case 3: _rtForearmMaxAngleDeg = num; break;
		case 4: _rtHandRatio = num; break;
		case 5: _rtHandMaxAngleDeg = num; break;
		case 6: _rtFingerRatio = num; break;
		default: _rtFingerMaxAngleDeg = num; break;
		}
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
	}
private void OnLimbInputEnd(int index, string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			SetLimbValue(index, scale);
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void ToggleRetargetArmAvoid()
	{
		_rtArmAvoidEnabled = !_rtArmAvoidEnabled;
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus(_rtArmAvoidEnabled ? "全身避让: 开" : "全身避让: 关");
	}
private float GetArmAvoidValue(int index)
	{
		return index switch
		{
			0 => _rtArmAvoidSoftAngleDeg, 
			1 => _rtArmAvoidMinAngleDeg, 
			_ => _rtArmAvoidHeadRadius, 
		};
	}
private void OnArmAvoidInputEnd(int index, string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			switch (index)
			{
			case 0:
				_rtArmAvoidSoftAngleDeg = Mathf.Clamp(scale, 5f, 150f);
				if (_rtArmAvoidMinAngleDeg > _rtArmAvoidSoftAngleDeg - 0.5f)
				{
					_rtArmAvoidMinAngleDeg = Mathf.Max(0f, _rtArmAvoidSoftAngleDeg - 0.5f);
				}
				break;
			case 1:
				_rtArmAvoidMinAngleDeg = Mathf.Clamp(scale, 0f, Mathf.Max(0f, _rtArmAvoidSoftAngleDeg - 0.5f));
				break;
			default:
				_rtArmAvoidHeadRadius = Mathf.Clamp(scale, 0.02f, 0.5f);
				break;
			}
			SaveRetargetConfig();
			ReapplyRetargetPose();
			SyncRetargetUI();
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void ToggleRetargetInertia()
	{
		_rtInertiaEnabled = !_rtInertiaEnabled;
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus(_rtInertiaEnabled ? "惯性: 开" : "惯性: 关");
	}
private float GetInertiaValue(int index)
	{
		return index switch
		{
			0 => _rtInertiaStiffness, 
			1 => _rtInertiaDamping, 
			_ => _rtInertiaAmount, 
		};
	}
private void OnInertiaInputEnd(int index, string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			switch (index)
			{
			case 0:
				_rtInertiaStiffness = Mathf.Clamp(scale, 5f, 500f);
				break;
			case 1:
				_rtInertiaDamping = Mathf.Clamp(scale, 0f, 100f);
				break;
			default:
				_rtInertiaAmount = Mathf.Clamp(scale, 0f, 1.5f);
				break;
			}
			SaveRetargetConfig();
			ReapplyRetargetPose();
			SyncRetargetUI();
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void ToggleRetargetFingerLimit()
	{
		_rtFingerJointLimitEnabled = !_rtFingerJointLimitEnabled;
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus(_rtFingerJointLimitEnabled ? "手指弯曲限制: 开" : "手指弯曲限制: 关");
	}
private void ToggleRetargetFloor()
	{
		_rtFloorCollisionEnabled = !_rtFloorCollisionEnabled;
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus(_rtFloorCollisionEnabled ? "地板约束: 开" : "地板约束: 关");
	}
private void OnFloorOffsetInputEnd(string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			_rtFloorOffset = Mathf.Clamp(scale, -1f, 1f);
			SaveRetargetConfig();
			ReapplyRetargetPose();
			SyncRetargetUI();
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void OnCenterYDampingInputEnd(string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			_rtCenterYDamping = Mathf.Clamp01(scale);
			SaveRetargetConfig();
			ReapplyRetargetPose();
			SyncRetargetUI();
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void OnHeelHeightInputEnd(string text)
	{
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			_rtHeelHeight = Mathf.Clamp(scale, 0f, 0.5f);
			SaveRetargetConfig();
			ReapplyRetargetPose();
			SyncRetargetUI();
		}
		else
		{
			SyncRetargetUI();
		}
	}
private void ResetRetargetSettings()
	{
		_rtUseAutoScale = true;
		_rtScale = 0.0725f;
		_rtArmIkWeight = 0f;
		_rtLegIkWeight = 0f;
		_rtAllBonePositionMapEnabled = true;
		_rtPositionMapEnabled = true;
		_rtPositionMapArmWeight = 1f;
		_rtPositionMapLegWeight = 1f;
		_rtPositionMapArmScale = Vector3.one;
		_rtPositionMapLegScale = Vector3.one;
		_rtLimbLimitEnabled = true;
		_rtArmRatio = 0.75f;
		_rtArmMaxAngleDeg = 90f;
		_rtForearmRatio = 0.85f;
		_rtForearmMaxAngleDeg = 110f;
		_rtHandRatio = 0.85f;
		_rtHandMaxAngleDeg = 70f;
		_rtFingerRatio = 1f;
		_rtFingerMaxAngleDeg = 90f;
		_rtFloorCollisionEnabled = true;
		_rtFloorOffset = 0f;
		_rtCenterYDamping = 0f;
		_rtHeelHeight = 0f;
		_jointAxisLimits = new Dictionary<string, JointAxisLimitConfig>(StringComparer.Ordinal);
		RestoreJointPreviewBone();
		_jointPreview = false;
		ApplyJointLimitSettingsToSolver();
#if APE_NO_INERTIA
		_rtInertiaEnabled = false;
#else
		_rtInertiaEnabled = true;
#endif
		_rtInertiaStiffness = 110f;
		_rtInertiaDamping = 16f;
		_rtInertiaAmount = 0.6f;
		_rtFingerJointLimitEnabled = true;
		_rtFingerMinDeg = -5f;
		_rtFingerProximalMaxDeg = 90f;
		_rtFingerIntermediateMaxDeg = 105f;
		_rtFingerDistalMaxDeg = 80f;
		_rtThumbProximalMaxDeg = 60f;
		_rtThumbIntermediateMaxDeg = 70f;
		_rtThumbDistalMaxDeg = 80f;
		_musicOffset = 0f;
		_rtArmAvoidEnabled = true;
		_rtArmAvoidSoftAngleDeg = 60f;
		_rtArmAvoidMinAngleDeg = 25f;
		_rtArmAvoidHeadOffset = 0.09f;
		_rtArmAvoidHeadRadius = 0.11f;
		_rtArmAvoidTorsoRadius = 0.07f;
		_rtArmAvoidArmRadius = 0.02f;
		_rtArmAvoidDepthScale = 0.03f;
		_rtArmAvoidLegRadius = 0.04f;
		SyncMusicOffsetUI();
		UpdateAutoRetargetScale();
		SaveRetargetConfig();
		ReapplyRetargetPose();
		SyncRetargetUI();
		SetStatus("重定向设置已重置");
	}
private JointAxisLimitConfig DefaultJointAxisLimits(HumanBodyBones bone)
	{
		if (bone == HumanBodyBones.LeftLowerLeg || bone == HumanBodyBones.RightLowerLeg)
		{
			return new JointAxisLimitConfig { X = 165f, Y = 165f, Z = 165f };
		}
		if (bone == HumanBodyBones.LeftFoot || bone == HumanBodyBones.RightFoot)
		{
			return new JointAxisLimitConfig { X = 50f, Y = 50f, Z = 50f };
		}
		return new JointAxisLimitConfig { X = 180f, Y = 180f, Z = 180f };
	}
private JointAxisLimitConfig GetJointAxisLimits(HumanBodyBones bone)
	{
		if (_jointAxisLimits != null && _jointAxisLimits.TryGetValue(bone.ToString(), out var cfg) && cfg != null)
		{
			return new JointAxisLimitConfig
			{
				X = Mathf.Clamp(cfg.X, 0f, 180f),
				Y = Mathf.Clamp(cfg.Y, 0f, 180f),
				Z = Mathf.Clamp(cfg.Z, 0f, 180f)
			};
		}
		return DefaultJointAxisLimits(bone);
	}
private float GetJointMaxAngle(HumanBodyBones bone)
	{
		JointAxisLimitConfig l = GetJointAxisLimits(bone);
		return Mathf.Min(l.X, Mathf.Min(l.Y, l.Z));
	}
private void ApplyJointLimitSettingsToSolver()
	{
		float kneeL = Mathf.Clamp(180f - GetJointAxisLimits(HumanBodyBones.LeftLowerLeg).X, 1f, 175f);
		float kneeR = Mathf.Clamp(180f - GetJointAxisLimits(HumanBodyBones.RightLowerLeg).X, 1f, 175f);
		// 虚拟骨架与 Gogh 求解共用同一个膝盖最小内角下限：避免虚拟骨架在深度折叠奇异区
		// (minReach ≈ |l1-l2|，膝盖高度对距离平方根敏感) 抽动；HipsLegMinKneeDeg 为全局下限。
		float globalMinKnee = Mathf.Clamp(_rtHipsLegMinKneeDeg, 1f, 175f);
		kneeL = Mathf.Max(kneeL, globalMinKnee);
		kneeR = Mathf.Max(kneeR, globalMinKnee);
		MmdSkeleton.KneeMinInteriorDegL = kneeL;
		MmdSkeleton.KneeMinInteriorDegR = kneeR;
		MmdSkeleton.AnkleMaxAngleDegL = Mathf.Clamp(GetJointAxisLimits(HumanBodyBones.LeftFoot).X, 0f, 180f);
		MmdSkeleton.AnkleMaxAngleDegR = Mathf.Clamp(GetJointAxisLimits(HumanBodyBones.RightFoot).X, 0f, 180f);
	}
private void SetJointAxisMax(HumanBodyBones bone, int axis, float value)
	{
		JointAxisLimitConfig cfg = GetJointAxisLimits(bone);
		value = Mathf.Clamp(value, 0f, 180f);
		if (axis == 0) cfg.X = value;
		else if (axis == 1) cfg.Y = value;
		else cfg.Z = value;
		if (_jointAxisLimits == null) _jointAxisLimits = new Dictionary<string, JointAxisLimitConfig>(StringComparer.Ordinal);
		_jointAxisLimits[bone.ToString()] = cfg;
		SaveRetargetConfig();
		ApplyJointLimitSettingsToSolver();
		ReapplyRetargetPose();
		SyncJointUI();
	}
private bool GetJointCanonicalFrames(HumanBodyBones bone, out Quaternion restAlignedLocal, out Quaternion alignedWorld)
	{
		restAlignedLocal = Quaternion.identity;
		alignedWorld = Quaternion.identity;
		bool hasLocal = BoneMapper.RestAlignedLocal.TryGetValue(bone, out restAlignedLocal);
		bool hasWorld = BoneMapper.RestAlignedWorld.TryGetValue(bone, out alignedWorld);
		if (!hasLocal && BoneMapper.RestLocal.TryGetValue(bone, out var fallback))
		{
			restAlignedLocal = fallback;
			hasLocal = true;
		}
		if (!hasWorld && BoneMapper.GoghWorld.TryGetValue(bone, out var wb))
		{
			alignedWorld = wb;
			hasWorld = true;
		}
		return hasLocal && hasWorld;
	}
private Quaternion JointLocalToCanonical(HumanBodyBones bone, Quaternion localRotation)
	{
		if (!GetJointCanonicalFrames(bone, out var restAlignedLocal, out var alignedWorld)) return localRotation;
		Quaternion delta = Quaternion.Inverse(restAlignedLocal) * localRotation;
		return alignedWorld * delta * Quaternion.Inverse(alignedWorld);
	}
private Quaternion JointCanonicalToLocal(HumanBodyBones bone, Quaternion canonicalRotation)
	{
		if (!GetJointCanonicalFrames(bone, out var restAlignedLocal, out var alignedWorld)) return canonicalRotation;
		Quaternion delta = Quaternion.Inverse(alignedWorld) * canonicalRotation * alignedWorld;
		return restAlignedLocal * delta;
	}
private Vector3 ComputeJointLocalEuler(HumanBodyBones bone)
	{
		if (_boneMap == null || !_boneMap.TryGetValue(bone, out Transform t) || AvatarLocator.IsNull(t)) return Vector3.zero;
		Quaternion q = JointLocalToCanonical(bone, t.localRotation);
		Vector3 e = q.eulerAngles;
		return new Vector3(Mathf.DeltaAngle(0f, e.x), Mathf.DeltaAngle(0f, e.y), Mathf.DeltaAngle(0f, e.z));
	}
private void ApplyAllMapJointLimits(Dictionary<HumanBodyBones, Transform> boneMap)
	{
		if (boneMap == null) return;
		foreach (KeyValuePair<HumanBodyBones, Transform> kv in boneMap)
		{
			HumanBodyBones bone = kv.Key;
			Transform t = kv.Value;
			if (AvatarLocator.IsNull(t)) continue;
			if (_jointPreview && bone == _jointSelected)
			{
				ApplyJointPreviewToBone(bone, t, Quaternion.identity, true);
				continue;
			}
			JointAxisLimitConfig lim = GetJointAxisLimits(bone);
			if (lim.X >= 179.5f && lim.Y >= 179.5f && lim.Z >= 179.5f) continue;
			Vector3 e = ComputeJointLocalEuler(bone);
			float cx = Mathf.Clamp(e.x, -lim.X, lim.X);
			float cy = Mathf.Clamp(e.y, -lim.Y, lim.Y);
			float cz = Mathf.Clamp(e.z, -lim.Z, lim.Z);
			if (Mathf.Abs(cx - e.x) > 0.01f || Mathf.Abs(cy - e.y) > 0.01f || Mathf.Abs(cz - e.z) > 0.01f)
			{
				t.localRotation = JointCanonicalToLocal(bone, Quaternion.Euler(cx, cy, cz));
			}
		}
	}
private void ApplyJointPreviewToBone(HumanBodyBones bone, Transform t, Quaternion rest, bool save)
	{
		if (save && (!_jointPreviewHasSaved || _jointPreviewSavedBone != bone))
		{
			RestoreJointPreviewBone();
			_jointPreviewSavedBone = bone;
			_jointPreviewSavedRot = t.localRotation;
			_jointPreviewHasSaved = true;
		}
		JointAxisLimitConfig lim = GetJointAxisLimits(bone);
		Vector3 e = ComputeJointLocalEuler(bone);
		float cur = _jointPreviewAxis == 0 ? e.x : (_jointPreviewAxis == 1 ? e.y : e.z);
		float max = _jointPreviewAxis == 0 ? lim.X : (_jointPreviewAxis == 1 ? lim.Y : lim.Z);
		float sign = cur < -0.01f ? -1f : 1f;
		float angle = sign * max;
		Vector3 target = _jointPreviewAxis == 0 ? new Vector3(angle, 0f, 0f) : (_jointPreviewAxis == 1 ? new Vector3(0f, angle, 0f) : new Vector3(0f, 0f, angle));
		t.localRotation = JointCanonicalToLocal(bone, Quaternion.Euler(target));
	}
private void RestoreJointPreviewBone()
	{
		if (!_jointPreviewHasSaved) return;
		_jointPreviewHasSaved = false;
		if (_boneMap != null && _boneMap.TryGetValue(_jointPreviewSavedBone, out Transform t) && !AvatarLocator.IsNull(t))
		{
			t.localRotation = _jointPreviewSavedRot;
		}
	}
private void RefreshJointList()
	{
		_jointList.Clear();
		if (_boneMap != null)
		{
			foreach (HumanBodyBones b in _boneMap.Keys) _jointList.Add(b);
			_jointList.Sort();
		}
		if (_jointList.Count == 0)
		{
			_jointIndex = 0;
			_jointSelected = HumanBodyBones.Hips;
		}
		else
		{
			if (_jointIndex < 0 || _jointIndex >= _jointList.Count) _jointIndex = 0;
			_jointSelected = _jointList[_jointIndex];
		}
	}
private void SelectJointDelta(int delta)
	{
		RestoreJointPreviewBone();
		_jointPreview = false;
		RefreshJointList();
		if (_jointList.Count == 0) return;
		_jointIndex = (_jointIndex + delta + _jointList.Count) % _jointList.Count;
		_jointSelected = _jointList[_jointIndex];
		ReapplyRetargetPose();
		SyncJointUI();
	}
private void ToggleJointPreview()
	{
		if (_jointPreview)
		{
			_jointPreview = false;
			RestoreJointPreviewBone();
		}
		else
		{
			_jointPreview = true;
			_jointPreviewHasSaved = false;
		}
		ReapplyRetargetPose();
		SyncJointUI();
	}
private void SetJointPreviewAxis(int axis)
	{
		RestoreJointPreviewBone();
		_jointPreviewAxis = axis;
		if (_jointPreview)
		{
			_jointPreviewHasSaved = false;
			ReapplyRetargetPose();
		}
		SyncJointUI();
	}
private void OnJointAxisInputEnd(int axis, string text)
	{
		if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
		{
			SetJointAxisMax(_jointSelected, axis, v);
		}
		else
		{
			SyncJointUI();
		}
	}
private void StepJointAxisMax(int axis, float delta)
	{
		JointAxisLimitConfig lim = GetJointAxisLimits(_jointSelected);
		float cur = axis == 0 ? lim.X : (axis == 1 ? lim.Y : lim.Z);
		SetJointAxisMax(_jointSelected, axis, cur + delta);
	}
private void BuildJointPanel()
	{
		if (_jointPanel != null || _uiRoot == null) return;
		_jointPanel = Ui.CreateUIObject("JointLimitPanel", _uiRoot.transform);
		RectTransform rt = _jointPanel.GetComponent<RectTransform>();
		rt.anchorMin = new Vector2(0f, 1f);
		rt.anchorMax = new Vector2(0f, 1f);
		rt.pivot = new Vector2(0f, 1f);
		rt.anchoredPosition = new Vector2(1320f, -20f);
		rt.sizeDelta = new Vector2(380f, 390f);
		rt.localScale = new Vector3(1.2f, 1.2f, 1f);
		Image img = _jointPanel.AddComponent<Image>();
		Sprite bg = NativeUi.BgSprite();
		if (bg != null)
		{
			img.sprite = bg; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2f; img.color = Color.white;
		}
		else
		{
			img.sprite = Ui.White(); img.color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color dim = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_jointPanel != null) _jointPanel.SetActive(false);
			if (_jointPreview) { _jointPreview = false; RestoreJointPreviewBone(); ReapplyRetargetPose(); }
		}, out _);
		NativeUi.CreateLabel(_jointPanel.transform, "JointTitle", "关节限幅 (XYZ)", 14f, new Vector2(44f, -10f), new Vector2(220f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointPrev", "<", 14f, new Vector2(14f, -48f), new Vector2(28f, 26f), () => SelectJointDelta(-1), out _);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointNext", ">", 14f, new Vector2(338f, -48f), new Vector2(28f, 26f), () => SelectJointDelta(1), out _);
		_jointNameLabel = NativeUi.CreateLabel(_jointPanel.transform, "JointName", "-", 12f, new Vector2(48f, -48f), new Vector2(282f, 26f), dim, (TextAlignmentOptions)514);
		_jointAngleLabel = NativeUi.CreateLabel(_jointPanel.transform, "JointAngle", "X: 0.0°  Y: 0.0°  Z: 0.0°", 14f, new Vector2(14f, -88f), new Vector2(352f, 30f), Color.white, (TextAlignmentOptions)514);
		string[] axisNames = new string[] { "X", "Y", "Z" };
		for (int i = 0; i < 3; i++)
		{
			int axis = i;
			float y = -132f - i * 34f;
			NativeUi.CreateLabel(_jointPanel.transform, "JointAxisL" + i, axisNames[i] + " 上限", 12f, new Vector2(14f, y), new Vector2(64f, 24f), dim, (TextAlignmentOptions)513);
			NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointMinus" + i, "-", 13f, new Vector2(82f, y), new Vector2(26f, 24f), () => StepJointAxisMax(axis, -5f), out _);
			_jointMaxInputs[i] = Ui.CreateInputField("JointMaxInput" + i, _jointPanel.transform, "180", 12, new Vector2(112f, y), new Vector2(64f, 24f), (string text) => OnJointAxisInputEnd(axis, text));
			NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointPlus" + i, "+", 13f, new Vector2(180f, y), new Vector2(26f, 24f), () => StepJointAxisMax(axis, 5f), out _);
			NativeUi.CreateLabel(_jointPanel.transform, "JointDeg" + i, "°", 12f, new Vector2(210f, y), new Vector2(20f, 24f), dim, (TextAlignmentOptions)513);
		}
		NativeUi.CreateLabel(_jointPanel.transform, "JointAxisL", "预览轴", 12f, new Vector2(14f, -238f), new Vector2(60f, 24f), dim, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointAxisX", "X", 12f, new Vector2(80f, -238f), new Vector2(56f, 24f), () => SetJointPreviewAxis(0), out _);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointAxisY", "Y", 12f, new Vector2(142f, -238f), new Vector2(56f, 24f), () => SetJointPreviewAxis(1), out _);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointAxisZ", "Z", 12f, new Vector2(204f, -238f), new Vector2(56f, 24f), () => SetJointPreviewAxis(2), out _);
		NativeUi.CreateButton(_jointPanel.transform, false, "BtnJointPreview", "预览最大角: 关", 12f, new Vector2(14f, -278f), new Vector2(200f, 28f), () => ToggleJointPreview(), out _jointPreviewLabel);
		NativeUi.CreateLabel(_jointPanel.transform, "JointHint", "角度相对静止姿态；输入会保存到 retarget.json", 11f, new Vector2(14f, -322f), new Vector2(352f, 28f), dim, (TextAlignmentOptions)513);
		_jointPanel.SetActive(false);
	}
private void ToggleJointPanel()
	{
		EnsureRetargetLoaded();
		if (_jointPanel == null) BuildJointPanel();
		if (_jointPanel == null) return;
		bool open = !_jointPanel.activeSelf;
		if (open)
		{
			if (_rtPanel != null) _rtPanel.SetActive(false);
			RestoreJointPreviewBone();
			_jointPreview = false;
			RefreshJointList();
		}
		else
		{
			RestoreJointPreviewBone();
			_jointPreview = false;
		}
		_jointPanel.SetActive(open);
		SyncJointUI();
	}
private void SyncJointUI()
	{
		if (_jointPanel == null) return;
		RefreshJointList();
		if (_jointNameLabel != null)
		{
			Transform t = null;
			if (_boneMap != null) _boneMap.TryGetValue(_jointSelected, out t);
			string tn = AvatarLocator.IsNull(t) ? "-" : t.name;
			_jointNameLabel.text = _jointSelected + " / " + tn + "  [" + (_jointList.Count > 0 ? (_jointIndex + 1) : 0) + "/" + _jointList.Count + "]";
		}
		JointAxisLimitConfig lim = GetJointAxisLimits(_jointSelected);
		float[] vals = new float[] { lim.X, lim.Y, lim.Z };
		for (int i = 0; i < 3; i++)
		{
			if (_jointMaxInputs[i] != null && !_jointMaxInputs[i].isFocused)
			{
				SafeSetInputText(_jointMaxInputs[i], vals[i].ToString("0.#", CultureInfo.InvariantCulture));
			}
		}
		if (_jointPreviewLabel != null)
		{
			_jointPreviewLabel.text = _jointPreview ? "预览最大角: 开" : "预览最大角: 关";
		}
		UpdateJointPanelLive();
	}
private void UpdateJointPanelLive()
	{
		if (_jointPanel == null || !_jointPanel.activeSelf || _jointAngleLabel == null) return;
		if (_jointPreview)
		{
			if (_boneMap != null && _boneMap.TryGetValue(_jointSelected, out Transform pt) && !AvatarLocator.IsNull(pt))
			{
				ApplyJointPreviewToBone(_jointSelected, pt, Quaternion.identity, true);
			}
			JointAxisLimitConfig lim = GetJointAxisLimits(_jointSelected);
			float max = _jointPreviewAxis == 0 ? lim.X : (_jointPreviewAxis == 1 ? lim.Y : lim.Z);
			string ax = _jointPreviewAxis == 0 ? "X" : (_jointPreviewAxis == 1 ? "Y" : "Z");
			_jointAngleLabel.text = "预览 " + ax + " 轴: " + max.ToString("0.0", CultureInfo.InvariantCulture) + "°";
		}
		else
		{
			Vector3 e = ComputeJointLocalEuler(_jointSelected);
			_jointAngleLabel.text = "X: " + e.x.ToString("0.0", CultureInfo.InvariantCulture) + "°  Y: " + e.y.ToString("0.0", CultureInfo.InvariantCulture) + "°  Z: " + e.z.ToString("0.0", CultureInfo.InvariantCulture) + "°";
		}
	}
private void SyncRetargetUI()
	{
		if ((Object)(object)_rtScaleInput != (Object)null && !_rtScaleInput.isFocused)
		{
			SafeSetInputText(_rtScaleInput, GetRetargetRowValue(0).ToString("0.000", CultureInfo.InvariantCulture));
		}
		if ((Object)(object)_rtArmInput != (Object)null && !_rtArmInput.isFocused)
		{
			SafeSetInputText(_rtArmInput, _rtArmIkWeight.ToString("0.00", CultureInfo.InvariantCulture));
		}
		if ((Object)(object)_rtLegInput != (Object)null && !_rtLegInput.isFocused)
		{
			SafeSetInputText(_rtLegInput, _rtLegIkWeight.ToString("0.00", CultureInfo.InvariantCulture));
		}
		if ((Object)(object)_rtAutoLabel != (Object)null)
		{
			((TMP_Text)_rtAutoLabel).text = (_rtUseAutoScale ? "自动比例: 开" : "自动比例: 关");
		}
		if ((Object)(object)_rtLimbToggleLabel != (Object)null)
		{
			((TMP_Text)_rtLimbToggleLabel).text = (_rtLimbLimitEnabled ? "上肢限幅: 开" : "上肢限幅: 关");
		}
		if ((Object)(object)_rtFloorToggleLabel != (Object)null)
		{
			((TMP_Text)_rtFloorToggleLabel).text = (_rtFloorCollisionEnabled ? "地板约束: 开" : "地板约束: 关");
		}
		if ((Object)(object)_rtInertiaToggleLabel != (Object)null)
		{
			((TMP_Text)_rtInertiaToggleLabel).text = (_rtInertiaEnabled ? "惯性: 开" : "惯性: 关");
		}
		if ((Object)(object)_rtArmAvoidToggleLabel != (Object)null)
		{
			((TMP_Text)_rtArmAvoidToggleLabel).text = (_rtArmAvoidEnabled ? "全身避让: 开" : "全身避让: 关");
		}
		for (int k = 0; k < _rtArmAvoidInputs.Length; k++)
		{
			InputField val = _rtArmAvoidInputs[k];
			if ((Object)(object)val != (Object)null && !val.isFocused)
			{
				SafeSetInputText(val, GetArmAvoidValue(k).ToString((k == 2) ? "0.00" : "0.#", CultureInfo.InvariantCulture));
			}
		}
		for (int j = 0; j < _rtInertiaInputs.Length; j++)
		{
			InputField val = _rtInertiaInputs[j];
			if ((Object)(object)val != (Object)null && !val.isFocused)
			{
				SafeSetInputText(val, GetInertiaValue(j).ToString((j == 2) ? "0.00" : "0.#", CultureInfo.InvariantCulture));
			}
		}
		if ((Object)(object)_rtFingerToggleLabel != (Object)null)
		{
			((TMP_Text)_rtFingerToggleLabel).text = (_rtFingerJointLimitEnabled ? "手指弯曲限制: 开" : "手指弯曲限制: 关");
		}
		if ((Object)(object)_rtFloorInput != (Object)null && !_rtFloorInput.isFocused)
		{
			SafeSetInputText(_rtFloorInput, _rtFloorOffset.ToString("0.000", CultureInfo.InvariantCulture));
		}
		if ((Object)(object)_rtCenterDampInput != (Object)null && !_rtCenterDampInput.isFocused)
		{
			SafeSetInputText(_rtCenterDampInput, _rtCenterYDamping.ToString("0.00", CultureInfo.InvariantCulture));
		}
		if ((Object)(object)_rtHeelInput != (Object)null && !_rtHeelInput.isFocused)
		{
			SafeSetInputText(_rtHeelInput, _rtHeelHeight.ToString("0.00", CultureInfo.InvariantCulture));
		}
		for (int i = 0; i < _rtLimbInputs.Length; i++)
		{
			InputField val = _rtLimbInputs[i];
			if ((Object)(object)val != (Object)null && !val.isFocused)
			{
				SafeSetInputText(val, (i % 2 == 0) ? GetLimbValue(i).ToString("0.00", CultureInfo.InvariantCulture) : GetLimbValue(i).ToString("0.#", CultureInfo.InvariantCulture));
			}
		}
		if ((Object)(object)_btnVirtualSkelLabel != (Object)null)
		{
			((TMP_Text)_btnVirtualSkelLabel).text = (_showVirtualSkeleton ? "虚拟骨架: 开 (F8)" : "虚拟骨架: 关 (F8)");
		}
		if ((Object)(object)_rtInfoLabel != (Object)null)
		{
			((TMP_Text)_rtInfoLabel).text = "比例: " + EffectiveRetargetScale().ToString("0.0000", CultureInfo.InvariantCulture) + "  臂: " + EffectiveArmScale().ToString("0.0000", CultureInfo.InvariantCulture) + ((_rtUseAutoScale ? " (自动)" : " (手动)") + "\n纯实验腿部  地面偏移 " + _rtFloorOffset.ToString("0.000", CultureInfo.InvariantCulture) + "\n虚拟骨架 " + (_showVirtualSkeleton ? "开" : "关") + "   辅助骨: 紫色");
		}
	}
    }
}
