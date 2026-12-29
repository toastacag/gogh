using System;
using System.Collections.Generic;

namespace AvatarPoseEditor
{

public static class FaceShapeMeta
{
	public static readonly Dictionary<string, FaceMeta> Table = new Dictionary<string, FaceMeta>(StringComparer.Ordinal)
	{
		{
			"ME_BEARD_BlendShape_BEARD_On",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_01",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_02",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_03",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_04",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_05",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_06",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_07",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_08",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_01",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_02",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_03",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_04",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_05",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_06",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_07",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BEARD_BlendShape_BEARD_Open_08",
			new FaceMeta(1, isNotExclusive: false)
		},
		{
			"ME_BODY_BlendShape_BODY_Arm_01",
			new FaceMeta(2, isNotExclusive: false)
		},
		{
			"ME_BODY_BlendShape_BODY_Arm_02",
			new FaceMeta(2, isNotExclusive: false)
		},
		{
			"ME_BODY_BlendShape_BODY_Leg_01",
			new FaceMeta(2, isNotExclusive: false)
		},
		{
			"ME_BODY_BlendShape_BODY_Leg_02",
			new FaceMeta(2, isNotExclusive: false)
		},
		{
			"ME_BODY_BlendShape_BODY_Hips",
			new FaceMeta(2, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Thick",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Slim",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Form",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Anger",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Trouble",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Surprise",
			new FaceMeta(11, isNotExclusive: false)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Down",
			new FaceMeta(11, isNotExclusive: true)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Short",
			new FaceMeta(11, isNotExclusive: true)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Lift",
			new FaceMeta(11, isNotExclusive: true)
		},
		{
			"ME_BROWS_BlendShape_BROWS_Droop",
			new FaceMeta(11, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_Side_Off",
			new FaceMeta(8, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_Under_Off",
			new FaceMeta(8, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_EyeHighlight_Off",
			new FaceMeta(9, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_EyeHighlight_Pupil_Left",
			new FaceMeta(9, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_EyeHighlight_Pupil_Right",
			new FaceMeta(9, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_Off",
			new FaceMeta(8, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_On",
			new FaceMeta(8, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_Under_On",
			new FaceMeta(8, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Eyelash_Side_On",
			new FaceMeta(8, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Off",
			new FaceMeta(5, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Left",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Right",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Small",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Slim",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Wide",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Up",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Down",
			new FaceMeta(5, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Pupil_Off",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Pupil_Small",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Pupil_Stretch",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Pupil_Shrink",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Left",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Right",
			new FaceMeta(6, isNotExclusive: false)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Small",
			new FaceMeta(6, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Slim",
			new FaceMeta(6, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Wide",
			new FaceMeta(6, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Up",
			new FaceMeta(6, isNotExclusive: true)
		},
		{
			"ME_EYE_BlendShape_EYE_Iris_Pupil_Down",
			new FaceMeta(6, isNotExclusive: true)
		},
		{
			"ME_FACE_BlendShape_CHEEK_Off",
			new FaceMeta(13, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Gallant",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Droop",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Lift",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Smile",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Smile_R",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Smile_L",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Jitome_UP",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Jitome_under",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Saucy",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Cool",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Sleepy",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Bank",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Close",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Close_R",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Close_L",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_lovely",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_lovely_R",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_lovely_L",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Up",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Down",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Large",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Small",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Stretch",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_EYE_Shrink",
			new FaceMeta(4, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_LIPSYNC_A",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_LIPSYNC_I",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_LIPSYNC_U",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_LIPSYNC_E",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_LIPSYNC_O",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Neko",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Sulk",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Smile",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Wide",
			new FaceMeta(12, isNotExclusive: true)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Small",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Up",
			new FaceMeta(12, isNotExclusive: true)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Down",
			new FaceMeta(12, isNotExclusive: true)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Smile_Open",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Awawa",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Gununu",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Po",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Tongue",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Tehepero_R",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_FACE_BlendShape_FACE_MOUTH_Tehepero_L",
			new FaceMeta(12, isNotExclusive: false)
		},
		{
			"ME_OTHERS_BlendShape_OTHERS_A_OTHERS_01",
			new FaceMeta(14, isNotExclusive: false)
		},
		{
			"ME_OTHERS_BlendShape_OTHERS_A_OTHERS_02",
			new FaceMeta(14, isNotExclusive: false)
		},
		{
			"ME_OTHERS_BlendShape_OTHERS_A_OTHERS_03",
			new FaceMeta(14, isNotExclusive: false)
		},
		{
			"ME_TOOTH_BlendShape_TOOTH_Yae",
			new FaceMeta(15, isNotExclusive: false)
		},
		{
			"ME_TOOTH_BlendShape_TOOTH_Yae_R",
			new FaceMeta(15, isNotExclusive: false)
		},
		{
			"ME_TOOTH_BlendShape_TOOTH_Yae_L",
			new FaceMeta(15, isNotExclusive: false)
		},
		{
			"ME_TOOTH_BlendShape_TOOTH_Fang",
			new FaceMeta(15, isNotExclusive: false)
		}
	};

	public static bool TryGet(string name, out FaceMeta meta)
	{
		return Table.TryGetValue(name, out meta);
	}

	public static string GroupKey(string shapeName)
	{
		if (!string.IsNullOrEmpty(shapeName) && Table.TryGetValue(shapeName, out var value))
		{
			return GroupKeyForId(value.Group);
		}
		return "OTHERS";
	}

	public static int GroupId(string shapeName)
	{
		if (!string.IsNullOrEmpty(shapeName) && Table.TryGetValue(shapeName, out var value))
		{
			return value.Group;
		}
		return 0;
	}

	public static string GroupKeyForId(int group)
	{
		return group switch
		{
			1 => "BEARD", 
			2 => "BODY", 
			4 => "EYE", 
			5 => "IRIS", 
			6 => "PUPIL", 
			8 => "LASH", 
			9 => "HIGHLIGHT", 
			11 => "BROWS", 
			12 => "MOUTH", 
			13 => "CHEEK", 
			14 => "OTHERS", 
			15 => "TOOTH", 
			_ => "GROUP" + group, 
		};
	}

	public static bool IsValidGroupKey(string key)
	{
		switch (key)
		{
		case "MOUTH":
		case "PUPIL":
		case "TOOTH":
		case "BEARD":
		case "BROWS":
		case "CHEEK":
		case "BODY":
		case "IRIS":
		case "LASH":
		case "EYE":
		case "HIGHLIGHT":
		case "OTHERS":
			return true;
		default:
			return false;
		}
	}

	public static string GroupDisplay(string groupKey)
	{
		return groupKey switch
		{
			"BEARD" => "胡须", 
			"BODY" => "体型", 
			"EYE" => "眼型", 
			"IRIS" => "虹膜", 
			"PUPIL" => "瞳孔", 
			"LASH" => "睫毛", 
			"HIGHLIGHT" => "高光", 
			"BROWS" => "眉", 
			"MOUTH" => "嘴", 
			"CHEEK" => "腮红", 
			"OTHERS" => "其他", 
			"TOOTH" => "牙", 
			_ => groupKey, 
		};
	}
}
}
