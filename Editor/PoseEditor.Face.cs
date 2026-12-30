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
private GameObject _facePanel;
private static readonly Dictionary<string, string> FaceShortNames = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_A", "口A" },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_I", "口I" },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_U", "口U" },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_E", "口E" },
		{ "ME_FACE_BlendShape_FACE_LIPSYNC_O", "口O" },
		{ "ME_FACE_BlendShape_FACE_EYE_Close", "闭眼" },
		{ "ME_FACE_BlendShape_FACE_EYE_Close_L", "左闭" },
		{ "ME_FACE_BlendShape_FACE_EYE_Close_R", "右闭" },
		{ "ME_FACE_BlendShape_FACE_EYE_Smile", "眼笑" },
		{ "ME_FACE_BlendShape_FACE_EYE_Gallant", "眼凛" },
		{ "ME_FACE_BlendShape_FACE_EYE_Droop", "眼垂" },
		{ "ME_FACE_BlendShape_FACE_EYE_Bank", "睁大" },
		{ "ME_FACE_BlendShape_FACE_EYE_Jitome_UP", "半眯" },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Smile", "嘴笑" },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Smile_Open", "张嘴笑" },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Sulk", "へ字" },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Small", "嘴小" },
		{ "ME_FACE_BlendShape_FACE_MOUTH_Wide", "嘴宽" },
		{ "ME_BROWS_BlendShape_BROWS_Anger", "眉怒" },
		{ "ME_BROWS_BlendShape_BROWS_Trouble", "眉困" },
		{ "ME_BROWS_BlendShape_BROWS_Surprise", "眉惊" },
		{ "ME_BROWS_BlendShape_BROWS_Form", "眉形" },
		{ "ME_EYE_BlendShape_EYE_Iris_Up", "瞳上" },
		{ "ME_EYE_BlendShape_EYE_Iris_Down", "瞳下" },
		{ "ME_EYE_BlendShape_EYE_Iris_Small", "瞳小" },
		{ "ME_EYE_BlendShape_EYE_Iris_Wide", "瞳大" }
	};
private TextMeshProUGUI _facePageLabel;
private TextMeshProUGUI _faceCatLabel;
private int _facePage;
private const int FaceRowsPerPage = 9;
private readonly TextMeshProUGUI[] _faceRowLabels = new TextMeshProUGUI[FaceRowsPerPage];
private readonly InputField[] _faceRowInputs = new InputField[FaceRowsPerPage];
private readonly TextMeshProUGUI[] _faceRowPreviewLabels = new TextMeshProUGUI[FaceRowsPerPage];
private static List<string> _manualShapeList;
private static List<string> _manualLabelList;
private static readonly string[] FaceManualShapes = new string[36]
	{
		"ME_FACE_BlendShape_FACE_LIPSYNC_A",
		"ME_FACE_BlendShape_FACE_LIPSYNC_I",
		"ME_FACE_BlendShape_FACE_LIPSYNC_U",
		"ME_FACE_BlendShape_FACE_LIPSYNC_E",
		"ME_FACE_BlendShape_FACE_LIPSYNC_O",
		"ME_FACE_BlendShape_FACE_MOUTH_Smile",
		"ME_FACE_BlendShape_FACE_MOUTH_Smile_Open",
		"ME_FACE_BlendShape_FACE_MOUTH_Sulk",
		"ME_FACE_BlendShape_FACE_MOUTH_Neko",
		"ME_FACE_BlendShape_FACE_MOUTH_Small",
		"ME_FACE_BlendShape_FACE_MOUTH_Wide",
		"ME_FACE_BlendShape_FACE_MOUTH_Up",
		"ME_FACE_BlendShape_FACE_MOUTH_Down",
		"ME_FACE_BlendShape_FACE_MOUTH_Awawa",
		"ME_FACE_BlendShape_FACE_MOUTH_Gununu",
		"ME_FACE_BlendShape_FACE_EYE_Close",
		"ME_FACE_BlendShape_FACE_EYE_Close_L",
		"ME_FACE_BlendShape_FACE_EYE_Close_R",
		"ME_FACE_BlendShape_FACE_EYE_Smile",
		"ME_FACE_BlendShape_FACE_EYE_Gallant",
		"ME_FACE_BlendShape_FACE_EYE_Droop",
		"ME_FACE_BlendShape_FACE_EYE_Bank",
		"ME_FACE_BlendShape_FACE_EYE_Jitome_UP",
		"ME_FACE_BlendShape_FACE_EYE_Cool",
		"ME_FACE_BlendShape_FACE_EYE_Sleepy",
		"ME_FACE_BlendShape_FACE_EYE_Large",
		"ME_FACE_BlendShape_FACE_EYE_Small",
		"ME_BROWS_BlendShape_BROWS_Anger",
		"ME_BROWS_BlendShape_BROWS_Trouble",
		"ME_BROWS_BlendShape_BROWS_Surprise",
		"ME_BROWS_BlendShape_BROWS_Up",
		"ME_BROWS_BlendShape_BROWS_Down",
		"ME_EYE_BlendShape_EYE_Iris_Up",
		"ME_EYE_BlendShape_EYE_Iris_Down",
		"ME_EYE_BlendShape_EYE_Iris_Small",
		"ME_EYE_BlendShape_EYE_Iris_Wide"
	};
private static readonly string[] FaceManualLabels = new string[36]
	{
		"口 あ (A)",
		"口 い (I)",
		"口 う (U)",
		"口 え (E)",
		"口 お (O)",
		"嘴 微笑",
		"嘴 张嘴笑",
		"嘴 へ字",
		"嘴 猫ω",
		"嘴 小",
		"嘴 宽",
		"嘴 上",
		"嘴 下",
		"嘴 慌张",
		"嘴 咬牙",
		"眼 闭",
		"眼 左闭",
		"眼 右闭",
		"眼 笑",
		"眼 凛",
		"眼 垂",
		"眼 睁大",
		"眼 半眯",
		"眼 冷",
		"眼 困",
		"眼 大",
		"眼 小",
		"眉 怒",
		"眉 困",
		"眉 惊",
		"眉 上",
		"眉 下",
		"瞳 上",
		"瞳 下",
		"瞳 小",
		"瞳 大"
	};
private static string ShortShapeLabel(string fullName)
	{
		if (FaceShortNames.TryGetValue(fullName, out var value))
		{
			return value;
		}
		int num = fullName.LastIndexOf("BlendShape_", StringComparison.Ordinal);
		if (num >= 0)
		{
			return fullName.Substring(num + 11);
		}
		return fullName;
	}
private static List<string> _faceCategoryNames;
private static Dictionary<string, List<string>> _faceCategoryShapes;
private static int _faceCategoryIndex;
private static string ClassifyFaceShape(string name)
	{
		if (name.IndexOf("FACE_LIPSYNC", StringComparison.Ordinal) >= 0)
		{
			return "口型 LIPSYNC";
		}
		if (name.IndexOf("FACE_MOUTH", StringComparison.Ordinal) >= 0)
		{
			return "嘴型 MOUTH";
		}
		if (name.IndexOf("FACE_EYE", StringComparison.Ordinal) >= 0 || name.IndexOf("EYE_EYE_", StringComparison.Ordinal) >= 0)
		{
			return "眼型 EYE";
		}
		if (name.IndexOf("BROWS_", StringComparison.Ordinal) >= 0)
		{
			return "眉 BROWS";
		}
		if (name.IndexOf("Eyelash", StringComparison.Ordinal) >= 0 || name.IndexOf("EyeHighlight", StringComparison.Ordinal) >= 0)
		{
			return "睫毛/高光 LASH";
		}
		if (name.IndexOf("Iris", StringComparison.Ordinal) >= 0 || name.IndexOf("Pupil", StringComparison.Ordinal) >= 0)
		{
			return "虹膜/瞳孔 IRIS";
		}
		if (name.IndexOf("TOOTH", StringComparison.Ordinal) >= 0)
		{
			return "牙 TOOTH";
		}
		if (name.IndexOf("BEARD", StringComparison.Ordinal) >= 0)
		{
			return "胡须 BEARD";
		}
		if (name.IndexOf("BODY", StringComparison.Ordinal) >= 0)
		{
			return "体型 BODY";
		}
		if (name.IndexOf("CHEEK", StringComparison.Ordinal) >= 0)
		{
			return "腮红 CHEEK";
		}
		return "其他 OTHERS";
	}
private static void EnsureFaceCategories()
	{
		if (_faceCategoryNames != null)
		{
			return;
		}
		_faceCategoryNames = new List<string>();
		_faceCategoryShapes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
		List<string> list = new List<string>();
		for (int i = 0; i < FaceManualShapes.Length; i++)
		{
			if (FaceShapeMeta.Table.ContainsKey(FaceManualShapes[i]))
			{
				list.Add(FaceManualShapes[i]);
			}
		}
		_faceCategoryNames.Add("常用");
		_faceCategoryShapes["常用"] = list;
		string[] array = new string[11]
		{
			"口型 LIPSYNC", "嘴型 MOUTH", "眼型 EYE", "眉 BROWS", "虹膜/瞳孔 IRIS", "睫毛/高光 LASH",
			"牙 TOOTH", "胡须 BEARD", "体型 BODY", "腮红 CHEEK", "其他 OTHERS"
		};
		for (int j = 0; j < array.Length; j++)
		{
			_faceCategoryNames.Add(array[j]);
			_faceCategoryShapes[array[j]] = new List<string>();
		}
		foreach (string key in FaceShapeMeta.Table.Keys)
		{
			string text = ClassifyFaceShape(key);
			if (!_faceCategoryShapes.TryGetValue(text, out var value))
			{
				value = new List<string>();
				_faceCategoryShapes[text] = value;
				_faceCategoryNames.Add(text);
			}
			value.Add(key);
		}
	}
private static void FillManualCategory(int index)
	{
		EnsureFaceCategories();
		if (index < 0)
		{
			index = 0;
		}
		if (index >= _faceCategoryNames.Count)
		{
			index = _faceCategoryNames.Count - 1;
		}
		_faceCategoryIndex = index;
		string key = _faceCategoryNames[index];
		_manualShapeList = new List<string>(_faceCategoryShapes[key]);
		_manualLabelList = new List<string>();
		for (int i = 0; i < _manualShapeList.Count; i++)
		{
			string text = _manualShapeList[i];
			string text2 = ShortShapeLabel(text);
			if (index == 0)
			{
				for (int j = 0; j < FaceManualShapes.Length; j++)
				{
					if (FaceManualShapes[j] == text)
					{
						text2 = FaceManualLabels[j];
						break;
					}
				}
			}
			_manualLabelList.Add(text2);
		}
	}
private static void EnsureManualShapeList()
	{
		if (_manualShapeList == null)
		{
			FillManualCategory(_faceCategoryIndex);
		}
	}
private FaceProxy FindFaceProxy(Transform root)
	{
		if (AvatarLocator.IsNull(root))
		{
			return null;
		}
		FaceProxy val = root.GetComponentInChildren<FaceProxy>(true);
		if (AvatarLocator.IsNull(val))
		{
			val = root.GetComponentInParent<FaceProxy>();
		}
		return val;
	}
private FaceProxy EnsureFaceProxy(ModelMotion st)
	{
		if (st == null)
		{
			return null;
		}
		if (!AvatarLocator.IsNull(st.FaceProxy))
		{
			return st.FaceProxy;
		}
		st.FaceProxy = FindFaceProxy(st.Root);
		return st.FaceProxy;
	}
private void ApplyFaceFrame(VmdMotion m, ModelMotion st, float frame)
	{
		if (m == null || st == null)
		{
			return;
		}
		if (m.MorphTracks == null || m.MorphTracks.Count == 0)
		{
			return;
		}
		Dictionary<string, float> morphs = VmdParser.SampleMorphs(m, frame);
		st.LastMorphs = morphs;
		st.DirectFace = MmdFaceMap.Build(morphs);
		st.HasFaceInput = true;
		UpdateFaceDriver(st);
	}
private void EnsureFaceBindings(ModelMotion st, FaceProxy proxy)
	{
		if (st.FaceBindings != null && st.FaceBindingNames != null && st.FaceBindings.Count > 0)
		{
			return;
		}
		st.FaceBindings = new List<FaceBinding>();
		st.FaceBindingNames = new List<string>();
		if (AvatarLocator.IsNull(proxy))
		{
			return;
		}
		Il2CppReferenceArray<SkinnedMeshRenderer> blendshapeMesh = proxy.BlendshapeMesh;
		Il2CppReferenceArray<AvatarBlendShape> blendShape = proxy.BlendShape;
		if (blendshapeMesh == null || blendShape == null)
		{
			return;
		}
		for (int i = 0; i < ((Il2CppArrayBase<AvatarBlendShape>)(object)blendShape).Length; i++)
		{
			AvatarBlendShape avatarBlendShape = ((Il2CppArrayBase<AvatarBlendShape>)(object)blendShape)[i];
			if (avatarBlendShape == null)
			{
				continue;
			}
			string name = avatarBlendShape.Name;
			int meshIndex = avatarBlendShape.MeshIndex;
			int index = avatarBlendShape.Index;
			if (string.IsNullOrEmpty(name) || meshIndex < 0 || meshIndex >= ((Il2CppArrayBase<SkinnedMeshRenderer>)(object)blendshapeMesh).Length)
			{
				continue;
			}
			SkinnedMeshRenderer val = ((Il2CppArrayBase<SkinnedMeshRenderer>)(object)blendshapeMesh)[meshIndex];
			if (AvatarLocator.IsNull(val))
			{
				continue;
			}
			st.FaceBindings.Add(new FaceBinding
			{
				Renderer = val,
				Index = index
			});
			st.FaceBindingNames.Add(name);
		}
	}
private void ActivateDirectFace(ModelMotion st, FaceProxy proxy)
	{
		if (st.DirectMode)
		{
			return;
		}
		EnsureFaceBindings(st, proxy);
		if (st.FaceBindings == null || st.FaceBindings.Count == 0)
		{
			return;
		}
		st.DirectProxy = proxy;
		if (!AvatarLocator.IsNull(proxy))
		{
			proxy.enabled = false;
		}
		int count = st.FaceBindings.Count;
		st.FaceBaseWeights = new float[count];
		st.FaceWrittenWeights = new float[count];
		for (int i = 0; i < count; i++)
		{
			FaceBinding faceBinding = st.FaceBindings[i];
			float blendShapeWeight = faceBinding.Renderer.GetBlendShapeWeight(faceBinding.Index);
			st.FaceBaseWeights[i] = blendShapeWeight;
			st.FaceWrittenWeights[i] = blendShapeWeight;
		}
		st.DirectMode = true;
	}
private void DeactivateDirectFace(ModelMotion st)
	{
		if (!st.DirectMode)
		{
			return;
		}
		if (st.FaceBaseWeights != null && st.FaceBindings != null)
		{
			for (int i = 0; i < st.FaceBindings.Count && i < st.FaceBaseWeights.Length; i++)
			{
				FaceBinding faceBinding = st.FaceBindings[i];
				if (!AvatarLocator.IsNull(faceBinding.Renderer))
				{
					faceBinding.Renderer.SetBlendShapeWeight(faceBinding.Index, st.FaceBaseWeights[i]);
				}
			}
		}
		FaceProxy faceProxy = st.DirectProxy;
		if (AvatarLocator.IsNull(faceProxy))
		{
			faceProxy = st.FaceProxy;
		}
		if (!AvatarLocator.IsNull(faceProxy))
		{
			faceProxy.enabled = true;
		}
		st.DirectMode = false;
		st.DirectProxy = null;
		st.FaceBaseWeights = null;
		st.FaceWrittenWeights = null;
	}
private static Dictionary<string, float> GateFaceWeights(Dictionary<string, float> source)
	{
		Dictionary<string, float> result = new Dictionary<string, float>(StringComparer.Ordinal);
		if (source == null || source.Count == 0)
		{
			return result;
		}
		Dictionary<string, float> groupTotals = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> item in source)
		{
			if (item.Value > 0f)
			{
				string groupKey = FaceShapeMeta.GroupKey(item.Key);
				if (groupTotals.TryGetValue(groupKey, out var total))
				{
					groupTotals[groupKey] = total + item.Value;
				}
				else
				{
					groupTotals[groupKey] = item.Value;
				}
			}
		}
		Dictionary<string, float> scales = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> groupTotal in groupTotals)
		{
			float gate = MmdFaceMap.GetGroupGateRatio(groupTotal.Key) * 100f;
			scales[groupTotal.Key] = (groupTotal.Value > gate && groupTotal.Value > 0.0001f) ? (gate / groupTotal.Value) : 1f;
		}
		foreach (KeyValuePair<string, float> item2 in source)
		{
			float num = Mathf.Max(0f, item2.Value);
			string groupKey2 = FaceShapeMeta.GroupKey(item2.Key);
			if (scales.TryGetValue(groupKey2, out var scale))
			{
				num *= scale;
			}
			if (num > 0.05f)
			{
				result[item2.Key] = num;
			}
		}
		return result;
	}
private void UpdateFaceDriver(ModelMotion st)
	{
		if (st == null)
		{
			return;
		}
		if (!st.HasFaceInput && !st.HasFaceManual && !st.HasFacePreview)
		{
			if (st.DirectMode)
			{
				DeactivateDirectFace(st);
			}
			return;
		}
		FaceProxy faceProxy = EnsureFaceProxy(st);
		if (!st.DirectMode)
		{
			if (AvatarLocator.IsNull(faceProxy))
			{
				return;
			}
			ActivateDirectFace(st, faceProxy);
		}
		if (!st.DirectMode || st.FaceBindings == null || st.FaceBaseWeights == null)
		{
			return;
		}
		Dictionary<string, float> desired = new Dictionary<string, float>(StringComparer.Ordinal);
		if (st.HasFacePreview)
		{
			if (st.FacePreview != null)
			{
				foreach (KeyValuePair<string, float> item3 in st.FacePreview)
				{
					if (item3.Value > 0.05f)
					{
						desired[item3.Key] = item3.Value;
					}
				}
			}
		}
		else
		{
			if (st.HasFaceInput && st.DirectFace != null)
			{
				foreach (KeyValuePair<string, float> item in st.DirectFace)
				{
					if (item.Value > 0.05f)
					{
						desired[item.Key] = item.Value;
					}
				}
			}
			if (st.HasFaceManual && st.ManualDirect != null)
			{
				foreach (KeyValuePair<string, float> item2 in st.ManualDirect)
				{
					if (item2.Value > 0.05f)
					{
						desired[item2.Key] = item2.Value;
					}
				}
			}
		}
		desired = GateFaceWeights(desired);
		HashSet<int> exclusiveGroups = new HashSet<int>();
		foreach (KeyValuePair<string, float> item3 in desired)
		{
			if (FaceShapeMeta.TryGet(item3.Key, out var meta) && !meta.IsNotExclusive)
			{
				exclusiveGroups.Add(meta.Group);
			}
		}
		int count = st.FaceBindings.Count;
		for (int i = 0; i < count; i++)
		{
			FaceBinding faceBinding = st.FaceBindings[i];
			if (AvatarLocator.IsNull(faceBinding.Renderer))
			{
				continue;
			}
			string text = st.FaceBindingNames[i];
			float num = st.FaceBaseWeights[i];
			if (FaceShapeMeta.TryGet(text, out var meta2))
			{
				if (exclusiveGroups.Contains(meta2.Group) && !meta2.IsNotExclusive && !desired.ContainsKey(text))
				{
					num = 0f;
				}
			}
			if (desired.TryGetValue(text, out var value))
			{
				num = value;
			}
			num = Mathf.Clamp(num, 0f, 100f);
			if (Mathf.Abs(st.FaceWrittenWeights[i] - num) > 0.01f)
			{
				faceBinding.Renderer.SetBlendShapeWeight(faceBinding.Index, num);
				st.FaceWrittenWeights[i] = num;
			}
		}
	}
private void PushAllFaceInputs()
	{
		foreach (KeyValuePair<Transform, ModelMotion> modelMotion in _modelMotions)
		{
			ModelMotion value = modelMotion.Value;
			if (value != null && (value.HasFaceInput || value.HasFaceManual || value.HasFacePreview || value.DirectMode))
			{
				UpdateFaceDriver(value);
			}
		}
	}
private void ResetFace(ModelMotion st)
	{
		if (st == null)
		{
			return;
		}
		st.HasFaceInput = false;
		st.DirectFace = null;
		UpdateFaceDriver(st);
	}
private void ResetAllFaces()
	{
		_previewMorph = null;
		_previewShapes.Clear();
		foreach (KeyValuePair<Transform, ModelMotion> modelMotion in _modelMotions)
		{
			ModelMotion value = modelMotion.Value;
			if (value != null)
			{
				if (value.ManualDirect != null)
				{
					value.ManualDirect.Clear();
				}
				value.HasFaceManual = false;
				value.HasFacePreview = false;
				value.FacePreview = null;
				ResetFace(value);
			}
		}
		SyncFaceInputsFromModel();
		UpdateMapPreviewVisuals();
		UpdateFacePreviewVisuals();
	}
private void BuildFacePanel()
	{
		if ((Object)(object)_facePanel != (Object)null)
		{
			return;
		}
		_facePanel = Ui.CreateUIObject("FacePanel", _uiRoot.transform);
		RectTransform component = _facePanel.GetComponent<RectTransform>();
		component.anchorMin = new Vector2(0f, 1f);
		component.anchorMax = new Vector2(0f, 1f);
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(360f, -20f);
		component.sizeDelta = new Vector2(320f, 440f);
		((Transform)component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _facePanel.AddComponent<Image>();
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
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if ((Object)(object)_facePanel != (Object)null)
			{
				_facePanel.SetActive(false);
			}
		}, out var labelTmp);
		NativeUi.CreateLabel(_facePanel.transform, "FaceTitle", "表情 (直控形变)", 15f, new Vector2(44f, -10f), new Vector2(140f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceClear", "清除全部", 12f, new Vector2(196f, -8f), new Vector2(110f, 24f), () =>
		{
			ClearManualFace();
		}, out labelTmp);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFacePrev", "上一页", 12f, new Vector2(14f, -40f), new Vector2(72f, 24f), () =>
		{
			if (_facePage > 0)
			{
				_facePage--;
				ApplyFacePage();
				SyncFaceInputsFromModel();
			}
		}, out labelTmp);
		_facePageLabel = NativeUi.CreateLabel(_facePanel.transform, "FacePage", "1/4", 12f, new Vector2(92f, -40f), new Vector2(60f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceNext", "下一页", 12f, new Vector2(156f, -40f), new Vector2(84f, 24f), () =>
		{
			EnsureManualShapeList();
			if ((_facePage + 1) * FaceRowsPerPage < _manualShapeList.Count)
			{
				_facePage++;
				ApplyFacePage();
				SyncFaceInputsFromModel();
			}
		}, out labelTmp);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceCatPrev", "<类", 12f, new Vector2(14f, -70f), new Vector2(56f, 24f), () =>
		{
			StepFaceCategory(-1);
		}, out labelTmp);
		_faceCatLabel = NativeUi.CreateLabel(_facePanel.transform, "FaceCat", "", 12f, new Vector2(74f, -70f), new Vector2(170f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceCatNext", "类>", 12f, new Vector2(250f, -70f), new Vector2(60f, 24f), () =>
		{
			StepFaceCategory(1);
		}, out labelTmp);
		for (int i = 0; i < FaceRowsPerPage; i++)
		{
			int rowIndex = i;
			float y = -104f - (float)i * 34f;
			_faceRowLabels[i] = NativeUi.CreateLabel(_facePanel.transform, "FaceL" + i, "", 11f, new Vector2(14f, y), new Vector2(150f, 24f), color, (TextAlignmentOptions)513);
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FaceMinus" + i, "-", 12f, new Vector2(166f, y), new Vector2(20f, 24f), () =>
			{
				StepFaceRow(rowIndex, -10f);
			}, out labelTmp);
			_faceRowInputs[i] = Ui.CreateInputField("FaceInput" + i, _facePanel.transform, "0", 11, new Vector2(188f, y), new Vector2(46f, 24f), (string text) =>
			{
				OnFaceRowInputEnd(rowIndex, text);
			});
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FacePlus" + i, "+", 12f, new Vector2(236f, y), new Vector2(22f, 24f), () =>
			{
				StepFaceRow(rowIndex, 10f);
			}, out labelTmp);
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FacePreview" + i, "试1", 11f, new Vector2(260f, y), new Vector2(46f, 24f), () =>
			{
				ToggleManualShapePreview(rowIndex);
			}, out var facePreviewTmp);
			_faceRowPreviewLabels[i] = facePreviewTmp;
		}
		FillManualCategory(_faceCategoryIndex);
		ApplyFacePage();
		SyncFaceInputsFromModel();
		_facePanel.SetActive(false);
	}
private void StepFaceCategory(int delta)
	{
		EnsureFaceCategories();
		int count = _faceCategoryNames.Count;
		int num = (_faceCategoryIndex + delta + count) % count;
		FillManualCategory(num);
		_facePage = 0;
		ApplyFacePage();
		SyncFaceInputsFromModel();
	}
private int FacePageCount()
	{
		EnsureManualShapeList();
		return (_manualShapeList.Count + FaceRowsPerPage - 1) / FaceRowsPerPage;
	}
private string FaceRowShape(int row)
	{
		EnsureManualShapeList();
		int num = _facePage * FaceRowsPerPage + row;
		if (num >= 0 && num < _manualShapeList.Count)
		{
			return _manualShapeList[num];
		}
		return null;
	}
private void ApplyFacePage()
	{
		EnsureManualShapeList();
		for (int i = 0; i < FaceRowsPerPage; i++)
		{
			int num = _facePage * FaceRowsPerPage + i;
			if (!((Object)(object)_faceRowLabels[i] == (Object)null))
			{
				((TMP_Text)_faceRowLabels[i]).text = ((num >= 0 && num < _manualLabelList.Count) ? _manualLabelList[num] : "");
			}
		}
		if ((Object)(object)_facePageLabel != (Object)null)
		{
			((TMP_Text)_facePageLabel).text = (_facePage + 1) + "/" + FacePageCount();
		}
		if ((Object)(object)_faceCatLabel != (Object)null)
		{
			EnsureFaceCategories();
			((TMP_Text)_faceCatLabel).text = "类别: " + _faceCategoryNames[_faceCategoryIndex] + " (" + (_faceCategoryIndex + 1) + "/" + _faceCategoryNames.Count + ")";
		}
		UpdateFacePreviewVisuals();
	}
private void ToggleFacePanel()
	{
		if ((Object)(object)_facePanel == (Object)null)
		{
			BuildFacePanel();
		}
		if ((Object)(object)_facePanel == (Object)null)
		{
			return;
		}
		bool flag = !_facePanel.activeSelf;
		_facePanel.SetActive(flag);
		if (flag)
		{
			if (AvatarLocator.IsNull((Object)(object)AvatarRoot))
			{
				Locate();
			}
			ApplyFacePage();
			SyncFaceInputsFromModel();
		}
	}
private void OnFaceRowInputEnd(int row, string text)
	{
		string text2 = FaceRowShape(row);
		if (text2 == null)
		{
			return;
		}
		if (int.TryParse((text ?? "").Trim(), out var result))
		{
			SetManualShape(text2, result, syncInput: true);
		}
		else
		{
			SyncFaceInputsFromModel();
		}
	}
private void StepFaceRow(int row, float delta)
	{
		string text = FaceRowShape(row);
		if (text == null)
		{
			return;
		}
		ModelMotion modelMotion = CurrentMotion();
		float value = 0f;
		if (modelMotion != null && modelMotion.ManualDirect != null && modelMotion.ManualDirect.TryGetValue(text, out var value2))
		{
			value = value2;
		}
		SetManualShape(text, value + delta, syncInput: true);
	}
private void SetManualShape(string shapeName, float value, bool syncInput)
	{
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			SetStatus("没有选中模型");
			SyncFaceInputsFromModel();
			return;
		}
		value = Mathf.Clamp(value, 0f, 100f);
		if (modelMotion.ManualDirect == null)
		{
			modelMotion.ManualDirect = new Dictionary<string, float>(StringComparer.Ordinal);
		}
		if (value <= 0.05f)
		{
			modelMotion.ManualDirect.Remove(shapeName);
		}
		else
		{
			modelMotion.ManualDirect[shapeName] = value;
		}
		modelMotion.HasFaceManual = modelMotion.ManualDirect.Count > 0;
		UpdateFaceDriver(modelMotion);
		if (syncInput)
		{
			SyncFaceInputsFromModel();
		}
	}
private void ClearManualFace()
	{
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion != null)
		{
			if (modelMotion.ManualDirect != null)
			{
				modelMotion.ManualDirect.Clear();
			}
			modelMotion.HasFaceManual = false;
			UpdateFaceDriver(modelMotion);
		}
		SyncFaceInputsFromModel();
		SetStatus("已清除手动表情");
	}
private void SyncFaceInputsFromModel()
	{
		ModelMotion modelMotion = CurrentMotion();
		for (int i = 0; i < FaceRowsPerPage; i++)
		{
			InputField val = _faceRowInputs[i];
			if ((Object)(object)val == (Object)null || val.isFocused)
			{
				continue;
			}
			string key = FaceRowShape(i);
			float value = 0f;
			if (modelMotion != null && modelMotion.ManualDirect != null && key != null)
			{
				modelMotion.ManualDirect.TryGetValue(key, out value);
			}
			SafeSetInputText(val, Mathf.RoundToInt(value).ToString());
		}
		for (int b = 0; b < ExprBucketCount; b++)
		{
			string shape = GetExprShape(b);
			float value2 = 0f;
			if (modelMotion != null && modelMotion.ManualDirect != null && shape != null)
			{
				modelMotion.ManualDirect.TryGetValue(shape, out value2);
			}
			_exprValues[b] = value2;
			InputField vi = _exprValueInputs[b];
			if ((Object)(object)vi != (Object)null && !vi.isFocused)
			{
				SafeSetInputText(vi, (value2 / 100f).ToString("0.000", CultureInfo.InvariantCulture));
			}
			UpdateExprSliderVisual(b, value2);
		}
	}
    }
}
