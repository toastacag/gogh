using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace AvatarPoseEditor.MMDLoader
{

/// <summary>一条 MMD morph → Gogh blendshape 的映射（运行时可在面板增删改、Scale 可调）。</summary>
public sealed class MmdFaceTarget
{
	public string Morph { get; set; }

	public string BlendShape { get; set; }

	public float DefaultScale { get; set; }

	public float Scale { get; set; }

	public MmdFaceTarget()
	{
	}

	public MmdFaceTarget(string morph, string blendShape, float scale)
	{
		Morph = morph;
		BlendShape = blendShape;
		DefaultScale = scale;
		Scale = scale;
	}
}

public sealed class FaceMapPreset
{
	public string Name { get; set; }

	public List<MmdFaceTarget> Bindings { get; set; } = new List<MmdFaceTarget>();

	/// <summary>Gogh 形变 → 输出门禁比例（0~1，1.0 = 游戏内默认上限 100）。空/缺省即 1.0。</summary>
	public Dictionary<string, float> Gates { get; set; } = new Dictionary<string, float>(StringComparer.Ordinal);

	/// <summary>多条 MMD morph 叠加到同一 Gogh 形变时的合并方式：Normalize（按比例叠加，默认）或 Max（谁大用谁）。</summary>
	public string SumMode { get; set; } = "Normalize";
}

public sealed class FaceMapFile
{
	public string Active { get; set; }

	public List<FaceMapPreset> Presets { get; set; }

	[System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
	public List<MmdFaceTarget> Bindings { get; set; }
}

/// <summary>
/// MMD VMD 表情（モーフ）→ Gogh blendshape 直映射（数据驱动）。
/// 默认映射保存在内置表；调试面板/JSON（face_map.json）可任意增删：
///   VMD morph 名 → 任意 Gogh blendshape（全部 111 个逻辑形变之一） + 倍率。
/// 输出交给 PoseEditor 的直控驱动（禁用 AvatarBlendShapeProxy，直接写 SkinnedMeshRenderer 权重）。
/// </summary>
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

	private static List<MmdFaceTarget> CreateDefaults()
	{
		return new List<MmdFaceTarget>
		{
			// ===== 口型 =====
			new MmdFaceTarget("あ", LIP_A, 1f),
			new MmdFaceTarget("あ２", LIP_A, 1f),
			new MmdFaceTarget("い", LIP_I, 1f),
			new MmdFaceTarget("う", LIP_U, 1f),
			new MmdFaceTarget("え", LIP_E, 1f),
			new MmdFaceTarget("えー", LIP_E, 1f),
			new MmdFaceTarget("お", LIP_O, 1f),
			new MmdFaceTarget("ワ", LIP_A, 1f),
			new MmdFaceTarget("大口", LIP_A, 1f),
			new MmdFaceTarget("叫び", LIP_A, 1f),
			// ===== 嘴型 =====
			new MmdFaceTarget("口角上げ", MOUTH_SMILE, 1f),
			new MmdFaceTarget("口角下げ", MOUTH_SULK, 1f),
			new MmdFaceTarget("口横広げ", MOUTH_WIDE, 1f),
			new MmdFaceTarget("にやり", MOUTH_SMILE, 1f),
			new MmdFaceTarget("にやり２", MOUTH_SMILE, 1f),
			// ===== 笑 =====
			new MmdFaceTarget("笑い", EYE_SMILE, 1f),
			new MmdFaceTarget("笑い", MOUTH_SMILE, 1f),
			new MmdFaceTarget("笑い", BROW_SURPRISE, 1f),
			new MmdFaceTarget("大笑い", EYE_SMILE, 1f),
			new MmdFaceTarget("大笑い", MOUTH_SMILE_OPEN, 1f),
			new MmdFaceTarget("大笑い", BROW_SURPRISE, 1f),
			new MmdFaceTarget("にっこり", EYE_SMILE, 0.8f),
			new MmdFaceTarget("にっこり", MOUTH_SMILE, 1f),
			new MmdFaceTarget("にこり", EYE_SMILE, 0.8f),
			new MmdFaceTarget("にこり", MOUTH_SMILE, 1f),
			new MmdFaceTarget("にこり2", EYE_SMILE, 0.8f),
			new MmdFaceTarget("にこり2", MOUTH_SMILE, 1f),
			new MmdFaceTarget("笑い目", EYE_SMILE, 1f),
			new MmdFaceTarget("なごみ", EYE_SMILE, 0.5f),
			new MmdFaceTarget("なごみ", MOUTH_SMILE, 0.8f),
			// ===== 眨眼 / 单眼 =====
			new MmdFaceTarget("まばたき", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク", EYE_CLOSE_L, 1f),
			new MmdFaceTarget("ウィンク左", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク左", EYE_CLOSE_L, 1f),
			new MmdFaceTarget("ウィンク右", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク右", EYE_CLOSE_R, 1f),
			new MmdFaceTarget("ウィンク２", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク２", EYE_CLOSE_L, 1f),
			new MmdFaceTarget("ウィンク2", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク2", EYE_CLOSE_L, 1f),
			new MmdFaceTarget("ウィンク２右", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク２右", EYE_CLOSE_R, 1f),
			new MmdFaceTarget("ウィンク2右", EYE_CLOSE, 1f),
			new MmdFaceTarget("ウィンク2右", EYE_CLOSE_R, 1f),
			new MmdFaceTarget("ｳｨﾝｸ", EYE_CLOSE, 1f),
			new MmdFaceTarget("ｳｨﾝｸ", EYE_CLOSE_L, 1f),
			new MmdFaceTarget("ｳｨﾝｸ右", EYE_CLOSE, 1f),
			new MmdFaceTarget("ｳｨﾝｸ右", EYE_CLOSE_R, 1f),
			new MmdFaceTarget("ｳｨﾝｸ２右", EYE_CLOSE, 1f),
			new MmdFaceTarget("ｳｨﾝｸ２右", EYE_CLOSE_R, 1f),
			// ===== 表情 =====
			new MmdFaceTarget("怒り", EYE_GALLANT, 1f),
			new MmdFaceTarget("怒り", BROW_ANGER, 1f),
			new MmdFaceTarget("怒る", EYE_GALLANT, 1f),
			new MmdFaceTarget("怒る", BROW_ANGER, 1f),
			new MmdFaceTarget("真面目", EYE_GALLANT, 0.8f),
			new MmdFaceTarget("困る", EYE_DROOP, 1f),
			new MmdFaceTarget("困る", BROW_TROUBLE, 1f),
			new MmdFaceTarget("悲しい", EYE_DROOP, 1f),
			new MmdFaceTarget("悲しい", BROW_TROUBLE, 1f),
			new MmdFaceTarget("びっくり", EYE_BANK, 1f),
			new MmdFaceTarget("びっくり", MOUTH_SMALL, 1f),
			new MmdFaceTarget("びっくり", BROW_FORM, 1f),
			new MmdFaceTarget("じと目", EYE_JITOME, 1f),
			// ===== 视线 / 瞳孔 =====
			new MmdFaceTarget("上", IRIS_UP, 1f),
			new MmdFaceTarget("上右", IRIS_UP, 1f),
			new MmdFaceTarget("上左", IRIS_UP, 1f),
			new MmdFaceTarget("下", IRIS_DOWN, 1f),
			new MmdFaceTarget("下右", IRIS_DOWN, 1f),
			new MmdFaceTarget("下左", IRIS_DOWN, 1f),
			new MmdFaceTarget("瞳小", IRIS_SMALL, 1f),
			new MmdFaceTarget("瞳大", IRIS_WIDE, 1f),
			// ===== 待调节占位（先统一映射到口A） =====
			new MmdFaceTarget("照れ", LIP_A, 1f),
			new MmdFaceTarget("涙", LIP_A, 1f),
			new MmdFaceTarget("青ざめ", LIP_A, 1f),
			new MmdFaceTarget("はちゅ目", LIP_A, 1f),
			new MmdFaceTarget("見開き", LIP_A, 1f),
			new MmdFaceTarget("怒り口", LIP_A, 1f),
			new MmdFaceTarget("眉太", LIP_A, 1f)
		};
	}

	public static List<FaceMapPreset> Presets { get; private set; } = CreateDefaultPresets();

	public static string ActivePreset { get; private set; } = "默认";

	public static List<MmdFaceTarget> Targets { get; private set; } = Presets[0].Bindings;

	/// <summary>当前预设的输出门禁（部位 Group 键，如 EYE/MOUTH → 比例 0~1，1.0 表示上限 100）。</summary>
	public static Dictionary<string, float> Gates { get; private set; } = Presets[0].Gates;

	/// <summary>当前预设的叠加模式：Normalize（按比例叠加）/ Max（取最大）。</summary>
	public static string SumMode { get; private set; } = "Normalize";

	public static string SumModeLabel => (SumMode == "Max") ? "取最大" : "按比例";

	private static Dictionary<string, List<MmdFaceTarget>> ByMorph = BuildIndex();

	public static string SanitizeSumMode(string mode)
	{
		return (mode == "Max") ? "Max" : "Normalize";
	}

	public static void SetSumMode(string mode)
	{
		SumMode = SanitizeSumMode(mode);
	}

	/// <summary>取某个 Gogh 形变所在位置（Group）的门禁比例。空/缺省为 1.0。</summary>
	public static float GetGateRatio(string blendShape)
	{
		if (string.IsNullOrEmpty(blendShape) || Gates == null)
		{
			return 1f;
		}
		string groupKey = FaceShapeMeta.GroupKey(blendShape);
		if (Gates.TryGetValue(groupKey, out var value))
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

	/// <summary>门禁换算成实际输出的 blendshape 权重上限（0~100）。空值为 100。</summary>
	public static float GetGate(string blendShape)
	{
		return GetGateRatio(blendShape) * 100f;
	}

	public static bool HasCustomGate(string blendShape)
	{
		return !string.IsNullOrEmpty(blendShape) && Gates != null && Gates.ContainsKey(FaceShapeMeta.GroupKey(blendShape));
	}

	public static string GateGroupKey(string blendShape)
	{
		return FaceShapeMeta.GroupKey(blendShape);
	}

	/// <summary>设置某个 Gogh 形变所在位置（Group）的门禁比例（0~1；1.0 等于默认上限，会从表里移除）。</summary>
	public static void SetGateRatio(string blendShape, float value)
	{
		if (string.IsNullOrEmpty(blendShape))
		{
			return;
		}
		if (Gates == null)
		{
			Gates = new Dictionary<string, float>(StringComparer.Ordinal);
		}
		string groupKey = FaceShapeMeta.GroupKey(blendShape);
		value = MathF.Min(1f, MathF.Max(0f, value));
		if (value >= 0.99995f)
		{
			Gates.Remove(groupKey);
		}
		else
		{
			Gates[groupKey] = value;
		}
	}

	public static float Accumulate(float current, float contribution)
	{
		return (SumMode == "Max") ? MathF.Max(current, contribution) : (current + contribution);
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
				return;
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
			if (string.IsNullOrEmpty(target.Morph))
			{
				continue;
			}
			if (!dictionary.TryGetValue(target.Morph, out var value))
			{
				value = new List<MmdFaceTarget>();
				dictionary[target.Morph] = value;
			}
			value.Add(target);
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
			string text = (faceMapFile.Active != null && FindPreset(faceMapFile.Active) != null) ? faceMapFile.Active : list[0].Name;
			FaceMapPreset active = FindPreset(text);
			ActivePreset = text;
			Targets = active.Bindings;
			Gates = active.Gates;
			SumMode = SanitizeSumMode(active.SumMode);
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
			if (!string.IsNullOrEmpty(item.Key))
			{
				string key = item.Key;
				if (key.StartsWith("ME_", StringComparison.Ordinal))
				{
					key = FaceShapeMeta.GroupKey(key);
				}
				else if (!FaceShapeMeta.IsValidGroupKey(key))
				{
					continue;
				}
				float num = MathF.Min(1f, MathF.Max(0f, item.Value));
				if (num < 0.99995f)
				{
					if (dictionary.TryGetValue(key, out var existing))
					{
						num = MathF.Min(existing, num);
					}
					dictionary[key] = num;
				}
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
		foreach (MmdFaceTarget binding in source)
		{
			if (binding != null && !string.IsNullOrEmpty(binding.Morph) && !string.IsNullOrEmpty(binding.BlendShape))
			{
				binding.Morph = binding.Morph.Trim();
				if (binding.DefaultScale <= 0f)
				{
					binding.DefaultScale = binding.Scale;
				}
				binding.Scale = MathF.Min(10f, MathF.Max(0f, binding.Scale));
				list.Add(binding);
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
			FaceMapFile faceMapFile = new FaceMapFile
			{
				Active = ActivePreset,
				Presets = Presets
			};
			File.WriteAllText(path, JsonSerializer.Serialize(faceMapFile, new JsonSerializerOptions
			{
				WriteIndented = true,
				Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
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
		Dictionary<string, float> result = new Dictionary<string, float>(StringComparer.Ordinal);
		if (morphs == null || morphs.Count == 0)
		{
			return result;
		}
		Dictionary<string, float> accumulator = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> morph in morphs)
		{
			float value = morph.Value;
			if (value <= 0.0001f)
			{
				continue;
			}
			if (!ByMorph.TryGetValue(morph.Key, out var value2))
			{
				continue;
			}
			for (int i = 0; i < value2.Count; i++)
			{
				MmdFaceTarget mmdFaceTarget = value2[i];
				float num = value * mmdFaceTarget.Scale * 100f;
				if (accumulator.TryGetValue(mmdFaceTarget.BlendShape, out var current))
				{
					accumulator[mmdFaceTarget.BlendShape] = Accumulate(current, num);
				}
				else
				{
					accumulator[mmdFaceTarget.BlendShape] = num;
				}
			}
		}
		foreach (KeyValuePair<string, float> item in accumulator)
		{
			if (item.Value > 0.05f)
			{
				result[item.Key] = item.Value;
			}
		}
		return result;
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
		string text2 = text.Trim().Replace(',', '.');
		return float.TryParse(text2, NumberStyles.Float, CultureInfo.InvariantCulture, out scale);
	}
}
}
