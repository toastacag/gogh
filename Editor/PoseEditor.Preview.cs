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
private string _previewMorph;
private readonly Dictionary<string, float> _previewShapes = new Dictionary<string, float>(StringComparer.Ordinal);
private void BuildMorphPreview(string morph, Dictionary<string, float> dest)
	{
		dest.Clear();
		Dictionary<string, float> accumulator = new Dictionary<string, float>(StringComparer.Ordinal);
		for (int i = 0; i < MmdFaceMap.Targets.Count; i++)
		{
			MmdFaceTarget target = MmdFaceMap.Targets[i];
			if (target.Morph != morph)
			{
				continue;
			}
			float num = target.Scale * 100f;
			if (accumulator.TryGetValue(target.BlendShape, out var current))
			{
				accumulator[target.BlendShape] = MmdFaceMap.Accumulate(current, num);
			}
			else
			{
				accumulator[target.BlendShape] = num;
			}
		}
		foreach (KeyValuePair<string, float> item in accumulator)
		{
			if (item.Value > 0.05f)
			{
				dest[item.Key] = item.Value;
			}
		}
	}
	private string DescribePreviewShapes()
	{
		return DescribeGatedShapes(_previewShapes);
	}
	private static string DescribePreviewShapes2(Dictionary<string, float> shapes)
	{
		return DescribeGatedShapes(shapes);
	}
	private static string DescribeGatedShapes(Dictionary<string, float> shapes)
	{
		string text = "";
		Dictionary<string, float> gated = GateFaceWeights(shapes);
		foreach (KeyValuePair<string, float> previewShape in gated)
		{
			if (text.Length > 0)
			{
				text += " + ";
			}
			text = text + ShortShapeLabel(previewShape.Key) + " " + previewShape.Value.ToString("0.#");
		}
		return text;
	}
private bool StartFacePreview(Dictionary<string, float> shapes, string morphName, string statusLabel)
	{
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull((Object)(object)AvatarRoot))
			{
				Locate();
			}
			modelMotion = CurrentMotion();
		}
		if (modelMotion == null)
		{
			SetStatus("没有选中模型");
			return false;
		}
		if (modelMotion.HasFacePreview)
		{
			ClearFacePreview(silent: true);
			modelMotion = CurrentMotion();
			if (modelMotion == null)
			{
				return false;
			}
		}
		_previewMorph = morphName;
		_previewShapes.Clear();
		foreach (KeyValuePair<string, float> shape in shapes)
		{
			_previewShapes[shape.Key] = shape.Value;
		}
		modelMotion.HasFacePreview = true;
		ApplyFacePreview(modelMotion);
		UpdateMapPreviewVisuals();
		UpdateFacePreviewVisuals();
		SetStatus(statusLabel);
		return true;
	}
private void ToggleMapRowPreview(int row)
	{
		string text = MapRowMorph(row);
		if (text == null)
		{
			return;
		}
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull((Object)(object)AvatarRoot))
			{
				Locate();
			}
			modelMotion = CurrentMotion();
		}
		if (modelMotion == null)
		{
			SetStatus("没有选中模型");
			return;
		}
		if (modelMotion.HasFacePreview && _previewMorph == text)
		{
			ClearFacePreview(silent: false);
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		BuildMorphPreview(text, dictionary);
		string text2 = "预览(morph=1): " + text + " → " + DescribePreviewShapes2(dictionary);
		StartFacePreview(dictionary, text, text2);
	}
private void ApplyFacePreview(ModelMotion st)
	{
		if (st == null || !st.HasFacePreview)
		{
			return;
		}
		st.FacePreview = new Dictionary<string, float>(_previewShapes, StringComparer.Ordinal);
		UpdateFaceDriver(st);
	}
private void ToggleManualShapePreview(int row)
	{
		string text = FaceRowShape(row);
		if (text == null)
		{
			return;
		}
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull((Object)(object)AvatarRoot))
			{
				Locate();
			}
			modelMotion = CurrentMotion();
		}
		if (modelMotion == null)
		{
			SetStatus("没有选中模型");
			return;
		}
		if (modelMotion.HasFacePreview && _previewMorph == null && _previewShapes.Count == 1 && _previewShapes.ContainsKey(text))
		{
			ClearFacePreview(silent: false);
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		dictionary[text] = 100f;
		StartFacePreview(dictionary, null, "预览形变: " + ShortShapeLabel(text) + " (100)");
	}
private void UpdateFacePreviewVisuals()
	{
		ModelMotion modelMotion = CurrentMotion();
		for (int i = 0; i < FaceRowsPerPage; i++)
		{
			TextMeshProUGUI val = _faceRowPreviewLabels[i];
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			string text = FaceRowShape(i);
			bool flag = text != null && modelMotion != null && modelMotion.HasFacePreview && _previewMorph == null && _previewShapes.Count == 1 && _previewShapes.ContainsKey(text);
			((TMP_Text)val).text = (flag ? "试0" : "试1");
		}
	}
private void ClearFacePreview(bool silent)
	{
		_previewMorph = null;
		_previewShapes.Clear();
		foreach (KeyValuePair<Transform, ModelMotion> modelMotion in _modelMotions)
		{
			ModelMotion value = modelMotion.Value;
			if (value != null && (value.HasFacePreview || value.FacePreview != null))
			{
				value.HasFacePreview = false;
				value.FacePreview = null;
				UpdateFaceDriver(value);
			}
		}
		UpdateMapPreviewVisuals();
		UpdateFacePreviewVisuals();
		if (!silent)
		{
			SetStatus("预览已关闭 (morph=0)");
		}
	}
private void UpdateMapPreviewVisuals()
	{
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			TextMeshProUGUI val = _mapRowPreviewLabels[i];
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			string text = MapRowMorph(i);
			bool flag = text != null && _previewMorph != null && text == _previewMorph;
			((TMP_Text)val).text = (flag ? "试0" : "试1");
		}
		if ((Object)(object)_editPreviewLabel != (Object)null)
		{
			((TMP_Text)_editPreviewLabel).text = ((_previewMorph != null && _editMorph != null && _previewMorph == _editMorph) ? "试0" : "试1");
		}
		if ((Object)(object)_mapPreviewLabel != (Object)null)
		{
			if (_previewShapes.Count == 0)
			{
				((TMP_Text)_mapPreviewLabel).text = "预览: 关（点「试1」按整条 morph 组合预览）";
			}
			else if (_previewMorph != null)
			{
				((TMP_Text)_mapPreviewLabel).text = "预览(morph=1): " + _previewMorph + "\n→ " + DescribePreviewShapes();
			}
			else
			{
				((TMP_Text)_mapPreviewLabel).text = "预览形变: " + DescribePreviewShapes();
			}
		}
	}
private void ToggleEditPreview()
	{
		if (string.IsNullOrEmpty(_editMorph))
		{
			return;
		}
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull((Object)(object)AvatarRoot))
			{
				Locate();
			}
			modelMotion = CurrentMotion();
		}
		if (modelMotion == null)
		{
			SetStatus("没有选中模型");
			return;
		}
		if (modelMotion.HasFacePreview && _previewMorph == _editMorph)
		{
			ClearFacePreview(silent: false);
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		BuildMorphPreview(_editMorph, dictionary);
		StartFacePreview(dictionary, _editMorph, "预览(morph=1): " + _editMorph + " → " + DescribePreviewShapes2(dictionary));
	}
    }
}
