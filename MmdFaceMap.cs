using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AvatarPoseEditor
{

public static class MmdFaceMap
{
	private const string LIP_A = "ME_FACE_BlendShape_FACE_LIPSYNC_A";

	private const string LIP_I = "ME_FACE_BlendShape_FACE_LIPSYNC_I";

	private const string LIP_U = "ME_FACE_BlendShape_FACE_LIPSYNC_U";

	private const string LIP_E = "ME_FACE_BlendShape_FACE_LIPSYNC_E";

	private const string LIP_O = "ME_FACE_BlendShape_FACE_LIPSYNC_O";

	private const string EYE_CLOSE = "ME_FACE_BlendShape_FACE_EYE_Close";

	private const string EYE_CLOSE_L = "ME_FACE_BlendShape_FACE_EYE_Close_L";

	private const string EYE_CLOSE_R = "ME_FACE_BlendShape_FACE_EYE_Close_R";

	private const string EYE_SMILE = "ME_FACE_BlendShape_FACE_EYE_Smile";

	private const string EYE_GALLANT = "ME_FACE_BlendShape_FACE_EYE_Gallant";

	private const string EYE_DROOP = "ME_FACE_BlendShape_FACE_EYE_Droop";

	private const string EYE_BANK = "ME_FACE_BlendShape_FACE_EYE_Bank";

	private const string EYE_JITOME = "ME_FACE_BlendShape_FACE_EYE_Jitome_UP";

	private const string MOUTH_SMILE = "ME_FACE_BlendShape_FACE_MOUTH_Smile";

	private const string MOUTH_SMILE_OPEN = "ME_FACE_BlendShape_FACE_MOUTH_Smile_Open";

	private const string MOUTH_SULK = "ME_FACE_BlendShape_FACE_MOUTH_Sulk";

	private const string MOUTH_SMALL = "ME_FACE_BlendShape_FACE_MOUTH_Small";

	private const string MOUTH_WIDE = "ME_FACE_BlendShape_FACE_MOUTH_Wide";

	private const string BROW_ANGER = "ME_BROWS_BlendShape_BROWS_Anger";

	private const string BROW_TROUBLE = "ME_BROWS_BlendShape_BROWS_Trouble";

	private const string BROW_SURPRISE = "ME_BROWS_BlendShape_BROWS_Surprise";

	private const string BROW_FORM = "ME_BROWS_BlendShape_BROWS_Form";

	private const string IRIS_UP = "ME_EYE_BlendShape_EYE_Iris_Up";

	private const string IRIS_DOWN = "ME_EYE_BlendShape_EYE_Iris_Down";

	private const string IRIS_SMALL = "ME_EYE_BlendShape_EYE_Iris_Small";

	private const string IRIS_WIDE = "ME_EYE_BlendShape_EYE_Iris_Wide";

	// 注意：Targets 的静态字段初始化在本字段之后，不能在这里直接 BuildIndex()，
	// 否则类型初始化会先访问尚未赋值的 Targets，抛出 NullReferenceException。
	private static Dictionary<string, List<MmdFaceTarget>> ByMorph = new Dictionary<string, List<MmdFaceTarget>>(StringComparer.Ordinal);

	public static List<FaceMapPreset> Presets { get; private set; } = CreateDefaultPresets();

	public static string ActivePreset { get; private set; } = "默认";

	public static List<MmdFaceTarget> Targets { get; private set; } = Presets[0].Bindings;

	public static Dictionary<string, float> Gates { get; private set; } = Presets[0].Gates;

	public static string SumMode { get; private set; } = "Normalize";

	static MmdFaceMap()
	{
		// 等 Targets 等字段全部初始化完，再建立 morph → 映射索引。
		ByMorph = BuildIndex();
	}

	public static string SumModeLabel
	{
		get
		{
			if (!(SumMode == "Max"))
			{
				return "按比例";
			}
			return "取最大";
		}
	}

	private static List<MmdFaceTarget> CreateDefaults()
	{
		return new List<MmdFaceTarget>
		{
			new MmdFaceTarget("あ", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("あ２", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("い", "ME_FACE_BlendShape_FACE_LIPSYNC_I", 1f),
			new MmdFaceTarget("う", "ME_FACE_BlendShape_FACE_LIPSYNC_U", 1f),
			new MmdFaceTarget("え", "ME_FACE_BlendShape_FACE_LIPSYNC_E", 1f),
			new MmdFaceTarget("えー", "ME_FACE_BlendShape_FACE_LIPSYNC_E", 1f),
			new MmdFaceTarget("お", "ME_FACE_BlendShape_FACE_LIPSYNC_O", 1f),
			new MmdFaceTarget("ワ", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("大口", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("叫び", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("口角上げ", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("口角下げ", "ME_FACE_BlendShape_FACE_MOUTH_Sulk", 1f),
			new MmdFaceTarget("口横広げ", "ME_FACE_BlendShape_FACE_MOUTH_Wide", 1f),
			new MmdFaceTarget("にやり", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("にやり２", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("笑い", "ME_FACE_BlendShape_FACE_EYE_Smile", 1f),
			new MmdFaceTarget("笑い", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("笑い", "ME_BROWS_BlendShape_BROWS_Surprise", 1f),
			new MmdFaceTarget("大笑い", "ME_FACE_BlendShape_FACE_EYE_Smile", 1f),
			new MmdFaceTarget("大笑い", "ME_FACE_BlendShape_FACE_MOUTH_Smile_Open", 1f),
			new MmdFaceTarget("大笑い", "ME_BROWS_BlendShape_BROWS_Surprise", 1f),
			new MmdFaceTarget("にっこり", "ME_FACE_BlendShape_FACE_EYE_Smile", 0.8f),
			new MmdFaceTarget("にっこり", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("にこり", "ME_FACE_BlendShape_FACE_EYE_Smile", 0.8f),
			new MmdFaceTarget("にこり", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("にこり2", "ME_FACE_BlendShape_FACE_EYE_Smile", 0.8f),
			new MmdFaceTarget("にこり2", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 1f),
			new MmdFaceTarget("笑い目", "ME_FACE_BlendShape_FACE_EYE_Smile", 1f),
			new MmdFaceTarget("なごみ", "ME_FACE_BlendShape_FACE_EYE_Smile", 0.5f),
			new MmdFaceTarget("なごみ", "ME_FACE_BlendShape_FACE_MOUTH_Smile", 0.8f),
			new MmdFaceTarget("まばたき", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク", "ME_FACE_BlendShape_FACE_EYE_Close_L", 1f),
			new MmdFaceTarget("ウィンク左", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク左", "ME_FACE_BlendShape_FACE_EYE_Close_L", 1f),
			new MmdFaceTarget("ウィンク右", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク右", "ME_FACE_BlendShape_FACE_EYE_Close_R", 1f),
			new MmdFaceTarget("ウィンク２", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク２", "ME_FACE_BlendShape_FACE_EYE_Close_L", 1f),
			new MmdFaceTarget("ウィンク2", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク2", "ME_FACE_BlendShape_FACE_EYE_Close_L", 1f),
			new MmdFaceTarget("ウィンク２右", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク２右", "ME_FACE_BlendShape_FACE_EYE_Close_R", 1f),
			new MmdFaceTarget("ウィンク2右", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ウィンク2右", "ME_FACE_BlendShape_FACE_EYE_Close_R", 1f),
			new MmdFaceTarget("ｳｨﾝｸ", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ｳｨﾝｸ", "ME_FACE_BlendShape_FACE_EYE_Close_L", 1f),
			new MmdFaceTarget("ｳｨﾝｸ右", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ｳｨﾝｸ右", "ME_FACE_BlendShape_FACE_EYE_Close_R", 1f),
			new MmdFaceTarget("ｳｨﾝｸ２右", "ME_FACE_BlendShape_FACE_EYE_Close", 1f),
			new MmdFaceTarget("ｳｨﾝｸ２右", "ME_FACE_BlendShape_FACE_EYE_Close_R", 1f),
			new MmdFaceTarget("怒り", "ME_FACE_BlendShape_FACE_EYE_Gallant", 1f),
			new MmdFaceTarget("怒り", "ME_BROWS_BlendShape_BROWS_Anger", 1f),
			new MmdFaceTarget("怒る", "ME_FACE_BlendShape_FACE_EYE_Gallant", 1f),
			new MmdFaceTarget("怒る", "ME_BROWS_BlendShape_BROWS_Anger", 1f),
			new MmdFaceTarget("真面目", "ME_FACE_BlendShape_FACE_EYE_Gallant", 0.8f),
			new MmdFaceTarget("困る", "ME_FACE_BlendShape_FACE_EYE_Droop", 1f),
			new MmdFaceTarget("困る", "ME_BROWS_BlendShape_BROWS_Trouble", 1f),
			new MmdFaceTarget("悲しい", "ME_FACE_BlendShape_FACE_EYE_Droop", 1f),
			new MmdFaceTarget("悲しい", "ME_BROWS_BlendShape_BROWS_Trouble", 1f),
			new MmdFaceTarget("びっくり", "ME_FACE_BlendShape_FACE_EYE_Bank", 1f),
			new MmdFaceTarget("びっくり", "ME_FACE_BlendShape_FACE_MOUTH_Small", 1f),
			new MmdFaceTarget("びっくり", "ME_BROWS_BlendShape_BROWS_Form", 1f),
			new MmdFaceTarget("じと目", "ME_FACE_BlendShape_FACE_EYE_Jitome_UP", 1f),
			new MmdFaceTarget("上", "ME_EYE_BlendShape_EYE_Iris_Up", 1f),
			new MmdFaceTarget("上右", "ME_EYE_BlendShape_EYE_Iris_Up", 1f),
			new MmdFaceTarget("上左", "ME_EYE_BlendShape_EYE_Iris_Up", 1f),
			new MmdFaceTarget("下", "ME_EYE_BlendShape_EYE_Iris_Down", 1f),
			new MmdFaceTarget("下右", "ME_EYE_BlendShape_EYE_Iris_Down", 1f),
			new MmdFaceTarget("下左", "ME_EYE_BlendShape_EYE_Iris_Down", 1f),
			new MmdFaceTarget("瞳小", "ME_EYE_BlendShape_EYE_Iris_Small", 1f),
			new MmdFaceTarget("瞳大", "ME_EYE_BlendShape_EYE_Iris_Wide", 1f),
			new MmdFaceTarget("照れ", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("涙", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("青ざめ", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("はちゅ目", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("見開き", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("怒り口", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f),
			new MmdFaceTarget("眉太", "ME_FACE_BlendShape_FACE_LIPSYNC_A", 1f)
		};
	}

	public static string SanitizeSumMode(string mode)
	{
		if (!(mode == "Max"))
		{
			return "Normalize";
		}
		return "Max";
	}

	public static void SetSumMode(string mode)
	{
		SumMode = SanitizeSumMode(mode);
	}

	public static float GetGateRatio(string blendShape)
	{
		if (string.IsNullOrEmpty(blendShape) || Gates == null)
		{
			return 1f;
		}
		string key = FaceShapeMeta.GroupKey(blendShape);
		if (Gates.TryGetValue(key, out var value))
		{
			return MathF.Min(1f, MathF.Max(0f, value));
		}
		return 1f;
	}

	public static float GetGroupGateRatio(string groupKey)
	{
		if (string.IsNullOrEmpty(groupKey) || Gates == null)
		{
			return 1f;
		}
		if (Gates.TryGetValue(groupKey, out var value))
		{
			return MathF.Min(1f, MathF.Max(0f, value));
		}
		return 1f;
	}

	public static float GetGate(string blendShape)
	{
		return GetGateRatio(blendShape) * 100f;
	}

	public static bool HasCustomGate(string blendShape)
	{
		if (!string.IsNullOrEmpty(blendShape) && Gates != null)
		{
			return Gates.ContainsKey(FaceShapeMeta.GroupKey(blendShape));
		}
		return false;
	}

	public static string GateGroupKey(string blendShape)
	{
		return FaceShapeMeta.GroupKey(blendShape);
	}

	public static void SetGateRatio(string blendShape, float value)
	{
		if (!string.IsNullOrEmpty(blendShape))
		{
			if (Gates == null)
			{
				Gates = new Dictionary<string, float>(StringComparer.Ordinal);
			}
			string key = FaceShapeMeta.GroupKey(blendShape);
			value = MathF.Min(1f, MathF.Max(0f, value));
			if (value >= 0.99995f)
			{
				Gates.Remove(key);
			}
			else
			{
				Gates[key] = value;
			}
		}
	}

	public static float Accumulate(float current, float contribution)
	{
		if (!(SumMode == "Max"))
		{
			return current + contribution;
		}
		return MathF.Max(current, contribution);
	}

	public static void ResetGates()
	{
		if (Gates != null)
		{
			Gates.Clear();
		}
	}

	private static List<FaceMapPreset> CreateDefaultPresets()
	{
		return new List<FaceMapPreset>
		{
			new FaceMapPreset
			{
				Name = "默认",
				Bindings = CreateDefaults()
			}
		};
	}

	private static void SyncActivePreset()
	{
		for (int i = 0; i < Presets.Count; i++)
		{
			if (Presets[i].Name == ActivePreset)
			{
				Presets[i].Bindings = Targets;
				Presets[i].Gates = Gates;
				Presets[i].SumMode = SumMode;
				break;
			}
		}
	}

	public static bool SwitchPreset(string name)
	{
		for (int i = 0; i < Presets.Count; i++)
		{
			if (Presets[i].Name == name)
			{
				if (Presets[i].Bindings == null)
				{
					Presets[i].Bindings = new List<MmdFaceTarget>();
				}
				if (Presets[i].Gates == null)
				{
					Presets[i].Gates = new Dictionary<string, float>(StringComparer.Ordinal);
				}
				ActivePreset = name;
				Targets = Presets[i].Bindings;
				Gates = Presets[i].Gates;
				SumMode = SanitizeSumMode(Presets[i].SumMode);
				Reindex();
				return true;
			}
		}
		return false;
	}

	public static string AddPreset(string baseName)
	{
		string text = baseName;
		int num = 2;
		while (FindPreset(text) != null)
		{
			text = baseName + num;
			num++;
		}
		FaceMapPreset faceMapPreset = new FaceMapPreset
		{
			Name = text,
			Bindings = new List<MmdFaceTarget>(),
			SumMode = SumMode
		};
		foreach (MmdFaceTarget target in Targets)
		{
			faceMapPreset.Bindings.Add(new MmdFaceTarget(target.Morph, target.BlendShape, target.DefaultScale)
			{
				Scale = target.Scale
			});
		}
		if (Gates != null)
		{
			foreach (KeyValuePair<string, float> gate in Gates)
			{
				faceMapPreset.Gates[gate.Key] = gate.Value;
			}
		}
		Presets.Add(faceMapPreset);
		ActivePreset = text;
		Targets = faceMapPreset.Bindings;
		Gates = faceMapPreset.Gates;
		SumMode = faceMapPreset.SumMode;
		Reindex();
		return text;
	}

	public static bool DeletePreset(string name)
	{
		if (Presets.Count <= 1)
		{
			return false;
		}
		FaceMapPreset faceMapPreset = FindPreset(name);
		if (faceMapPreset == null)
		{
			return false;
		}
		Presets.Remove(faceMapPreset);
		if (ActivePreset == name)
		{
			if (Presets[0].Gates == null)
			{
				Presets[0].Gates = new Dictionary<string, float>(StringComparer.Ordinal);
			}
			ActivePreset = Presets[0].Name;
			Targets = Presets[0].Bindings;
			Gates = Presets[0].Gates;
			SumMode = SanitizeSumMode(Presets[0].SumMode);
			Reindex();
		}
		return true;
	}

	private static FaceMapPreset FindPreset(string name)
	{
		for (int i = 0; i < Presets.Count; i++)
		{
			if (Presets[i].Name == name)
			{
				return Presets[i];
			}
		}
		return null;
	}

	private static Dictionary<string, List<MmdFaceTarget>> BuildIndex()
	{
		Dictionary<string, List<MmdFaceTarget>> dictionary = new Dictionary<string, List<MmdFaceTarget>>(StringComparer.Ordinal);
		foreach (MmdFaceTarget target in Targets)
		{
			if (!string.IsNullOrEmpty(target.Morph))
			{
				if (!dictionary.TryGetValue(target.Morph, out var value))
				{
					value = new List<MmdFaceTarget>();
					dictionary[target.Morph] = value;
				}
				value.Add(target);
			}
		}
		return dictionary;
	}

	private static void Reindex()
	{
		ByMorph = BuildIndex();
	}

	public static void AddBinding(string morph, string blendShape, float scale)
	{
		if (!string.IsNullOrEmpty(morph) && !string.IsNullOrEmpty(blendShape))
		{
			Targets.Add(new MmdFaceTarget(morph.Trim(), blendShape, MathF.Min(10f, MathF.Max(0f, scale))));
			Reindex();
		}
	}

	public static void RemoveBindingAt(int index)
	{
		if (index >= 0 && index < Targets.Count)
		{
			Targets.RemoveAt(index);
			Reindex();
		}
	}

	public static List<string> GetMorphNames()
	{
		List<string> list = new List<string>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (MmdFaceTarget target in Targets)
		{
			if (!string.IsNullOrEmpty(target.Morph) && hashSet.Add(target.Morph))
			{
				list.Add(target.Morph);
			}
		}
		return list;
	}

	public static int CountForMorph(string morph)
	{
		int num = 0;
		foreach (MmdFaceTarget target in Targets)
		{
			if (target.Morph == morph)
			{
				num++;
			}
		}
		return num;
	}

	public static void RemoveMorph(string morph)
	{
		Targets.RemoveAll((MmdFaceTarget t) => t.Morph == morph);
		Reindex();
	}

	public static void ResetScales()
	{
		foreach (MmdFaceTarget target in Targets)
		{
			target.Scale = target.DefaultScale;
		}
	}

	public static void ResetToDefaults()
	{
		Targets = CreateDefaults();
		if (Gates == null)
		{
			Gates = new Dictionary<string, float>(StringComparer.Ordinal);
		}
		else
		{
			Gates.Clear();
		}
		SumMode = "Normalize";
		SyncActivePreset();
		Reindex();
	}

	public static bool LoadMap(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return false;
			}
			FaceMapFile faceMapFile = JsonSerializer.Deserialize<FaceMapFile>(File.ReadAllText(path));
			if (faceMapFile == null)
			{
				return false;
			}
			List<FaceMapPreset> list = new List<FaceMapPreset>();
			if (faceMapFile.Presets != null && faceMapFile.Presets.Count > 0)
			{
				foreach (FaceMapPreset preset in faceMapFile.Presets)
				{
					if (preset != null && !string.IsNullOrEmpty(preset.Name))
					{
						preset.Bindings = SanitizeBindings(preset.Bindings);
						preset.Gates = SanitizeGates(preset.Gates);
						preset.SumMode = SanitizeSumMode(preset.SumMode);
						list.Add(preset);
					}
				}
			}
			else if (faceMapFile.Bindings != null)
			{
				list.Add(new FaceMapPreset
				{
					Name = "默认",
					Bindings = SanitizeBindings(faceMapFile.Bindings)
				});
			}
			if (list.Count == 0)
			{
				return false;
			}
			Presets = list;
			string text = ((faceMapFile.Active != null && FindPreset(faceMapFile.Active) != null) ? faceMapFile.Active : list[0].Name);
			FaceMapPreset faceMapPreset = FindPreset(text);
			ActivePreset = text;
			Targets = faceMapPreset.Bindings;
			Gates = faceMapPreset.Gates;
			SumMode = SanitizeSumMode(faceMapPreset.SumMode);
			Reindex();
			return true;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private static Dictionary<string, float> SanitizeGates(Dictionary<string, float> source)
	{
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		if (source == null)
		{
			return dictionary;
		}
		foreach (KeyValuePair<string, float> item in source)
		{
			if (string.IsNullOrEmpty(item.Key))
			{
				continue;
			}
			string text = item.Key;
			if (text.StartsWith("ME_", StringComparison.Ordinal))
			{
				text = FaceShapeMeta.GroupKey(text);
			}
			else if (!FaceShapeMeta.IsValidGroupKey(text))
			{
				continue;
			}
			float num = MathF.Min(1f, MathF.Max(0f, item.Value));
			if (num < 0.99995f)
			{
				if (dictionary.TryGetValue(text, out var value))
				{
					num = MathF.Min(value, num);
				}
				dictionary[text] = num;
			}
		}
		return dictionary;
	}

	private static List<MmdFaceTarget> SanitizeBindings(List<MmdFaceTarget> source)
	{
		List<MmdFaceTarget> list = new List<MmdFaceTarget>();
		if (source == null)
		{
			return list;
		}
		foreach (MmdFaceTarget item in source)
		{
			if (item != null && !string.IsNullOrEmpty(item.Morph) && !string.IsNullOrEmpty(item.BlendShape))
			{
				item.Morph = item.Morph.Trim();
				if (item.DefaultScale <= 0f)
				{
					item.DefaultScale = item.Scale;
				}
				item.Scale = MathF.Min(10f, MathF.Max(0f, item.Scale));
				list.Add(item);
			}
		}
		return list;
	}

	public static void SaveMap(string path)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			SyncActivePreset();
			FaceMapFile value = new FaceMapFile
			{
				Active = ActivePreset,
				Presets = Presets
			};
			File.WriteAllText(path, JsonSerializer.Serialize(value, new JsonSerializerOptions
			{
				WriteIndented = true,
				Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
			}));
		}
		catch (Exception)
		{
		}
	}

	public static void LoadScales(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return;
			}
			Dictionary<string, float> dictionary = JsonSerializer.Deserialize<Dictionary<string, float>>(File.ReadAllText(path));
			if (dictionary == null)
			{
				return;
			}
			foreach (MmdFaceTarget target in Targets)
			{
				if (dictionary.TryGetValue(target.Morph + "|" + target.BlendShape, out var value))
				{
					target.Scale = MathF.Min(10f, MathF.Max(0f, value));
				}
			}
		}
		catch (Exception)
		{
		}
	}

	public static Dictionary<string, float> Build(Dictionary<string, float> morphs)
	{
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		if (morphs == null || morphs.Count == 0)
		{
			return dictionary;
		}
		Dictionary<string, float> dictionary2 = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> morph in morphs)
		{
			float value = morph.Value;
			if (value <= 0.0001f || !ByMorph.TryGetValue(morph.Key, out var value2))
			{
				continue;
			}
			for (int i = 0; i < value2.Count; i++)
			{
				MmdFaceTarget mmdFaceTarget = value2[i];
				float num = value * mmdFaceTarget.Scale * 100f;
				if (dictionary2.TryGetValue(mmdFaceTarget.BlendShape, out var value3))
				{
					dictionary2[mmdFaceTarget.BlendShape] = Accumulate(value3, num);
				}
				else
				{
					dictionary2[mmdFaceTarget.BlendShape] = num;
				}
			}
		}
		foreach (KeyValuePair<string, float> item in dictionary2)
		{
			if (item.Value > 0.05f)
			{
				dictionary[item.Key] = item.Value;
			}
		}
		return dictionary;
	}

	public static string FormatScale(float scale)
	{
		return scale.ToString("0.00", CultureInfo.InvariantCulture);
	}

	public static string FormatGate(float gate)
	{
		return gate.ToString("0.00", CultureInfo.InvariantCulture);
	}

	public static bool TryParseScale(string text, out float scale)
	{
		scale = 0f;
		if (string.IsNullOrEmpty(text))
		{
			return false;
		}
		return float.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out scale);
	}
}
}
