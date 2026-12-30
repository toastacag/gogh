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
    {private bool _pickerForEdit;
private GameObject _pickerPanel;
private TextMeshProUGUI _pickerTitleLabel;
private TextMeshProUGUI _pickerPageLabel;
private int _pickerPage;
private int _pickerMode;
private readonly List<string> _pickerOptions = new List<string>();
private readonly TextMeshProUGUI[] _pickerButtonLabels = new TextMeshProUGUI[MapRowsPerPage];
private TextMeshProUGUI _pickerCatLabel;
private int _pickerCategoryIndex;
private GameObject _pickerCatPrevGo;
private GameObject _pickerCatNextGo;
private void BuildPickerPanel()
	{
		if ((Object)(object)_pickerPanel != (Object)null)
		{
			return;
		}
		_pickerPanel = Ui.CreateUIObject("FacePickerPanel", _uiRoot.transform);
		RectTransform component = _pickerPanel.GetComponent<RectTransform>();
		component.anchorMin = new Vector2(0f, 1f);
		component.anchorMax = new Vector2(0f, 1f);
		component.pivot = new Vector2(0f, 1f);
		component.anchoredPosition = new Vector2(1320f, -20f);
		component.sizeDelta = new Vector2(340f, 440f);
		((Transform)component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _pickerPanel.AddComponent<Image>();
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
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_previewMorph == null && _previewShapes.Count > 0)
			{
				ClearFacePreview(silent: true);
			}
			if ((Object)(object)_pickerPanel != (Object)null)
			{
				_pickerPanel.SetActive(false);
			}
		}, out var labelTmp);
		_pickerTitleLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickTitle", "选择", 15f, new Vector2(44f, -10f), new Vector2(270f, 22f), Color.white, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickPrev", "上一页", 12f, new Vector2(14f, -40f), new Vector2(72f, 24f), () =>
		{
			if (_pickerPage > 0)
			{
				_pickerPage--;
				ApplyPickerPage();
			}
		}, out labelTmp);
		_pickerPageLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickPage", "1/1", 12f, new Vector2(92f, -40f), new Vector2(60f, 24f), color, (TextAlignmentOptions)513);
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickNext", "下一页", 12f, new Vector2(156f, -40f), new Vector2(84f, 24f), () =>
		{
			if ((_pickerPage + 1) * MapRowsPerPage < _pickerOptions.Count)
			{
				_pickerPage++;
				ApplyPickerPage();
			}
		}, out labelTmp);
		Button btnPickCatPrev = NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickCatPrev", "<类", 12f, new Vector2(14f, -70f), new Vector2(56f, 24f), () =>
		{
			StepPickerCategory(-1);
		}, out labelTmp);
		_pickerCatPrevGo = ((Component)btnPickCatPrev).gameObject;
		_pickerCatLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickCat", "", 12f, new Vector2(74f, -70f), new Vector2(190f, 24f), color, (TextAlignmentOptions)513);
		Button btnPickCatNext = NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickCatNext", "类>", 12f, new Vector2(268f, -70f), new Vector2(58f, 24f), () =>
		{
			StepPickerCategory(1);
		}, out labelTmp);
		_pickerCatNextGo = ((Component)btnPickCatNext).gameObject;
		_pickerCatPrevGo.SetActive(false);
		_pickerCatNextGo.SetActive(false);
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			int rowIndex = i;
			float y = -104f - (float)i * 34f;
			NativeUi.CreateButton(_pickerPanel.transform, primary: false, "PickRow" + i, "", 12f, new Vector2(14f, y), new Vector2(230f, 28f), () =>
			{
				OnPickerRow(rowIndex);
			}, out var pickLabel);
			_pickerButtonLabels[i] = pickLabel;
			NativeUi.CreateButton(_pickerPanel.transform, primary: false, "PickPreview" + i, "试", 12f, new Vector2(248f, y), new Vector2(78f, 28f), () =>
			{
				PreviewPickerRow(rowIndex);
			}, out labelTmp);
		}
		_pickerPanel.SetActive(false);
	}
private void OpenPicker(int mode)
	{
		BuildPickerPanel();
		_pickerForEdit = mode == 1 && (Object)(object)_morphEditPanel != (Object)null && _morphEditPanel.activeSelf;
		_pickerMode = mode;
		_pickerPage = 0;
		_pickerOptions.Clear();
		if (mode == 0)
		{
			string[] array = new string[55]
			{
				"あ", "い", "う", "え", "お", "あ２", "えー", "ワ", "大口", "叫び",
				"ん", "口角上げ", "口角下げ", "口横広げ", "にこり", "にっこり", "にやり", "にやり２", "にこり2", "笑い",
				"大笑い", "笑い目", "なごみ", "まばたき", "ウィンク", "ウィンク右", "ウィンク左", "ウィンク２", "ウィンク２右", "ウィンク2",
				"ウィンク2右", "真面目", "怒り", "怒る", "困る", "悲しい", "びっくり", "じと目", "上", "下",
				"上左", "上右", "下左", "下右", "瞳小", "瞳大", "照れ", "涙", "青ざめ", "星目",
				"はちゅ目", "はぁと", "見開き", "怒り口", "眉太"
			};
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			for (int i = 0; i < array.Length; i++)
			{
				if (hashSet.Add(array[i]))
				{
					_pickerOptions.Add(array[i]);
				}
			}
			ModelMotion modelMotion = CurrentMotion();
			if (modelMotion != null && modelMotion.Motion != null && modelMotion.Motion.MorphTracks != null)
			{
				foreach (string key in modelMotion.Motion.MorphTracks.Keys)
				{
					if (hashSet.Add(key))
					{
						_pickerOptions.Add(key);
					}
				}
			}
			for (int j = 0; j < MmdFaceMap.Targets.Count; j++)
			{
				string morph = MmdFaceMap.Targets[j].Morph;
				if (hashSet.Add(morph))
				{
					_pickerOptions.Add(morph);
				}
			}
			((TMP_Text)_pickerTitleLabel).text = "选择 VMD morph";
		}
		else
		{
			EnsureFaceCategories();
			_pickerCategoryIndex = 0;
			_pickerOptions.Clear();
			_pickerOptions.AddRange(_faceCategoryShapes[_faceCategoryNames[0]]);
			((TMP_Text)_pickerTitleLabel).text = "选择模型形变（分类）";
			if ((Object)(object)_pickerCatPrevGo != (Object)null)
			{
				_pickerCatPrevGo.SetActive(true);
			}
			if ((Object)(object)_pickerCatNextGo != (Object)null)
			{
				_pickerCatNextGo.SetActive(true);
			}
			UpdatePickerCategoryLabel();
		}
		if (mode == 0)
		{
			if ((Object)(object)_pickerCatPrevGo != (Object)null)
			{
				_pickerCatPrevGo.SetActive(false);
			}
			if ((Object)(object)_pickerCatNextGo != (Object)null)
			{
				_pickerCatNextGo.SetActive(false);
			}
			if ((Object)(object)_pickerCatLabel != (Object)null)
			{
				((TMP_Text)_pickerCatLabel).text = "";
			}
		}
		if ((Object)(object)_pickerPanel != (Object)null)
		{
			_pickerPanel.transform.SetAsLastSibling();
		}
		_pickerPanel.SetActive(true);
		ApplyPickerPage();
	}
private void UpdatePickerCategoryLabel()
	{
		if ((Object)(object)_pickerCatLabel != (Object)null)
		{
			EnsureFaceCategories();
			((TMP_Text)_pickerCatLabel).text = "类别: " + _faceCategoryNames[_pickerCategoryIndex] + " (" + (_pickerCategoryIndex + 1) + "/" + _faceCategoryNames.Count + ")";
		}
	}
private void StepPickerCategory(int delta)
	{
		if (_pickerMode != 1)
		{
			return;
		}
		EnsureFaceCategories();
		int count = _faceCategoryNames.Count;
		_pickerCategoryIndex = (_pickerCategoryIndex + delta + count) % count;
		_pickerOptions.Clear();
		_pickerOptions.AddRange(_faceCategoryShapes[_faceCategoryNames[_pickerCategoryIndex]]);
		_pickerPage = 0;
		UpdatePickerCategoryLabel();
		ApplyPickerPage();
	}
private void ApplyPickerPage()
	{
		for (int i = 0; i < MapRowsPerPage; i++)
		{
			if ((Object)(object)_pickerButtonLabels[i] == (Object)null)
			{
				continue;
			}
			int num = _pickerPage * MapRowsPerPage + i;
			string text = "";
			if (num >= 0 && num < _pickerOptions.Count)
			{
				text = ((_pickerMode == 1) ? ShortShapeLabel(_pickerOptions[num]) : _pickerOptions[num]);
			}
			((TMP_Text)_pickerButtonLabels[i]).text = text;
		}
		if ((Object)(object)_pickerPageLabel != (Object)null)
		{
			int num2 = (_pickerOptions.Count + MapRowsPerPage - 1) / MapRowsPerPage;
			if (num2 < 1)
			{
				num2 = 1;
			}
			((TMP_Text)_pickerPageLabel).text = (_pickerPage + 1) + "/" + num2;
		}
	}
private void PreviewPickerRow(int row)
	{
		if (_pickerMode != 1)
		{
			return;
		}
		int num = _pickerPage * MapRowsPerPage + row;
		if (num < 0 || num >= _pickerOptions.Count)
		{
			return;
		}
		string text = _pickerOptions[num];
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
		float gate = MmdFaceMap.GetGate(text);
		if (gate <= 0.05f)
		{
			SetStatus("形变门禁为 0: " + ShortShapeLabel(text));
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		dictionary[text] = gate;
		StartFacePreview(dictionary, null, "预览形变: " + ShortShapeLabel(text) + " (门禁 " + MmdFaceMap.FormatGate(gate / 100f) + ")");
	}
private void OnPickerRow(int row)
	{
		int num = _pickerPage * MapRowsPerPage + row;
		if (num < 0 || num >= _pickerOptions.Count)
		{
			return;
		}
		string text = _pickerOptions[num];
		if (_previewMorph == null && _previewShapes.Count > 0)
		{
			ClearFacePreview(silent: true);
		}
		if (_pickerMode == 0)
		{
			if ((Object)(object)_mapAddMorphInput != (Object)null)
			{
				_mapAddMorphInput.text = text;
			}
		}
		else if (_pickerForEdit)
		{
			_editTarget = text;
			if ((Object)(object)_editTargetLabel != (Object)null)
			{
				((TMP_Text)_editTargetLabel).text = ShortShapeLabel(text);
			}
			SyncGateInput();
		}
		else
		{
			_mapAddTarget = text;
			if ((Object)(object)_mapAddTargetLabel != (Object)null)
			{
				((TMP_Text)_mapAddTargetLabel).text = ShortShapeLabel(text);
			}
			SyncGateInput();
		}
		if ((Object)(object)_pickerPanel != (Object)null)
		{
			_pickerPanel.SetActive(false);
		}
	}
    }
}
