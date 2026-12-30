using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarPoseEditor.MMDLoader
{

public sealed class MmdPose
{
	public readonly Dictionary<string, Vector3> Pos = new Dictionary<string, Vector3>(StringComparer.Ordinal);

	public readonly Dictionary<string, Quaternion> Rot = new Dictionary<string, Quaternion>(StringComparer.Ordinal);

	/// <summary>虚拟腿 IK 权重：1=正常 IK，0=目标不可达退回 FK；用于 Gogh 端平滑衔接。</summary>
	public readonly Dictionary<string, float> LegIkBlend = new Dictionary<string, float>(StringComparer.Ordinal);

	/// <summary>腿部 roll 辅助参考点（虚拟世界位置，key 为大腿/小腿骨名），用于建立非共线 3D 框架，避免折叠时 roll 退化。</summary>
	public readonly Dictionary<string, Vector3> RollRefPos = new Dictionary<string, Vector3>(StringComparer.Ordinal);
}

/// <summary>
/// 标准 MMD 骨架（数据取自 VMDサイジング用ボーン.pmx）的静止偏移与层级。
/// 每帧用 VMD 的 FK 旋转/位移轨道做正向运动学，得到手/肘/足目标位置，
/// 供 Gogh 端两骨 IK 适配自身的臂长/腿长/肩宽比例。
/// 坐标：MMD(右手 Y-up) → Unity 用 (-x, y, -z)，单位为 MMD 单位（再用比例 k 缩放）。
/// </summary>
public static class MmdSkeleton
{
	private sealed class BoneDef
	{
		public string Name;

		public string Parent;

		public Vector3 Rest; // Unity 轴，MMD 单位（静止世界位置）

		public string InheritSource;

		public float InheritWeight;

		public BoneDef(string name, string parent, Vector3 rest, string inheritSource = null, float inheritWeight = 0f)
		{
			Name = name;
			Parent = parent;
			Rest = rest;
			InheritSource = inheritSource;
			InheritWeight = inheritWeight;
		}
	}

	private static Vector3 U(float x, float y, float z)
	{
		return new Vector3(0f - x, y, 0f - z);
	}

	// MMD 静止骨架（父在前）
	private static readonly BoneDef[] Bones = new BoneDef[]
	{
		new BoneDef("全ての親", null, U(0f, 0f, 0f)),
		new BoneDef("センター", "全ての親", U(0f, 9.1999998f, 0f)),
		new BoneDef("グルーブ", "センター", U(0f, 9.3999996f, 0f)),
		new BoneDef("腰", "グルーブ", U(0f, 12.310191f, 0.27355f)),
		new BoneDef("下半身", "腰", U(0f, 13.6775f, -0.1676684f)),
		new BoneDef("上半身", "腰", U(0f, 13.705861f, -0.16766843f)),
		new BoneDef("上半身2", "上半身", U(0f, 15.237123f, -0.094110757f)),
		new BoneDef("首", "上半身2", U(0f, 17.59141f, 0.15673004f)),
		new BoneDef("頭", "首", U(0f, 18.189171f, 0.04502717f)),
		new BoneDef("両目", "頭", U(0f, 21.352911f, 0.10834645f)),
		new BoneDef("腰キャンセル右", "下半身", U(-0.92375106f, 11.398652f, 0.17484792f), "腰", -1.000000f),
		new BoneDef("右足", "腰キャンセル右", U(-0.92375106f, 11.398652f, 0.17484792f)),
		new BoneDef("右ひざ", "右足", U(-0.83507925f, 7.1804981f, 0.01345831f)),
		new BoneDef("右足IK親", "全ての親", U(-0.83228523f, 0f, 0.50692946f)),
		new BoneDef("右足ＩＫ", "右足IK親", U(-0.83228523f, 1.7369353f, 0.50692946f)),
		new BoneDef("右つま先ＩＫ", "右足ＩＫ", U(-0.83228552f, 0f, -1.9076781f)),
		new BoneDef("右足首", "右ひざ", U(-0.83319741f, 1.7405324f, 0.50530946f)),
		new BoneDef("右つま先", "右足首", U(-0.83231407f, 0.062731937f, -1.8207929f)),
		new BoneDef("腰キャンセル左", "下半身", U(0.92375106f, 11.398652f, 0.17484792f), "腰", -1.000000f),
		new BoneDef("左足", "腰キャンセル左", U(0.92375106f, 11.398652f, 0.17484792f)),
		new BoneDef("左ひざ", "左足", U(0.83507925f, 7.1804981f, 0.01345831f)),
		new BoneDef("左足IK親", "全ての親", U(0.83228523f, 0f, 0.50692946f)),
		new BoneDef("左足ＩＫ", "左足IK親", U(0.83228523f, 1.7369353f, 0.50692946f)),
		new BoneDef("左つま先ＩＫ", "左足ＩＫ", U(0.83228552f, 0f, -1.9076781f)),
		new BoneDef("左足首", "左ひざ", U(0.83319741f, 1.7405324f, 0.50530946f)),
		new BoneDef("左つま先", "左足首", U(0.83231407f, 0.062731937f, -1.8207929f)),
		new BoneDef("右肩P", "上半身2", U(-0.87970614f, 17.418674f, 0.19835201f)),
		new BoneDef("右肩", "右肩P", U(-0.87970614f, 17.418674f, 0.19835201f)),
		new BoneDef("右肩C", "右肩", U(-1.4343687f, 16.578402f, 0.19835201f), "右肩P", -1.000000f),
		new BoneDef("右腕", "右肩C", U(-1.4343687f, 16.578402f, 0.19835201f)),
		new BoneDef("右腕捩", "右腕", U(-2.6262436f, 15.77901f, 0.19437045f)),
		new BoneDef("右腕捩1", "右腕", U(-2.0768876f, 16.147465f, 0.19620562f), "右腕捩", 0.250000f),
		new BoneDef("右腕捩2", "右腕", U(-2.4816365f, 15.875998f, 0.19485353f), "右腕捩", 0.500000f),
		new BoneDef("右腕捩3", "右腕", U(-2.8863857f, 15.604532f, 0.19350143f), "右腕捩", 0.750000f),
		new BoneDef("右ひじ", "右腕捩", U(-3.4208272f, 15.246082f, 0.19835356f)),
		new BoneDef("右手捩", "右ひじ", U(-4.6524453f, 14.329061f, 0.17235908f)),
		new BoneDef("右手捩1", "右ひじ", U(-4.0328822f, 14.790367f, 0.18543555f), "右手捩", 0.250000f),
		new BoneDef("右手捩2", "右ひじ", U(-4.4963598f, 14.445277f, 0.17565341f), "右手捩", 0.500000f),
		new BoneDef("右手捩3", "右ひじ", U(-4.9598379f, 14.100186f, 0.16587126f), "右手捩", 0.750000f),
		new BoneDef("右手首", "右手捩", U(-5.4735241f, 13.717712f, 0.15502942f)),
		new BoneDef("右ダミー", "右手首", U(-5.7577691f, 13.214769f, 0.15502942f)),
		new BoneDef("右手先", "右手首", U(-5.786375f, 13.484913f, 0.14333674f)),
		new BoneDef("右親指０", "右手首", U(-5.8085122f, 13.338226f, -0.11809229f)),
		new BoneDef("右親指１", "右親指０", U(-5.9760065f, 13.148483f, -0.25465316f)),
		new BoneDef("右親指２", "右親指１", U(-6.1666036f, 13.007998f, -0.28888983f)),
		new BoneDef("右親指先", "右親指２", U(-6.4023404f, 12.834235f, -0.33113754f)),
		new BoneDef("右小指１", "右手先", U(-6.2217593f, 13.173026f, 0.47076896f)),
		new BoneDef("右小指２", "右小指１", U(-6.422287f, 13.02508f, 0.47076896f)),
		new BoneDef("右小指３", "右小指２", U(-6.5426002f, 12.936394f, 0.47076896f)),
		new BoneDef("右小指先", "右小指３", U(-6.7365031f, 12.793463f, 0.47076896f)),
		new BoneDef("右中指１", "右手先", U(-6.3073664f, 13.126534f, 0.10137642f)),
		new BoneDef("右中指２", "右中指１", U(-6.6219859f, 12.8945f, 0.10137642f)),
		new BoneDef("右中指３", "右中指２", U(-6.8369465f, 12.736035f, 0.10137642f)),
		new BoneDef("右中指先", "右中指３", U(-7.0703802f, 12.563971f, 0.10137642f)),
		new BoneDef("右薬指１", "右手先", U(-6.3083472f, 13.12799f, 0.28976768f)),
		new BoneDef("右薬指２", "右薬指１", U(-6.5780001f, 12.929104f, 0.28976768f)),
		new BoneDef("右薬指３", "右薬指２", U(-6.7756681f, 12.78342f, 0.28976768f)),
		new BoneDef("右薬指先", "右薬指３", U(-7.026403f, 12.598577f, 0.28976768f)),
		new BoneDef("右人指１", "右手先", U(-6.3083472f, 13.12799f, -0.084617071f)),
		new BoneDef("右人指２", "右人指１", U(-6.5780001f, 12.929104f, -0.084617071f)),
		new BoneDef("右人指３", "右人指２", U(-6.7756681f, 12.78342f, -0.084617071f)),
		new BoneDef("右人差指先", "右人指３", U(-7.026403f, 12.598577f, -0.084617071f)),
		new BoneDef("左肩P", "上半身2", U(0.87970614f, 17.418674f, 0.19835201f)),
		new BoneDef("左肩", "左肩P", U(0.87970614f, 17.418674f, 0.19835201f)),
		new BoneDef("左肩C", "左肩", U(1.4343687f, 16.578402f, 0.19835201f), "左肩P", -1.000000f),
		new BoneDef("左腕", "左肩C", U(1.4343687f, 16.578402f, 0.19835201f)),
		new BoneDef("左腕捩", "左腕", U(2.6262436f, 15.77901f, 0.19437045f)),
		new BoneDef("左腕捩1", "左腕", U(2.0768876f, 16.147465f, 0.19620562f), "左腕捩", 0.250000f),
		new BoneDef("左腕捩2", "左腕", U(2.4816365f, 15.875998f, 0.19485353f), "左腕捩", 0.500000f),
		new BoneDef("左腕捩3", "左腕", U(2.8863857f, 15.604532f, 0.19350143f), "左腕捩", 0.750000f),
		new BoneDef("左ひじ", "左腕捩", U(3.4208272f, 15.246082f, 0.19835356f)),
		new BoneDef("左手捩", "左ひじ", U(4.6524453f, 14.329061f, 0.17235908f)),
		new BoneDef("左手捩1", "左ひじ", U(4.0328822f, 14.790367f, 0.18543555f), "左手捩", 0.250000f),
		new BoneDef("左手捩2", "左ひじ", U(4.4963598f, 14.445277f, 0.17565341f), "左手捩", 0.500000f),
		new BoneDef("左手捩3", "左ひじ", U(4.9598379f, 14.100186f, 0.16587126f), "左手捩", 0.750000f),
		new BoneDef("左手首", "左手捩", U(5.4735241f, 13.717712f, 0.15502942f)),
		new BoneDef("左ダミー", "左手首", U(5.7577691f, 13.214769f, 0.15502942f)),
		new BoneDef("左手先", "左手首", U(5.786375f, 13.484913f, 0.14333674f)),
		new BoneDef("左親指０", "左手首", U(5.8085122f, 13.338226f, -0.11809229f)),
		new BoneDef("左親指１", "左親指０", U(5.9760065f, 13.148483f, -0.25465316f)),
		new BoneDef("左親指２", "左親指１", U(6.1666036f, 13.007998f, -0.28888983f)),
		new BoneDef("左親指先", "左親指２", U(6.4023404f, 12.834235f, -0.33113754f)),
		new BoneDef("左小指１", "左手先", U(6.2217593f, 13.173026f, 0.47076896f)),
		new BoneDef("左小指２", "左小指１", U(6.422287f, 13.02508f, 0.47076896f)),
		new BoneDef("左小指３", "左小指２", U(6.5426002f, 12.936394f, 0.47076896f)),
		new BoneDef("左小指先", "左小指３", U(6.7365031f, 12.793463f, 0.47076896f)),
		new BoneDef("左中指１", "左手先", U(6.3073664f, 13.126534f, 0.10137642f)),
		new BoneDef("左中指２", "左中指１", U(6.6219859f, 12.8945f, 0.10137642f)),
		new BoneDef("左中指３", "左中指２", U(6.8369465f, 12.736035f, 0.10137642f)),
		new BoneDef("左中指先", "左中指３", U(7.0703802f, 12.563971f, 0.10137642f)),
		new BoneDef("左薬指１", "左手先", U(6.3083472f, 13.12799f, 0.28976768f)),
		new BoneDef("左薬指２", "左薬指１", U(6.5780001f, 12.929104f, 0.28976768f)),
		new BoneDef("左薬指３", "左薬指２", U(6.7756681f, 12.78342f, 0.28976768f)),
		new BoneDef("左薬指先", "左薬指３", U(7.026403f, 12.598577f, 0.28976768f)),
		new BoneDef("左人指１", "左手先", U(6.3083472f, 13.12799f, -0.084617071f)),
		new BoneDef("左人指２", "左人指１", U(6.5780001f, 12.929104f, -0.084617071f)),
		new BoneDef("左人指３", "左人指２", U(6.7756681f, 12.78342f, -0.084617071f)),
		new BoneDef("左人差指先", "左人指３", U(7.026403f, 12.598577f, -0.084617071f)),
		new BoneDef("右足D", "腰キャンセル右", U(-0.92375106f, 11.398652f, 0.17484792f), "右足", 1.000000f),
		new BoneDef("右ひざD", "右足D", U(-0.83507925f, 7.1804981f, 0.01345831f), "右ひざ", 1.000000f),
		new BoneDef("右足首D", "右ひざD", U(-0.83319741f, 1.7405324f, 0.50530946f), "右足首", 1.000000f),
		new BoneDef("右足先EX", "右足首D", U(-0.83259648f, 0.62212342f, -1.0502868f)),
		new BoneDef("左足D", "腰キャンセル左", U(0.92375106f, 11.398652f, 0.17484792f), "左足", 1.000000f),
		new BoneDef("左ひざD", "左足D", U(0.83507925f, 7.1804981f, 0.01345831f), "左ひざ", 1.000000f),
		new BoneDef("左足首D", "左ひざD", U(0.83319741f, 1.7405324f, 0.50530946f), "左足首", 1.000000f),
		new BoneDef("左足先EX", "左足首D", U(0.83259648f, 0.62212342f, -1.0502868f)),
		new BoneDef("下半身先", "下半身", U(0f, 11.6775f, -0.1676684f)),
		new BoneDef("上半身2先", "上半身2", U(0f, 17.59141f, 0.15673004f)),
		new BoneDef("頭先", "頭", U(0f, 20.58917f, 0.04502717f)),
		new BoneDef("右つま先ＩＫ先", "右つま先ＩＫ", U(-0.83228552f, -1f, -1.9076781f)),
		new BoneDef("左つま先ＩＫ先", "左つま先ＩＫ", U(0.83228552f, -1f, -1.9076781f)),
		new BoneDef("右足ＩＫ先", "右足ＩＫ", U(-0.83228523f, 1.7369353f, 1.5f)),
		new BoneDef("左足ＩＫ先", "左足ＩＫ", U(0.83228523f, 1.7369353f, 1.5f))
	};

	public const float FootIkRestY = 1.7369f;

	// 标准 MMD 骨链长度（单位：MMD 单位；由静止偏移表算得）
	public const float MmdLegChainLength = 9.68417f;

	public const float MmdArmChainLength = 4.95104f;

	// Gogh prefab 静止时脚骨相对 AvatarRoot 的本地坐标（左右）
	public static readonly Vector3 GoghRestFootLocalL = new Vector3(-0.0821f, 0.1266f, -0.0378f);

	public static readonly Vector3 GoghRestFootLocalR = new Vector3(0.0821f, 0.1266f, -0.0378f);

	// Gogh prefab 静止时脚踝/脚趾骨相对 AvatarRoot 的高度（地面在 y=0）
	public const float GoghRestFootHeight = 0.1266f;

	public const float GoghRestToeHeight = 0.008f;

	/// <summary>脚踝/膝盖限幅，可由关节限幅面板实时修改（左右分开）。</summary>
	public static float AnkleMaxAngleDegL = 50f;
	public static float AnkleMaxAngleDegR = 50f;
	public static float KneeMinInteriorDegL = 15f;
	public static float KneeMinInteriorDegR = 15f;

	private static Quaternion ClampLocalRotationAngle(Quaternion q, float maxDeg)
	{
		q = Quaternion.Normalize(q);
		if (q.w < 0f)
		{
			q = new Quaternion(0f - q.x, 0f - q.y, 0f - q.z, 0f - q.w);
		}
		float angle = 2f * Mathf.Acos(Mathf.Clamp(q.w, -1f, 1f)) * 57.29578f;
		if (angle <= maxDeg || angle < 0.01f)
		{
			return q;
		}
		return Quaternion.RotateTowards(Quaternion.identity, q, maxDeg);
	}


	private static Dictionary<string, int> _boneIndex;

	private static Dictionary<string, int> GetBoneIndex()
	{
		if (_boneIndex == null)
		{
			Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.Ordinal);
			for (int i = 0; i < Bones.Length; i++)
			{
				map[Bones[i].Name] = i;
			}
			_boneIndex = map;
		}
		return _boneIndex;
	}

	private static Quaternion ScaleQuaternion(Quaternion q, float weight)
	{
		if (weight == 0f)
		{
			return Quaternion.identity;
		}
		q = Quaternion.Normalize(q);
		if (q.w < 0f)
		{
			q = new Quaternion(0f - q.x, 0f - q.y, 0f - q.z, 0f - q.w);
		}
		float angle = 2f * Mathf.Acos(Mathf.Clamp(q.w, -1f, 1f)) * 57.29578f;
		if (angle < 0.01f)
		{
			return Quaternion.identity;
		}
		Vector3 axis = new Vector3(q.x, q.y, q.z);
		if (axis.sqrMagnitude < 1e-12f)
		{
			return Quaternion.identity;
		}
		axis.Normalize();
		return Quaternion.AngleAxis(angle * weight, axis);
	}

	/// <summary>调试用：返回标准 MMD 骨架的 (骨骼名, 父骨骼名) 列表。</summary>
	public static List<KeyValuePair<string, string>> GetDebugHierarchy()
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		for (int i = 0; i < Bones.Length; i++)
		{
			if (Bones[i].Parent != null)
			{
				list.Add(new KeyValuePair<string, string>(Bones[i].Name, Bones[i].Parent));
			}
		}
		return list;
	}

	public static MmdPose Evaluate(VmdMotion motion, float frame)
	{
		return Evaluate(motion, frame, false);
	}

	/// <summary>带虚拟腿部 IK 求解的评估：用 VMD 的 足ＩＫ 目标驱动标准 MMD 腿链，并执行 PMX 付与旋转约束/脚趾 IK。</summary>
	public static MmdPose EvaluateWithLegIk(VmdMotion motion, float frame)
	{
		return Evaluate(motion, frame, true);
	}

	public static MmdPose Evaluate(VmdMotion motion, float frame, bool solveLegIk)
	{
		MmdPose mmdPose = new MmdPose();
		Dictionary<string, Quaternion> rawLocal = (motion != null) ? VmdParser.SampleMmdLocal(motion, frame) : new Dictionary<string, Quaternion>();
		Dictionary<string, int> boneIndex = GetBoneIndex();
		Quaternion[] effectiveLocal = new Quaternion[Bones.Length];
		for (int i = 0; i < Bones.Length; i++)
		{
			BoneDef bone = Bones[i];
			int parentIdx = -1;
			if (bone.Parent != null)
			{
				boneIndex.TryGetValue(bone.Parent, out parentIdx);
			}
			Quaternion parentRot = Quaternion.identity;
			Vector3 parentPos = Vector3.zero;
			if (parentIdx >= 0)
			{
				pose_TryGetRot(mmdPose, Bones[parentIdx].Name, out parentRot);
				mmdPose.Pos.TryGetValue(Bones[parentIdx].Name, out parentPos);
			}
			Vector3 localVec = (parentIdx >= 0) ? (bone.Rest - Bones[parentIdx].Rest) : bone.Rest;
			if (motion != null && motion.BoneTracks.ContainsKey(bone.Name))
			{
				Vector3 posOffset = VmdParser.SampleBonePos(motion, bone.Name, frame);
				localVec += U(posOffset.x, posOffset.y, posOffset.z);
			}
			Quaternion ownLocal = rawLocal.TryGetValue(bone.Name, out var rawQ) ? BoneMapper.MmdToUnityQuat(rawQ) : Quaternion.identity;
			Quaternion effective = ownLocal;
			if (!string.IsNullOrEmpty(bone.InheritSource) && boneIndex.TryGetValue(bone.InheritSource, out int srcIdx) && srcIdx >= 0 && srcIdx < i)
			{
				Quaternion inherit = ScaleQuaternion(effectiveLocal[srcIdx], bone.InheritWeight);
				effective = ownLocal * inherit;
			}
			effectiveLocal[i] = effective;
			mmdPose.Pos[bone.Name] = parentPos + parentRot * localVec;
			mmdPose.Rot[bone.Name] = parentRot * effective;
		}
		if (solveLegIk)
		{
			SolveVirtualLeg(motion, mmdPose, "左足", "左ひざ", "左足首", "左つま先", "左足ＩＫ");
			SolveVirtualLeg(motion, mmdPose, "右足", "右ひざ", "右足首", "右つま先", "右足ＩＫ");
			SolveVirtualToeIk(motion, mmdPose, "左ひざ", "左足首", "左つま先", "左つま先ＩＫ");
			SolveVirtualToeIk(motion, mmdPose, "右ひざ", "右足首", "右つま先", "右つま先ＩＫ");
		}
		return mmdPose;
	}

	private static void pose_TryGetRot(MmdPose pose, string name, out Quaternion q)
	{
		if (pose.Rot.TryGetValue(name, out q))
		{
			return;
		}
		q = Quaternion.identity;
	}

	private static Vector3 RestPosition(string name)
	{
		for (int i = 0; i < Bones.Length; i++)
		{
			if (Bones[i].Name == name)
			{
				return Bones[i].Rest;
			}
		}
		return Vector3.zero;
	}

	/// <summary>
	/// 虚拟 MMD 腿 IK：目标为 足ＩＫ，链条为 [膝盖, 大腿]；膝盖绕大腿 X 轴单侧弯曲并保持最小余量。
	/// 同时更新虚拟大腿/小腿/脚的已解算世界旋转，让后续脚踝/脚趾 IK 与重定向使用真实求解姿态。
	/// </summary>
	private static void SolveVirtualLeg(VmdMotion motion, MmdPose pose, string hipName, string kneeName, string ankleName, string toeName, string ikName)
	{
		if (motion == null || !motion.BoneTracks.TryGetValue(ikName, out var ikTrack) || ikTrack == null || ikTrack.Count == 0)
		{
			return;
		}
		if (!pose.Pos.TryGetValue(hipName, out var hip)
			|| !pose.Pos.TryGetValue(kneeName, out var fkKnee)
			|| !pose.Pos.TryGetValue(ikName, out var target))
		{
			return;
		}
		float l1 = Vector3.Distance(RestPosition(kneeName), RestPosition(hipName));
		float l2 = Vector3.Distance(RestPosition(ankleName), RestPosition(kneeName));
		if (l1 < 0.0001f || l2 < 0.0001f)
		{
			return;
		}
		Vector3 toTarget = target - hip;
		float dist = toTarget.magnitude;
		if (dist < 0.0001f)
		{
			return;
		}
		Vector3 targetDir = toTarget / dist;
		// 膝盖内角限制：目标不可达时不再切换 FK 分支，而是始终在可达球壳上连续求解；
		// 目标落入最小可达球内时，用 FK 脚踝方向只作为方向先验，避免小向量方向旋转剧烈。
		bool isLeftLeg = hipName == "左足";
		float minKneeInteriorDeg = isLeftLeg ? KneeMinInteriorDegL : KneeMinInteriorDegR;
		float ankleMaxDeg = isLeftLeg ? AnkleMaxAngleDegL : AnkleMaxAngleDegR;
		float cosMin = Mathf.Cos(minKneeInteriorDeg * Mathf.Deg2Rad);
		float dMinKnee = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 + l2 * l2 - 2f * l1 * l2 * cosMin));
		float minReach = Mathf.Max(Mathf.Abs(l1 - l2) + 0.0005f, dMinKnee);
		float maxReach = (l1 + l2) * 0.999f;
		float d = Mathf.Clamp(dist, minReach, maxReach);
		Vector3 dir = targetDir;
		Vector3 fkAnkle = pose.Pos.TryGetValue(ankleName, out var fkA) ? fkA : fkKnee;
		Vector3 fkToe = pose.Pos.TryGetValue(toeName, out var fkT) ? fkT : fkAnkle;
		Vector3 fkAnkleDir = fkAnkle - hip;
		if (fkAnkleDir.sqrMagnitude > 1e-10f && dist < minReach)
		{
			fkAnkleDir.Normalize();
			float inside = Mathf.Clamp01((minReach - dist) / Mathf.Max(0.0001f, minReach * 0.75f));
			float priorWeight = inside * inside * (3f - 2f * inside);
			Vector3 blended = Vector3.Lerp(targetDir, fkAnkleDir, priorWeight);
			if (blended.sqrMagnitude > 1e-10f)
			{
				dir = blended.normalized;
			}
		}
		Quaternion oldThigh = pose.Rot.TryGetValue(hipName, out var rH) ? rH : Quaternion.identity;
		Quaternion oldKnee = pose.Rot.TryGetValue(kneeName, out var rK) ? rK : Quaternion.identity;
		Quaternion oldFoot = pose.Rot.TryGetValue(ankleName, out var rA) ? rA : Quaternion.identity;
		Quaternion oldToe = pose.Rot.TryGetValue(toeName, out var rT) ? rT : Quaternion.identity;
		// 膝盖铰链轴跟随虚拟大腿世界旋转；PMX 膝盖角度限制是单侧铰链，正常方向对应 cross(dir, thighX)。
		Vector3 hingeAxis = oldThigh * Vector3.right;
		Vector3 perp = Vector3.Cross(dir, hingeAxis);
		if (perp.sqrMagnitude < 1e-6f)
		{
			Quaternion pelvisRot = pose.Rot.TryGetValue("下半身", out var pr) ? pr : Quaternion.identity;
			Vector3 forward = pelvisRot * Vector3.forward;
			perp = forward - dir * Vector3.Dot(forward, dir);
			if (perp.sqrMagnitude < 1e-8f)
			{
				perp = fkKnee - hip;
				perp -= dir * Vector3.Dot(perp, dir);
			}
			if (perp.sqrMagnitude < 1e-8f)
			{
				return;
			}
		}
		perp.Normalize();
		float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
		float proj = l1 * cosA;
		float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - proj * proj));
		Vector3 knee = hip + dir * proj + perp * h;
		Vector3 ankle = hip + dir * d;
		pose.Pos[kneeName] = knee;
		pose.Pos[ankleName] = ankle;
		// 更新求解后的世界旋转：用“骨方向 + 前向 roll 辅助方向”构造 3D 框架，
		// 虚拟腿完全折叠（髋膝踝共线）时 roll 仍然由带体积的参考方向确定，不再靠最短弧/FK roll。
		Vector3 restThigh = RestPosition(kneeName) - RestPosition(hipName);
		Vector3 restShin = RestPosition(ankleName) - RestPosition(kneeName);
		Vector3 restThighMarker = ForwardPerp(restThigh);
		Vector3 restShinMarker = ForwardPerp(restShin);
		Vector3 targetThighDir = (knee - hip).normalized;
		Vector3 targetShinDir = (ankle - knee).normalized;
		Vector3 thighMarkerHint = oldThigh * restThighMarker;
		Vector3 shinMarkerHint = oldKnee * restShinMarker;
		Quaternion newThigh = BuildLegWorldFrame(restThigh, restThighMarker, targetThighDir, thighMarkerHint);
		pose.Rot[hipName] = newThigh;
		Quaternion newKnee = BuildLegWorldFrame(restShin, restShinMarker, targetShinDir, shinMarkerHint);
		pose.Rot[kneeName] = newKnee;
		pose.RollRefPos[hipName] = hip + newThigh * (restThighMarker * (l1 * 0.25f));
		pose.RollRefPos[kneeName] = knee + newKnee * (restShinMarker * (l2 * 0.25f));
		Quaternion footLocal = Quaternion.Inverse(oldKnee) * oldFoot;
		footLocal = ClampLocalRotationAngle(footLocal, ankleMaxDeg);
		Quaternion newFoot = newKnee * footLocal;
		pose.Rot[ankleName] = newFoot;
		Quaternion toeLocal = Quaternion.Inverse(oldFoot) * oldToe;
		pose.Rot[toeName] = newFoot * toeLocal;
		Vector3 restToe = RestPosition(toeName) - RestPosition(ankleName);
		Vector3 toePos = ankle + newFoot * restToe;
		pose.Pos[toeName] = toePos;
		pose.LegIkBlend[hipName] = 1f;
	}

	private static Vector3 ForwardPerp(Vector3 dir)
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

	/// <summary>
	/// 由静止方向/静止 roll 参考方向与目标方向/目标 roll 参考方向构造完整旋转。
	/// 等价于三点框架（起点+方向点+roll 参考点），避免两骨共线时叉积退化。
	/// </summary>
	private static Quaternion BuildLegWorldFrame(Vector3 restDir, Vector3 restMarker, Vector3 targetDir, Vector3 targetMarkerHint)
	{
		if (restDir.sqrMagnitude < 1e-10f || targetDir.sqrMagnitude < 1e-10f)
		{
			return Quaternion.identity;
		}
		Vector3 r1 = restDir.normalized;
		Vector3 r2 = restMarker - r1 * Vector3.Dot(restMarker, r1);
		if (r2.sqrMagnitude < 1e-8f)
		{
			r2 = ForwardPerp(r1);
		}
		r2.Normalize();
		Vector3 t1 = targetDir.normalized;
		Vector3 t2 = targetMarkerHint - t1 * Vector3.Dot(targetMarkerHint, t1);
		if (t2.sqrMagnitude < 1e-8f)
		{
			t2 = ForwardPerp(t1);
		}
		t2.Normalize();
		Quaternion qSwing = Quaternion.FromToRotation(r1, t1);
		Vector3 swungMarker = qSwing * r2;
		swungMarker -= t1 * Vector3.Dot(swungMarker, t1);
		if (swungMarker.sqrMagnitude < 1e-8f)
		{
			return qSwing;
		}
		swungMarker.Normalize();
		// 必须绕目标骨轴 t1 显式旋转：当两个 roll 参考方向接近相反时，
		// FromToRotation 的 180° 分支会选任意垂直轴，导致骨方向被带偏（腿/脚被甩飞）。
		float twistDeg = Vector3.SignedAngle(swungMarker, t2, t1);
		Quaternion qTwist = Quaternion.AngleAxis(twistDeg, t1);
		return qTwist * qSwing;
	}

	private static void SolveVirtualToeIk(VmdMotion motion, MmdPose pose, string kneeName, string ankleName, string toeName, string toeIkName)
	{
		if (motion == null || !motion.BoneTracks.TryGetValue(toeIkName, out var track) || track == null || track.Count == 0)
		{
			return;
		}
		if (!pose.Pos.TryGetValue(ankleName, out var ankle) || !pose.Pos.TryGetValue(toeIkName, out var target))
		{
			return;
		}
		Quaternion footWorld = pose.Rot.TryGetValue(ankleName, out var fw) ? fw : Quaternion.identity;
		Vector3 restToe = RestPosition(toeName) - RestPosition(ankleName);
		float toeLen = restToe.magnitude;
		if (toeLen < 0.0001f)
		{
			return;
		}
		Vector3 curDir = footWorld * restToe.normalized;
		Vector3 toTarget = target - ankle;
		if (toTarget.sqrMagnitude < 0.0001f)
		{
			return;
		}
		Vector3 targetDir = toTarget.normalized;
		Quaternion oldToeWorld = pose.Rot.TryGetValue(toeName, out var tw) ? tw : footWorld;
		Quaternion toeLocal = Quaternion.Inverse(footWorld) * oldToeWorld;
		Quaternion newFoot = Quaternion.FromToRotation(curDir, targetDir) * footWorld;
		if (pose.Rot.TryGetValue(kneeName, out var kneeWorld))
		{
			float ankleMax = ankleName == "左足首" ? AnkleMaxAngleDegL : AnkleMaxAngleDegR;
			Quaternion local = Quaternion.Inverse(kneeWorld) * newFoot;
			local = ClampLocalRotationAngle(local, ankleMax);
			newFoot = kneeWorld * local;
		}
		pose.Rot[ankleName] = newFoot;
		pose.Pos[toeName] = ankle + targetDir * toeLen;
		pose.Rot[toeName] = newFoot * toeLocal;
	}
}
}
