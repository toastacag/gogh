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
    {private GameObject _mapPanel;
private TextMeshProUGUI _mapPageLabel;
private int _mapPage;
private const int MapRowsPerPage = 9;
private readonly TextMeshProUGUI[] _mapRowLabels = new TextMeshProUGUI[MapRowsPerPage];
private readonly InputField[] _mapRowInputs = new InputField[MapRowsPerPage];
private bool _mapScalesLoaded;
private TextMeshProUGUI _mapPresetLabel;
private TextMeshProUGUI _mapPreviewLabel;
private readonly TextMeshProUGUI[] _mapRowPreviewLabels = new TextMeshProUGUI[MapRowsPerPage];
private InputField _mapAddMorphInput;
private GameObject _morphEditPanel;
private TextMeshProUGUI _editTitleLabel;
private TextMeshProUGUI _editInfoLabel;
private TextMeshProUGUI _editPreviewLabel;
private TextMeshProUGUI _editTargetLabel;
private InputField _editAddScaleInput;
private string _editMorph;
private string _editTarget;
private int _editPage;
private readonly List<int> _editIndices = new List<int>();
private readonly TextMeshProUGUI[] _editRowLabels = new TextMeshProUGUI[MapRowsPerPage];
private readonly InputField[] _editRowInputs = new InputField[MapRowsPerPage];
private InputField _mapAddScaleInput;
private string _mapAddTarget;
private TextMeshProUGUI _mapAddTargetLabel;
private InputField _editGateInput;
private TextMeshProUGUI _editGateInfo;
private InputField _mapGateInput;
private TextMeshProUGUI _mapGateInfo;
private TextMeshProUGUI _sumModeLabel;
private string FaceScalesPath()
	{
		EnsurePoseDir();
		return (_poseDir != null) ? Path.Combine(_poseDir, "face_scales.json") : "face_scales.json";
	}
private string FaceMapPath()
	{
		EnsurePoseDir();
		return (_poseDir != null) ? Path.Combine(_poseDir, "face_map.json") : "face_map.json";
	}
private void BuildMapPanel()
	{
		if ((Object)(object)_mapPanel != (Object)null)
		{
			return;
		}
		if (!_mapScalesLoaded)
		{
			_mapScalesLoaded = true;
			if (!MmdFaceMap.LoadMap(FaceMapPath()))
			{
				MmdFaceMap.LoadScales(FaceScalesPath());
			}
		}
		_mapPanel = Ui.CreateUIObject("MapPanel", _uiRoot.transform);
		RectTransform component = _mapPanel.GetComponent<RectTransform>();
		component.anchorMin = new Vector2(0f, 1f);
		component.anchorMax = new Vector2(0f, 1f);
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(780f, -20f);
		component.sizeDelta = new Vector2(420f, 590f);
		((Transform)component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _mapPanel.AddComponent<Image>();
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
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if ((Object)(object)_mapPanel != (Object)null)
			{
				_mapPanel.SetActive(false);
			}
		}, out var labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapTitle", "映射比例调试", 16f, new Vector2(44f, -10f), new Vector2(130f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapReset", "重置", 12f, new Vector2(312f, -8f), new Vector2(86f, 24f), () =>
		{
			ResetMapScales();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapDefault", "默认映射", 12f, new Vector2(222f, -8f), new Vector2(86f, 24f), () =>
		{
			ResetMapDefaults();
		}, out labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapPresetL", "预设", 12f, new Vector2(14f, -40f), new Vector2(36f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPresetPrev", "<", 13f, new Vector2(52f, -40f), new Vector2(22f, 24f), () =>
		{
			StepMapPreset(-1);
		}, out labelTmp);
		_mapPresetLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPreset", "默认 (1/1)", 12f, new Vector2(78f, -40f), new Vector2(130f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPresetNext", ">", 13f, new Vector2(210f, -40f), new Vector2(22f, 24f), () =>
		{
			StepMapPreset(1);
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPresetNew", "新建", 12f, new Vector2(236f, -40f), new Vector2(72f, 24f), () =>
		{
			NewMapPreset();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPresetDel", "删", 12f, new Vector2(312f, -40f), new Vector2(52f, 24f), () =>
		{
			DeleteMapPreset();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapPrev", "上一页", 12f, new Vector2(14f, -70f), new Vector2(72f, 24f), () =>
		{
			if (_mapPage > 0)
			{
				_mapPage--;
				ApplyMapPage();
				SyncMapInputs();
				UpdateMapPreviewVisuals();
			}
		}, out labelTmp);
		_mapPageLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPage", "1/1", 12f, new Vector2(92f, -70f), new Vector2(60f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapNext", "下一页", 12f, new Vector2(156f, -70f), new Vector2(84f, 24f), () =>
		{
			if ((_mapPage + 1) * MapRowsPerPage < MmdFaceMap.Targets.Count)
			{
				_mapPage++;
				ApplyMapPage();
				SyncMapInputs();
				UpdateMapPreviewVisuals();
			}
		}, out labelTmp);
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			int rowIndex = i;
			float y = -104f - (float)i * 34f;
			_mapRowLabels[i] = NativeUi.CreateLabel(_mapPanel.transform, "MapL" + i, "", 12f, new Vector2(14f, y), new Vector2(200f, 24f), color, (TextAlignmentOptions)513);
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapPreview" + i, "试1", 12f, new Vector2(218f, y), new Vector2(56f, 24f), () =>
			{
				ToggleMapRowPreview(rowIndex);
			}, out var previewLabelTmp);
			_mapRowPreviewLabels[i] = previewLabelTmp;
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapEdit" + i, "编辑", 12f, new Vector2(278f, y), new Vector2(64f, 24f), () =>
			{
				OpenMorphEditorForRow(rowIndex);
			}, out labelTmp);
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapDel" + i, "删", 12f, new Vector2(346f, y), new Vector2(52f, 24f), () =>
			{
				DeleteMapRow(rowIndex);
			}, out labelTmp);
		}
		_mapPreviewLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPreviewInfo", "", 11f, new Vector2(14f, -408f), new Vector2(400f, 32f), color, (TextAlignmentOptions)513);
		NativeUi.CreateLabel(_mapPanel.transform, "MapAddTitle", "新增映射 (VMD morph → 模型形变)", 12f, new Vector2(14f, -446f), new Vector2(400f, 20f), color, (TextAlignmentOptions)513);
		_mapAddMorphInput = Ui.CreateInputField("MapAddMorph", _mapPanel.transform, "", 12, new Vector2(14f, -470f), new Vector2(130f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPickMorph", "选morph", 12f, new Vector2(148f, -470f), new Vector2(112f, 24f), () =>
		{
			OpenPicker(0);
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPickTarget", "选形变", 12f, new Vector2(264f, -470f), new Vector2(136f, 24f), () =>
		{
			OpenPicker(1);
		}, out var targetBtnLabel);
		_mapAddTargetLabel = targetBtnLabel;
		NativeUi.CreateLabel(_mapPanel.transform, "MapAddScaleL", "比例", 12f, new Vector2(14f, -504f), new Vector2(40f, 24f), color, (TextAlignmentOptions)513);
		_mapAddScaleInput = Ui.CreateInputField("MapAddScale", _mapPanel.transform, "1.00", 12, new Vector2(56f, -504f), new Vector2(64f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapAdd", "添加", 12f, new Vector2(128f, -504f), new Vector2(84f, 24f), () =>
		{
			AddMapBinding();
		}, out labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapSumL", "叠加", 12f, new Vector2(14f, -538f), new Vector2(36f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnSumMode", "按比例", 12f, new Vector2(52f, -538f), new Vector2(78f, 24f), () =>
		{
			CycleSumMode();
		}, out var sumModeTmp);
		_sumModeLabel = sumModeTmp;
		NativeUi.CreateLabel(_mapPanel.transform, "MapGateL", "门禁", 12f, new Vector2(134f, -538f), new Vector2(36f, 24f), color, (TextAlignmentOptions)513);
		_mapGateInput = Ui.CreateInputField("MapGateInput", _mapPanel.transform, "1.00", 12, new Vector2(172f, -538f), new Vector2(52f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapSetGate", "设", 12f, new Vector2(228f, -538f), new Vector2(36f, 24f), () =>
		{
			ApplyMapGate();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapPrevGate", "预览门", 12f, new Vector2(268f, -538f), new Vector2(74f, 24f), () =>
		{
			PreviewMapGateValue();
		}, out labelTmp);
		_mapGateInfo = NativeUi.CreateLabel(_mapPanel.transform, "MapGateInfo", "未选", 11f, new Vector2(346f, -538f), new Vector2(60f, 24f), color, (TextAlignmentOptions)513);
		UpdateSumModeLabel();
		UpdateMapPresetLabel();
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		_mapPanel.SetActive(false);
	}
private void UpdateMapPresetLabel()
	{
		if ((Object)(object)_mapPresetLabel != (Object)null)
		{
			int num = -1;
			for (int i = 0; i < MmdFaceMap.Presets.Count; i++)
			{
				if (MmdFaceMap.Presets[i].Name == MmdFaceMap.ActivePreset)
				{
					num = i;
					break;
				}
			}
			((TMP_Text)_mapPresetLabel).text = MmdFaceMap.ActivePreset + " (" + (num + 1) + "/" + MmdFaceMap.Presets.Count + ")";
		}
		UpdateSumModeLabel();
		SyncGateInput();
	}
private void SwitchMapPreset(string name)
	{
		if (_previewShapes.Count > 0)
		{
			ClearFacePreview(silent: true);
		}
		if (!MmdFaceMap.SwitchPreset(name))
		{
			return;
		}
		MmdFaceMap.SaveMap(FaceMapPath());
		_mapPage = 0;
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		UpdateMapPresetLabel();
		ReapplyFaceScales();
		SetStatus("已切换映射预设: " + name);
	}
private void StepMapPreset(int dir)
	{
		int count = MmdFaceMap.Presets.Count;
		if (count <= 0)
		{
			return;
		}
		int num = 0;
		for (int i = 0; i < count; i++)
		{
			if (MmdFaceMap.Presets[i].Name == MmdFaceMap.ActivePreset)
			{
				num = i;
				break;
			}
		}
		int num2 = (num + dir + count) % count;
		SwitchMapPreset(MmdFaceMap.Presets[num2].Name);
	}
private void NewMapPreset()
	{
		if (_previewShapes.Count > 0)
		{
			ClearFacePreview(silent: true);
		}
		string text = MmdFaceMap.AddPreset("预设");
		MmdFaceMap.SaveMap(FaceMapPath());
		_mapPage = 0;
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		UpdateMapPresetLabel();
		ReapplyFaceScales();
		SetStatus("已新建预设（复制当前）: " + text);
	}
private void DeleteMapPreset()
	{
		if (MmdFaceMap.Presets.Count <= 1)
		{
			SetStatus("至少保留一个预设");
			return;
		}
		if (_previewShapes.Count > 0)
		{
			ClearFacePreview(silent: true);
		}
		string activePreset = MmdFaceMap.ActivePreset;
		if (MmdFaceMap.DeletePreset(activePreset))
		{
			MmdFaceMap.SaveMap(FaceMapPath());
			_mapPage = 0;
			ApplyMapPage();
			SyncMapInputs();
			UpdateMapPreviewVisuals();
			UpdateMapPresetLabel();
			ReapplyFaceScales();
			SetStatus("已删除预设: " + activePreset + " → 当前 " + MmdFaceMap.ActivePreset);
		}
	}
private List<string> MapMorphs()
	{
		return MmdFaceMap.GetMorphNames();
	}
private int MapPageCount()
	{
		int count = MapMorphs().Count;
		return (count + MapRowsPerPage - 1) / MapRowsPerPage;
	}
private string MapRowMorph(int row)
	{
		List<string> list = MapMorphs();
		int num = _mapPage * MapRowsPerPage + row;
		if (num >= 0 && num < list.Count)
		{
			return list[num];
		}
		return null;
	}
private string MapRowLabel(string morph)
	{
		return morph + "  (" + MmdFaceMap.CountForMorph(morph) + " 形变)";
	}
private void ApplyMapPage()
	{
		List<string> list = MapMorphs();
		int num = (list.Count + MapRowsPerPage - 1) / MapRowsPerPage;
		if (num < 1)
		{
			num = 1;
		}
		if (_mapPage >= num)
		{
			_mapPage = num - 1;
		}
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			if ((Object)(object)_mapRowLabels[i] == (Object)null)
			{
				continue;
			}
			int num2 = _mapPage * MapRowsPerPage + i;
			((TMP_Text)_mapRowLabels[i]).text = ((num2 >= 0 && num2 < list.Count) ? MapRowLabel(list[num2]) : "");
		}
		if ((Object)(object)_mapPageLabel != (Object)null)
		{
			((TMP_Text)_mapPageLabel).text = (_mapPage + 1) + "/" + num;
		}
		UpdateMapPreviewVisuals();
	}
private void ToggleMapPanel()
	{
		if ((Object)(object)_mapPanel == (Object)null)
		{
			BuildMapPanel();
		}
		if ((Object)(object)_mapPanel == (Object)null)
		{
			return;
		}
		bool flag = !_mapPanel.activeSelf;
		_mapPanel.SetActive(flag);
		if (flag)
		{
			ApplyMapPage();
			SyncMapInputs();
			UpdateMapPreviewVisuals();
		}
	}
private void OnMapRowInputEnd(int row, string text)
	{
		SyncMapInputs();
	}
private void StepMapRow(int row, float delta)
	{
	}
private void OpenMorphEditorForRow(int row)
	{
		string text = MapRowMorph(row);
		if (text != null)
		{
			OpenMorphEditor(text);
		}
	}
private void SetMapRowScale(MmdFaceTarget target, float scale)
	{
		target.Scale = Mathf.Clamp(scale, 0f, 10f);
		MmdFaceMap.SaveMap(FaceMapPath());
		if (_previewMorph == target.Morph)
		{
			ModelMotion modelMotion = CurrentMotion();
			if (modelMotion != null && modelMotion.HasFacePreview)
			{
				BuildMorphPreview(target.Morph, _previewShapes);
				ApplyFacePreview(modelMotion);
			}
		}
		ReapplyFaceScales();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
	}
private void ResetMapScales()
	{
		MmdFaceMap.ResetScales();
		MmdFaceMap.SaveMap(FaceMapPath());
		ReapplyFaceScales();
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		SetStatus("映射比例已重置");
	}
private void ResetMapDefaults()
	{
		if (_previewShapes.Count > 0)
		{
			ClearFacePreview(silent: true);
		}
		MmdFaceMap.ResetToDefaults();
		MmdFaceMap.SaveMap(FaceMapPath());
		_mapPage = 0;
		_editTarget = null;
		_mapAddTarget = null;
		if ((Object)(object)_mapAddTargetLabel != (Object)null)
		{
			((TMP_Text)_mapAddTargetLabel).text = "选形变";
		}
		UpdateSumModeLabel();
		if ((Object)(object)_editTargetLabel != (Object)null)
		{
			((TMP_Text)_editTargetLabel).text = "选形变";
		}
		SyncGateInput();
		ApplyMapPage();
		ApplyEditPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已恢复默认映射");
	}
private void DeleteMapRow(int row)
	{
		string text = MapRowMorph(row);
		if (text == null)
		{
			return;
		}
		if (_previewMorph == text)
		{
			ClearFacePreview(silent: true);
		}
		MmdFaceMap.RemoveMorph(text);
		MmdFaceMap.SaveMap(FaceMapPath());
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已删除 morph 映射: " + text);
	}
private void AddMapBinding()
	{
		string text = ((Object)(object)_mapAddMorphInput != (Object)null) ? _mapAddMorphInput.text.Trim() : "";
		if (string.IsNullOrEmpty(text))
		{
			SetStatus("请填写或选择 VMD morph 名");
			return;
		}
		if (string.IsNullOrEmpty(_mapAddTarget))
		{
			SetStatus("请选择目标形变");
			return;
		}
		float scale = 1f;
		if ((Object)(object)_mapAddScaleInput != (Object)null && !MmdFaceMap.TryParseScale(_mapAddScaleInput.text, out scale))
		{
			scale = 1f;
		}
		MmdFaceMap.AddBinding(text, _mapAddTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		List<string> morphs = MapMorphs();
		int num = morphs.IndexOf(text);
		_mapPage = ((num >= 0) ? (num / MapRowsPerPage) : 0);
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已添加映射: " + text + " → " + ShortShapeLabel(_mapAddTarget));
	}
private void BuildMorphEditPanel()
	{
		if ((Object)(object)_morphEditPanel != (Object)null)
		{
			return;
		}
		_morphEditPanel = Ui.CreateUIObject("MorphEditPanel", _uiRoot.transform);
		RectTransform component = _morphEditPanel.GetComponent<RectTransform>();
		component.anchorMin = new Vector2(0f, 1f);
		component.anchorMax = new Vector2(0f, 1f);
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(1320f, -20f);
		component.sizeDelta = new Vector2(420f, 460f);
		((Transform)component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _morphEditPanel.AddComponent<Image>();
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
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if ((Object)(object)_morphEditPanel != (Object)null)
			{
				_morphEditPanel.SetActive(false);
			}
			_editMorph = null;
		}, out var labelTmp);
		_editTitleLabel = NativeUi.CreateLabel(_morphEditPanel.transform, "EditTitle", "编辑 morph", 15f, new Vector2(44f, -10f), new Vector2(250f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPreview", "试1", 12f, new Vector2(304f, -8f), new Vector2(60f, 24f), () =>
		{
			ToggleEditPreview();
		}, out var editPreviewTmp);
		_editPreviewLabel = editPreviewTmp;
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPrev", "<", 13f, new Vector2(14f, -40f), new Vector2(22f, 24f), () =>
		{
			if (_editPage > 0)
			{
				_editPage--;
				ApplyEditPage();
				SyncEditInputs();
			}
		}, out labelTmp);
		_editInfoLabel = NativeUi.CreateLabel(_morphEditPanel.transform, "EditInfo", "", 11f, new Vector2(42f, -40f), new Vector2(316f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditNext", ">", 13f, new Vector2(362f, -40f), new Vector2(22f, 24f), () =>
		{
			if ((_editPage + 1) * MapRowsPerPage < MmdFaceMap.CountForMorph(_editMorph))
			{
				_editPage++;
				ApplyEditPage();
				SyncEditInputs();
			}
		}, out labelTmp);
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			int rowIndex = i;
			float y = -72f - (float)i * 34f;
			_editRowLabels[i] = NativeUi.CreateLabel(_morphEditPanel.transform, "EditL" + i, "", 12f, new Vector2(14f, y), new Vector2(220f, 24f), color, (TextAlignmentOptions)513);
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditMinus" + i, "-", 13f, new Vector2(238f, y), new Vector2(22f, 24f), () =>
			{
				StepEditRow(rowIndex, -0.1f);
			}, out labelTmp);
			_editRowInputs[i] = Ui.CreateInputField("EditInput" + i, _morphEditPanel.transform, "1.00", 12, new Vector2(262f, y), new Vector2(54f, 24f), (string text) =>
			{
				OnEditRowInputEnd(rowIndex, text);
			});
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditPlus" + i, "+", 13f, new Vector2(318f, y), new Vector2(26f, 24f), () =>
			{
				StepEditRow(rowIndex, 0.1f);
			}, out labelTmp);
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditDel" + i, "删", 12f, new Vector2(348f, y), new Vector2(52f, 24f), () =>
			{
				DeleteEditRow(rowIndex);
			}, out labelTmp);
		}
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPickTarget", "选形变", 12f, new Vector2(14f, -382f), new Vector2(150f, 26f), () =>
		{
			OpenPicker(1);
		}, out var editTargetTmp);
		_editTargetLabel = editTargetTmp;
		NativeUi.CreateLabel(_morphEditPanel.transform, "EditScaleL", "比例", 12f, new Vector2(170f, -382f), new Vector2(36f, 26f), color, (TextAlignmentOptions)513);
		_editAddScaleInput = Ui.CreateInputField("EditAddScale", _morphEditPanel.transform, "1.00", 12, new Vector2(208f, -382f), new Vector2(60f, 26f), null);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditAdd", "添加", 12f, new Vector2(274f, -382f), new Vector2(90f, 26f), () =>
		{
			AddEditBinding();
		}, out labelTmp);
		NativeUi.CreateLabel(_morphEditPanel.transform, "EditGateL", "门禁", 12f, new Vector2(14f, -414f), new Vector2(36f, 24f), color, (TextAlignmentOptions)513);
		_editGateInput = Ui.CreateInputField("EditGateInput", _morphEditPanel.transform, "1.00", 12, new Vector2(52f, -414f), new Vector2(54f, 24f), null);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditSetGate", "设", 12f, new Vector2(110f, -414f), new Vector2(40f, 24f), () =>
		{
			ApplyEditGate();
		}, out labelTmp);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPrevGate", "预览门值", 12f, new Vector2(154f, -414f), new Vector2(88f, 24f), () =>
		{
			PreviewGateValue();
		}, out labelTmp);
		_editGateInfo = NativeUi.CreateLabel(_morphEditPanel.transform, "EditGateInfo", "未选形变", 11f, new Vector2(246f, -414f), new Vector2(160f, 24f), color, (TextAlignmentOptions)513);
		_morphEditPanel.SetActive(false);
	}
private void OpenMorphEditor(string morph)
	{
		BuildMorphEditPanel();
		_editMorph = morph;
		_editPage = 0;
		_editTarget = null;
		((TMP_Text)_editTitleLabel).text = "编辑 morph: " + morph;
		if ((Object)(object)_editTargetLabel != (Object)null)
		{
			((TMP_Text)_editTargetLabel).text = "选形变";
		}
		SyncGateInput();
		ApplyEditPage();
		SyncEditInputs();
		_morphEditPanel.SetActive(true);
		SetStatus("编辑 morph: " + morph + "（可添加多个 Gogh 形变）");
	}
private MmdFaceTarget EditRowTarget(int row)
	{
		int num = _editPage * MapRowsPerPage + row;
		if (num >= 0 && num < _editIndices.Count)
		{
			int index = _editIndices[num];
			if (index >= 0 && index < MmdFaceMap.Targets.Count)
			{
				return MmdFaceMap.Targets[index];
			}
		}
		return null;
	}
private void ApplyEditPage()
	{
		_editIndices.Clear();
		if (!string.IsNullOrEmpty(_editMorph))
		{
			for (int i = 0; i < MmdFaceMap.Targets.Count; i++)
			{
				if (MmdFaceMap.Targets[i].Morph == _editMorph)
				{
					_editIndices.Add(i);
				}
			}
		}
		int count = _editIndices.Count;
		int num = (count + MapRowsPerPage - 1) / MapRowsPerPage;
		if (num < 1)
		{
			num = 1;
		}
		if (_editPage >= num)
		{
			_editPage = num - 1;
		}
		for (int j = 0; j < MapRowsPerPage; j++)
		{
			if ((Object)(object)_editRowLabels[j] == (Object)null)
			{
				continue;
			}
			MmdFaceTarget mmdFaceTarget = EditRowTarget(j);
			((TMP_Text)_editRowLabels[j]).text = ((mmdFaceTarget != null) ? (ShortShapeLabel(mmdFaceTarget.BlendShape) + GateSuffix(mmdFaceTarget.BlendShape)) : "");
		}
		if ((Object)(object)_editInfoLabel != (Object)null)
		{
			((TMP_Text)_editInfoLabel).text = count + " 个 Gogh 形变（morph=1 合并）  " + (_editPage + 1) + "/" + num;
		}
		UpdateMapPreviewVisuals();
	}
private void SyncEditInputs()
	{
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			InputField val = _editRowInputs[i];
			if ((Object)(object)val == (Object)null || val.isFocused)
			{
				continue;
			}
			MmdFaceTarget mmdFaceTarget = EditRowTarget(i);
			SafeSetInputText(val, (mmdFaceTarget != null) ? MmdFaceMap.FormatScale(mmdFaceTarget.Scale) : "");
		}
		SyncGateInput();
	}
private void OnEditRowInputEnd(int row, string text)
	{
		MmdFaceTarget mmdFaceTarget = EditRowTarget(row);
		if (mmdFaceTarget == null)
		{
			return;
		}
		if (MmdFaceMap.TryParseScale(text, out var scale))
		{
			SetEditRowScale(mmdFaceTarget, scale);
		}
		else
		{
			SyncEditInputs();
		}
	}
private void StepEditRow(int row, float delta)
	{
		MmdFaceTarget mmdFaceTarget = EditRowTarget(row);
		if (mmdFaceTarget != null)
		{
			SetEditRowScale(mmdFaceTarget, mmdFaceTarget.Scale + delta);
		}
	}
private void SetEditRowScale(MmdFaceTarget target, float scale)
	{
		target.Scale = Mathf.Clamp(scale, 0f, 10f);
		MmdFaceMap.SaveMap(FaceMapPath());
		if (_previewMorph == target.Morph)
		{
			ModelMotion modelMotion = CurrentMotion();
			if (modelMotion != null && modelMotion.HasFacePreview)
			{
				BuildMorphPreview(target.Morph, _previewShapes);
				ApplyFacePreview(modelMotion);
			}
		}
		ReapplyFaceScales();
		SyncEditInputs();
		UpdateMapPreviewVisuals();
	}
private void DeleteEditRow(int row)
	{
		int num = _editPage * MapRowsPerPage + row;
		if (num < 0 || num >= _editIndices.Count)
		{
			return;
		}
		int index = _editIndices[num];
		MmdFaceTarget target = MmdFaceMap.Targets[index];
		if (_previewMorph == target.Morph)
		{
			ClearFacePreview(silent: true);
		}
		MmdFaceMap.RemoveBindingAt(index);
		MmdFaceMap.SaveMap(FaceMapPath());
		if (string.IsNullOrEmpty(_editMorph) || MmdFaceMap.CountForMorph(_editMorph) == 0)
		{
			if ((Object)(object)_morphEditPanel != (Object)null)
			{
				_morphEditPanel.SetActive(false);
			}
			_editMorph = null;
		}
		else
		{
			ApplyEditPage();
			SyncEditInputs();
		}
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已删除形变: " + ShortShapeLabel(target.BlendShape));
	}
private void AddEditBinding()
	{
		if (string.IsNullOrEmpty(_editMorph))
		{
			return;
		}
		if (string.IsNullOrEmpty(_editTarget))
		{
			SetStatus("请先选择要添加的 Gogh 形变");
			return;
		}
		float scale = 1f;
		if ((Object)(object)_editAddScaleInput != (Object)null && !MmdFaceMap.TryParseScale(_editAddScaleInput.text, out scale))
		{
			scale = 1f;
		}
		MmdFaceMap.AddBinding(_editMorph, _editTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		int count = MmdFaceMap.CountForMorph(_editMorph);
		_editPage = (count - 1) / MapRowsPerPage;
		_editTarget = null;
		if ((Object)(object)_editTargetLabel != (Object)null)
		{
			((TMP_Text)_editTargetLabel).text = "选形变";
		}
		SyncGateInput();
		ApplyEditPage();
		SyncEditInputs();
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已向 " + _editMorph + " 添加形变");
	}
private string GateSuffix(string shape)
	{
		if (!MmdFaceMap.HasCustomGate(shape))
		{
			return "";
		}
		return " [门" + MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(shape)) + "]";
	}
private void UpdateSumModeLabel()
	{
		if ((Object)(object)_sumModeLabel != (Object)null)
		{
			((TMP_Text)_sumModeLabel).text = MmdFaceMap.SumModeLabel;
		}
	}
private void CycleSumMode()
	{
		string next = (MmdFaceMap.SumMode == "Max") ? "Normalize" : "Max";
		MmdFaceMap.SetSumMode(next);
		MmdFaceMap.SaveMap(FaceMapPath());
		UpdateSumModeLabel();
		if (_previewMorph != null)
		{
			ModelMotion modelMotion = CurrentMotion();
			if (modelMotion != null && modelMotion.HasFacePreview)
			{
				Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
				BuildMorphPreview(_previewMorph, dictionary);
				StartFacePreview(dictionary, _previewMorph, "预览(morph=1): " + _previewMorph + " → " + DescribePreviewShapes2(dictionary));
			}
		}
		ReapplyFaceScales();
		UpdateMapPreviewVisuals();
		SetStatus("叠加模式: " + MmdFaceMap.SumModeLabel);
	}
private void SyncGateInput()
	{
		bool hasEdit = !string.IsNullOrEmpty(_editTarget);
		if ((Object)(object)_editGateInput != (Object)null && !_editGateInput.isFocused)
		{
			SafeSetInputText(_editGateInput, hasEdit ? MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_editTarget)) : "");
		}
		if ((Object)(object)_editGateInfo != (Object)null)
		{
			((TMP_Text)_editGateInfo).text = (hasEdit ? (MmdFaceMap.GateGroupKey(_editTarget) + " " + MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_editTarget)) + " / 1.00") : "未选形变");
		}
		bool hasMap = !string.IsNullOrEmpty(_mapAddTarget);
		if ((Object)(object)_mapGateInput != (Object)null && !_mapGateInput.isFocused)
		{
			SafeSetInputText(_mapGateInput, hasMap ? MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_mapAddTarget)) : "");
		}
		if ((Object)(object)_mapGateInfo != (Object)null)
		{
			((TMP_Text)_mapGateInfo).text = (hasMap ? (MmdFaceMap.GateGroupKey(_mapAddTarget) + " " + MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_mapAddTarget))) : "未选");
		}
	}
private void ApplyEditGate()
	{
		if (string.IsNullOrEmpty(_editTarget))
		{
			SetStatus("请先选择要设置门禁的 Gogh 形变");
			return;
		}
		float ratio = 1f;
		if ((Object)(object)_editGateInput != (Object)null && !MmdFaceMap.TryParseScale(_editGateInput.text, out ratio))
		{
			ratio = 1f;
		}
		ratio = Mathf.Clamp(ratio, 0f, 1f);
		MmdFaceMap.SetGateRatio(_editTarget, ratio);
		MmdFaceMap.SaveMap(FaceMapPath());
		float applied = MmdFaceMap.GetGateRatio(_editTarget);
		RefreshPreviewForGate(_editTarget, applied * 100f);
		ReapplyFaceScales();
		SyncEditInputs();
		ApplyEditPage();
		UpdateMapPreviewVisuals();
		SetStatus("已设置门禁: " + FaceShapeMeta.GroupDisplay(MmdFaceMap.GateGroupKey(_editTarget)) + "(" + MmdFaceMap.GateGroupKey(_editTarget) + ") = " + MmdFaceMap.FormatGate(applied));
	}
private void ApplyMapGate()
	{
		if (string.IsNullOrEmpty(_mapAddTarget))
		{
			SetStatus("请先选择要设置门禁的 Gogh 形变");
			return;
		}
		float ratio = 1f;
		if ((Object)(object)_mapGateInput != (Object)null && !MmdFaceMap.TryParseScale(_mapGateInput.text, out ratio))
		{
			ratio = 1f;
		}
		ratio = Mathf.Clamp(ratio, 0f, 1f);
		MmdFaceMap.SetGateRatio(_mapAddTarget, ratio);
		MmdFaceMap.SaveMap(FaceMapPath());
		float applied = MmdFaceMap.GetGateRatio(_mapAddTarget);
		RefreshPreviewForGate(_mapAddTarget, applied * 100f);
		ReapplyFaceScales();
		SyncGateInput();
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		SetStatus("已设置门禁: " + FaceShapeMeta.GroupDisplay(MmdFaceMap.GateGroupKey(_mapAddTarget)) + "(" + MmdFaceMap.GateGroupKey(_mapAddTarget) + ") = " + MmdFaceMap.FormatGate(applied));
	}
private void PreviewGateValue()
	{
		PreviewGateFor(_editTarget);
	}
private void PreviewMapGateValue()
	{
		PreviewGateFor(_mapAddTarget);
	}
private void PreviewGateFor(string shape)
	{
		if (string.IsNullOrEmpty(shape))
		{
			SetStatus("请先选择 Gogh 形变");
			return;
		}
		float gate = MmdFaceMap.GetGate(shape);
		if (gate <= 0.05f)
		{
			SetStatus("门禁为 0，无法预览: " + ShortShapeLabel(shape));
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		dictionary[shape] = gate;
		StartFacePreview(dictionary, null, "预览门禁上限: " + ShortShapeLabel(shape) + " (" + MmdFaceMap.FormatGate(gate / 100f) + ")");
	}
private void RefreshPreviewForGate(string shape, float gate)
	{
		if (_previewMorph != null)
		{
			ModelMotion modelMotion = CurrentMotion();
			if (modelMotion != null && modelMotion.HasFacePreview)
			{
				Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
				BuildMorphPreview(_previewMorph, dictionary);
				StartFacePreview(dictionary, _previewMorph, "预览(morph=1): " + _previewMorph + " → " + DescribePreviewShapes2(dictionary));
			}
		}
		else if (_previewShapes.ContainsKey(shape))
		{
			_previewShapes[shape] = gate;
			ModelMotion modelMotion2 = CurrentMotion();
			if (modelMotion2 != null && modelMotion2.HasFacePreview)
			{
				ApplyFacePreview(modelMotion2);
			}
			UpdateMapPreviewVisuals();
		}
	}
private void SyncMapInputs()
	{
	}
private void ReapplyFaceScales()
	{
		foreach (KeyValuePair<Transform, ModelMotion> modelMotion in _modelMotions)
		{
			ModelMotion value = modelMotion.Value;
			if (value != null && value.HasFaceInput && value.LastMorphs != null)
			{
				value.DirectFace = MmdFaceMap.Build(value.LastMorphs);
				UpdateFaceDriver(value);
			}
		}
	}
    }
}
