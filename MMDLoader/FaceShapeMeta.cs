using System;
using System.Collections.Generic;

namespace AvatarPoseEditor.MMDLoader
{
/// <summary>
/// Gogh 111 个逻辑形变的元数据：来自 P_Avatar_00000 prefab 的 AvatarBlendShape[]
/// （Group：同组为同一位置的互斥形体；IsNotExclusive=1 表示同组内可叠加）。
/// 门禁按 Group（一整个位置）生效，而不是按单个逻辑形变名。
/// </summary>
public struct FaceMeta
{
	public int Group;

	public bool IsNotExclusive;

	public FaceMeta(int group, bool isNotExclusive)
	{
		Group = group;
		IsNotExclusive = isNotExclusive;
	}
}

public static class FaceShapeMeta
{
	public static readonly Dictionary<string, FaceMeta> Table = new Dictionary<string, FaceMeta>(StringComparer.Ordinal)
	{
		{ "ME_BEARD_BlendShape_BEARD_On", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_01", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_02", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_03", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_04", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_05", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_06", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_07", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_08", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_01", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_02", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_03", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_04", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_05", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_06", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_07", new FaceMeta(1, false) },
		{ "ME_BEARD_BlendShape_BEARD_Open_08", new FaceMeta(1, false) },
		{ "ME_BODY_BlendShape_BODY_Arm_01", new FaceMeta(2, false) },
		{ "ME_BODY_BlendShape_BODY_Arm_02", new FaceMeta(2, false) },
		{ "ME_BODY_BlendShape_BODY_Leg_01", new FaceMeta(2, false) },
		{ "ME_BODY_BlendShape_BODY_Leg_02", new FaceMeta(2, false) },
		{ "ME_BODY_BlendShape_BODY_Hips", new FaceMeta(2, false) },
		{ "ME_BROWS_BlendShape_BROWS_Thick", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Slim", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Form", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Anger", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Trouble", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Surprise", new FaceMeta(11, false) },
		{ "ME_BROWS_BlendShape_BROWS_Down", new FaceMeta(11, true) },
		{ "ME_BROWS_BlendShape_BROWS_Short", new FaceMeta(11, true) },
		{ "ME_BROWS_BlendShape_BROWS_Lift", new FaceMeta(11, true) },
		{ "ME_BROWS_BlendShape_BROWS_Droop", new FaceMeta(11, true) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_Side_Off", new FaceMeta(8, true) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_Under_Off", new FaceMeta(8, true) },
		{ "ME_EYE_BlendShape_EYE_EyeHighlight_Off", new FaceMeta(9, false) },
		{ "ME_EYE_BlendShape_EYE_EyeHighlight_Pupil_Left", new FaceMeta(9, false) },
		{ "ME_EYE_BlendShape_EYE_EyeHighlight_Pupil_Right", new FaceMeta(9, false) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_Off", new FaceMeta(8, true) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_On", new FaceMeta(8, false) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_Under_On", new FaceMeta(8, true) },
		{ "ME_EYE_BlendShape_EYE_Eyelash_Side_On", new FaceMeta(8, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Off", new FaceMeta(5, false) },
		{ "ME_EYE_BlendShape_EYE_Iris_Left", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Right", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Small", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Slim", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Wide", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Up", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Down", new FaceMeta(5, true) },
		{ "ME_EYE_BlendShape_EYE_Pupil_Off", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Pupil_Small", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Pupil_Stretch", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Pupil_Shrink", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Left", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Right", new FaceMeta(6, false) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Small", new FaceMeta(6, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Slim", new FaceMeta(6, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Wide", new FaceMeta(6, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Up", new FaceMeta(6, true) },
		{ "ME_EYE_BlendShape_EYE_Iris_Pupil_Down", new FaceMeta(6, true) },
		{ "ME_FACE_BlendShape_CHEEK_Off", new FaceMeta(13, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Gallant", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Droop", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Lift", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Smile", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Smile_R", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Smile_L", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Jitome_UP", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Jitome_under", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Saucy", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Cool", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Sleepy", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Bank", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Close", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Close_R", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Close_L", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_lovely", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_lovely_R", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_lovely_L", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Up", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Down", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Large", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Small", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Stretch", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_EYE_Shrink", new FaceMeta(4, false) },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_A", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_I", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_U", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_E", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_O", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Neko", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Sulk", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Smile", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Wide", new FaceMeta(12, true) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Small", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Up", new FaceMeta(12, true) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Down", new FaceMeta(12, true) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Smile_Open", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Awawa", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Gununu", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Po", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Tongue", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Tehepero_R", new FaceMeta(12, false) },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Tehepero_L", new FaceMeta(12, false) },
		{ "ME_OTHERS_BlendShape_OTHERS_A_OTHERS_01", new FaceMeta(14, false) },
		{ "ME_OTHERS_BlendShape_OTHERS_A_OTHERS_02", new FaceMeta(14, false) },
		{ "ME_OTHERS_BlendShape_OTHERS_A_OTHERS_03", new FaceMeta(14, false) },
		{ "ME_TOOTH_BlendShape_TOOTH_Yae", new FaceMeta(15, false) },
		{ "ME_TOOTH_BlendShape_TOOTH_Yae_R", new FaceMeta(15, false) },
		{ "ME_TOOTH_BlendShape_TOOTH_Yae_L", new FaceMeta(15, false) },
		{ "ME_TOOTH_BlendShape_TOOTH_Fang", new FaceMeta(15, false) },
	};

	public static bool TryGet(string name, out FaceMeta meta)
	{
		return Table.TryGetValue(name, out meta);
	}

	public static string GroupKey(string shapeName)
	{
		if (!string.IsNullOrEmpty(shapeName) && Table.TryGetValue(shapeName, out var meta))
		{
			return GroupKeyForId(meta.Group);
		}
		return "OTHERS";
	}

	public static int GroupId(string shapeName)
	{
		if (!string.IsNullOrEmpty(shapeName) && Table.TryGetValue(shapeName, out var meta))
		{
			return meta.Group;
		}
		return 0;
	}

	public static string GroupKeyForId(int group)
	{
		switch (group)
		{
		case 1: return "BEARD";
		case 2: return "BODY";
		case 4: return "EYE";
		case 5: return "IRIS";
		case 6: return "PUPIL";
		case 8: return "LASH";
		case 9: return "HIGHLIGHT";
		case 11: return "BROWS";
		case 12: return "MOUTH";
		case 13: return "CHEEK";
		case 14: return "OTHERS";
		case 15: return "TOOTH";
		default: return "GROUP" + group;
		}
	}

	public static bool IsValidGroupKey(string key)
	{
		switch (key)
		{
		case "BEARD":
		case "BODY":
		case "EYE":
		case "IRIS":
		case "PUPIL":
		case "LASH":
		case "HIGHLIGHT":
		case "BROWS":
		case "MOUTH":
		case "CHEEK":
		case "OTHERS":
		case "TOOTH":
			return true;
		default:
			return false;
		}
	}

	public static string GroupDisplay(string groupKey)
	{
		switch (groupKey)
		{
		case "BEARD": return "胡须";
		case "BODY": return "体型";
		case "EYE": return "眼型";
		case "IRIS": return "虹膜";
		case "PUPIL": return "瞳孔";
		case "LASH": return "睫毛";
		case "HIGHLIGHT": return "高光";
		case "BROWS": return "眉";
		case "MOUTH": return "嘴";
		case "CHEEK": return "腮红";
		case "OTHERS": return "其他";
		case "TOOTH": return "牙";
		default: return groupKey;
		}
	}
}
}
