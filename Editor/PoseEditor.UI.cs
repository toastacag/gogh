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
// UI
        private GameObject _uiRoot;
private Canvas _canvas;
private GameObject _panel;
private TextMeshProUGUI _statusText;
private TextMeshProUGUI _selText;
private TextMeshProUGUI _btnBonesLabel;
private TextMeshProUGUI _btnEditLabel;
private TextMeshProUGUI _btnVmdPlayLabel;
private TextMeshProUGUI _btnVmdLoopLabel;
private TextMeshProUGUI _btnSelectModelLabel;
private TextMeshProUGUI _btnPauseLabel;
private TextMeshProUGUI _btnLoadMotionLabel;
private TextMeshProUGUI _btnMusicPlayLabel;
private TextMeshProUGUI _btnMusicPauseLabel;
private InputField _frameInput;
private TextMeshProUGUI _frameTotalText;
private GameObject _modelListRoot;
private readonly List<GameObject> _modelButtons = new List<GameObject>();
// 面板拖动
        private bool _panelDragging;
private GameObject _dragPanelGo;
private Vector2 _panelDragStartMouse;
private Vector2 _panelDragStartPos;
private bool _uiBuilt;
private bool _entryButtonCreated;
private float _nextEntryTry;
private float _entryMenuReadyAt;

// 底部面板布局
private const float DockHeight = 300f;
private const float DockTitleH = 38f;
private const float DockGap = 9f;
private const float DockMargin = 15f;
private const float GroupWModel = 270f;
private const float ModelListWidth = 125f;
private const float GroupWCam = 270f;
private const float GroupWBone = 384f;
private const float GroupWFace = 400f;
private const float GroupWMusic = 350f;
private const float TabWidth = 48f;
private const float TabHeight = 24f;
private const float ModelTitleReserve = 80f;
private GameObject _groupModel;
private GameObject _groupCam;
private GameObject _groupBone;
private GameObject _groupFace;
private GameObject _groupMusic;
private GameObject _tabCam;
private GameObject _tabBone;
private GameObject _tabFace;
private GameObject _tabMusic;
private bool _camCollapsed = true;
private bool _boneCollapsed = true;
private bool _faceCollapsed = true;
private bool _musicCollapsed = true;

// 面板外拖动把手（位于模型操作上方）+ 退出按钮
private RectTransform _dockHandleRect;
private RectTransform _dockExitRect;
private bool _dockDragging;
private Vector2 _dockDragStartMouse;
private Vector2 _dockDragStartPos;

// 音乐音量输入 + 偏移/音量微调按钮的长按步进
private InputField _musicVolumeInput;
private RectTransform _musicOffsetMinusRect;
private RectTransform _musicOffsetPlusRect;
private RectTransform _musicVolMinusRect;
private RectTransform _musicVolPlusRect;
private int _musicHoldKind;
private float _musicHoldNextTime;
private const float MusicHoldDelay = 0.35f;
private const float MusicHoldRepeat = 0.06f;

// 底部「表情操作」四栏：嘴 / 眼 / 眉 / 其他（2×2）
private const int ExprBucketCount = 4;
private static readonly string[] ExprBucketNames = { "嘴", "眼", "眉", "其他" };
private static readonly string[][] ExprBucketCategories = new string[][]
{
    new string[] { "口型 LIPSYNC", "嘴型 MOUTH" },
    new string[] { "眼型 EYE", "虹膜/瞳孔 IRIS", "睫毛/高光 LASH" },
    new string[] { "眉 BROWS" },
    new string[] { "牙 TOOTH", "胡须 BEARD", "体型 BODY", "腮红 CHEEK", "其他 OTHERS" },
};
private List<string>[] _exprBucketShapes;
private readonly int[] _exprBucketIndex = new int[4] { -1, -1, -1, -1 };
private readonly float[] _exprValues = new float[4];
private readonly InputField[] _exprValueInputs = new InputField[4];
private readonly TextMeshProUGUI[] _exprShapeLabels = new TextMeshProUGUI[4];
private readonly TextMeshProUGUI[] _exprValueTexts = new TextMeshProUGUI[4];
private readonly RectTransform[] _exprTrackRects = new RectTransform[4];
private readonly RectTransform[] _exprHandleRects = new RectTransform[4];
private readonly Image[] _exprFillImages = new Image[4];
private readonly float[] _exprTrackWidths = new float[4];
private int _exprDragBucket = -1;

// ---------------- UI 构建 ----------------

        private void BuildUI()
        {
            try
            {
                _uiRoot = new GameObject("AvatarPoseEditorUI");
                UnityEngine.Object.DontDestroyOnLoad(_uiRoot);
                _canvas = _uiRoot.AddComponent<Canvas>();
                _canvas.renderMode = (RenderMode)0;
                _canvas.sortingOrder = 9999;
                CanvasScaler scaler = _uiRoot.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = (CanvasScaler.ScaleMode)1;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                _uiRoot.AddComponent<GraphicRaycaster>();
                if (EventSystem.current == null)
                {
                    GameObject es = new GameObject("AvatarPoseEditorEventSystem");
                    UnityEngine.Object.DontDestroyOnLoad(es);
                    es.AddComponent<EventSystem>();
                    es.AddComponent<StandaloneInputModule>();
                }

                // 全屏 overlay（骨骼层，在面板之下）
                _overlayRoot = Ui.CreateUIObject("Overlay", _uiRoot.transform);
                RectTransform ort = _overlayRoot.GetComponent<RectTransform>();
                ort.anchorMin = Vector2.zero;
                ort.anchorMax = Vector2.one;
                ort.offsetMin = Vector2.zero;
                ort.offsetMax = Vector2.zero;
                Image oimg = _overlayRoot.AddComponent<Image>();
                oimg.color = new Color(0f, 0f, 0f, 0.001f);
                oimg.raycastTarget = false;
                _overlayRoot.SetActive(false);

                // 底部面板：左对齐，模型操作 / 骨骼操作 / 表情操作 / 音乐
                _panel = Ui.CreateUIObject("Panel", _uiRoot.transform);
                RectTransform prt = _panel.GetComponent<RectTransform>();
                prt.anchorMin = new Vector2(0f, 0f);
                prt.anchorMax = new Vector2(0f, 0f);
                prt.pivot = new Vector2(0f, 0f);
                prt.anchoredPosition = new Vector2(DockMargin, DockMargin);
                prt.sizeDelta = new Vector2(GroupWModel + GroupWCam + GroupWBone + GroupWFace + GroupWMusic + DockGap * 4f, DockHeight);
                prt.localScale = Vector3.one;

                BuildDock();

                RefreshFrameDisplay();
                RefreshTexts();
                SyncFaceInputsFromModel();
                SyncCameraUI();
                _nextLocate = Time.unscaledTime + 2f;
                _uiBuilt = true;
                TryCreateEntryButton();
                Log.Msg("[AvatarPoseEditor] UI 已构建");
            }
            catch (Exception ex)
            {
                Log.Error("[AvatarPoseEditor] BuildUI 失败: " + ex);
            }
        }

        private void BuildDock()
        {
            EnsureExprBuckets();

            _groupModel = CreateDockGroup("GroupModel", GroupWModel, "模型操作", false, null);
            BuildModelGroup();

            _groupCam = CreateDockGroup("GroupCam", GroupWCam, "镜头", true, () => SetCamCollapsed(true));
            BuildCamGroup();

            _groupBone = CreateDockGroup("GroupBone", GroupWBone, "骨骼", true, () => SetBoneCollapsed(true));
            BuildBoneGroup();

            _groupFace = CreateDockGroup("GroupFace", GroupWFace, "表情", true, () => SetFaceCollapsed(true));
            BuildFaceGroup();

            _groupMusic = CreateDockGroup("GroupMusic", GroupWMusic, "音乐", true, () => SetMusicCollapsed(true));
            BuildMusicGroup();

            Button tabCam = NativeUi.CreateButton(_panel.transform, true, "TabCam", "镜头", 16f, Vector2.zero, new Vector2(TabWidth, TabHeight), () => SetCamCollapsed(false), out _);
            _tabCam = tabCam.gameObject;
            Button tabBone = NativeUi.CreateButton(_panel.transform, true, "TabBone", "骨骼", 16f, Vector2.zero, new Vector2(TabWidth, TabHeight), () => SetBoneCollapsed(false), out _);
            _tabBone = tabBone.gameObject;
            Button tabFace = NativeUi.CreateButton(_panel.transform, true, "TabFace", "表情", 16f, Vector2.zero, new Vector2(TabWidth, TabHeight), () => SetFaceCollapsed(false), out _);
            _tabFace = tabFace.gameObject;
            Button tabMusic = NativeUi.CreateButton(_panel.transform, true, "TabMusic", "音乐", 16f, Vector2.zero, new Vector2(TabWidth, TabHeight), () => SetMusicCollapsed(false), out _);
            _tabMusic = tabMusic.gameObject;
            _tabCam.SetActive(false);
            _tabBone.SetActive(false);
            _tabFace.SetActive(false);
            _tabMusic.SetActive(false);

            _modelListRoot = Ui.CreateUIObject("ModelList", _panel.transform);
            RectTransform mlr = _modelListRoot.GetComponent<RectTransform>();
            mlr.anchorMin = new Vector2(0f, 1f);
            mlr.anchorMax = new Vector2(0f, 1f);
            mlr.pivot = new Vector2(0f, 1f);
            mlr.anchoredPosition = new Vector2(GroupWModel + DockGap, 6f);
            mlr.sizeDelta = new Vector2(ModelListWidth + SyncColWidth, 160f);
            _modelListRoot.SetActive(false);

            // 面板外拖动把手 + 退出按钮（放在模型操作上方；复用按钮素材，中间打 :::）
            Button dockHandle = NativeUi.CreateButton(_panel.transform, false, "DockHandle", ":::", 16f, new Vector2(75f, 38f), new Vector2(84f, 28f), null, out _);
            _dockHandleRect = dockHandle.GetComponent<RectTransform>();
            Button dockExit = NativeUi.CreateButton(_panel.transform, false, "BtnExit", "X", 15f, new Vector2(167f, 38f), new Vector2(28f, 28f), () => ExitFromPanel(), out _);
            _dockExitRect = dockExit.GetComponent<RectTransform>();

            RelayoutDock();
        }

        private GameObject CreateDockGroup(string name, float width, string title, bool collapsible, Action onCollapse)
        {
            GameObject go = Ui.CreateUIObject(name, _panel.transform);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, DockHeight);
            rt.anchoredPosition = new Vector2(0f, 0f);

            Image bg = go.AddComponent<Image>();
            Sprite spr = NativeUi.BgSprite();
            if (spr != null)
            {
                bg.sprite = spr;
                bg.type = Image.Type.Sliced;
                bg.pixelsPerUnitMultiplier = 2f;
                bg.color = Color.white;
            }
            else
            {
                bg.sprite = Ui.White();
                bg.color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
            }
            bg.raycastTarget = true;

            GameObject tb = Ui.CreateUIObject("TitleBar", go.transform);
            RectTransform trt = tb.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.offsetMin = new Vector2(0f, -DockTitleH);
            trt.offsetMax = new Vector2(0f, 0f);
            Image tbi = tb.AddComponent<Image>();
            tbi.sprite = Ui.White();
            tbi.color = new Color(0f, 0f, 0f, 0.35f);
            tbi.raycastTarget = false;

            NativeUi.CreateLabel(go.transform, "Title", title, 17f, new Vector2(10f, -3f), new Vector2(width - 50f, 32f), Color.white, TextAlignmentOptions.Left);
            if (collapsible && onCollapse != null)
            {
                NativeUi.CreateButton(go.transform, false, "BtnCollapse", "-", 17f, new Vector2(width - 34f, -5f), new Vector2(26f, 26f), onCollapse, out _);
            }
            return go;
        }

        private void RelayoutDock()
        {
            if (_panel == null || _groupModel == null)
            {
                return;
            }
            float x = 0f;
            _groupModel.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 0f);
            x += GroupWModel;
            if (_modelListRoot != null && _modelListRoot.activeSelf)
            {
                x += ModelListWidth + SyncColWidth + DockGap;
            }
            if (!_camCollapsed)
            {
                _groupCam.SetActive(true);
                x += DockGap;
                _groupCam.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 0f);
                x += GroupWCam;
            }
            else
            {
                _groupCam.SetActive(false);
            }
            if (!_boneCollapsed)
            {
                _groupBone.SetActive(true);
                x += DockGap;
                _groupBone.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 0f);
                x += GroupWBone;
            }
            else
            {
                _groupBone.SetActive(false);
            }
            if (!_faceCollapsed)
            {
                _groupFace.SetActive(true);
                x += DockGap;
                _groupFace.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 0f);
                x += GroupWFace;
            }
            else
            {
                _groupFace.SetActive(false);
            }
            if (!_musicCollapsed)
            {
                _groupMusic.SetActive(true);
                x += DockGap;
                _groupMusic.GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 0f);
                x += GroupWMusic;
            }
            else
            {
                _groupMusic.SetActive(false);
            }
            _panel.GetComponent<RectTransform>().sizeDelta = new Vector2(x, DockHeight);

            float tabX = ModelTitleReserve;
            if (_camCollapsed)
            {
                _tabCam.SetActive(true);
                _tabCam.GetComponent<RectTransform>().anchoredPosition = new Vector2(tabX, -7f);
                tabX += TabWidth;
            }
            else
            {
                _tabCam.SetActive(false);
            }
            if (_boneCollapsed)
            {
                _tabBone.SetActive(true);
                _tabBone.GetComponent<RectTransform>().anchoredPosition = new Vector2(tabX, -7f);
                tabX += TabWidth;
            }
            else
            {
                _tabBone.SetActive(false);
            }
            if (_faceCollapsed)
            {
                _tabFace.SetActive(true);
                _tabFace.GetComponent<RectTransform>().anchoredPosition = new Vector2(tabX, -7f);
                tabX += TabWidth;
            }
            else
            {
                _tabFace.SetActive(false);
            }
            if (_musicCollapsed)
            {
                _tabMusic.SetActive(true);
                _tabMusic.GetComponent<RectTransform>().anchoredPosition = new Vector2(tabX, -7f);
            }
            else
            {
                _tabMusic.SetActive(false);
            }
        }

        private void SetCamCollapsed(bool collapsed)
        {
            if (_camCollapsed == collapsed)
            {
                return;
            }
            _camCollapsed = collapsed;
            RelayoutDock();
        }

        private void SetBoneCollapsed(bool collapsed)
        {
            if (_boneCollapsed == collapsed)
            {
                return;
            }
            _boneCollapsed = collapsed;
            RelayoutDock();
        }

        private void SetFaceCollapsed(bool collapsed)
        {
            if (_faceCollapsed == collapsed)
            {
                return;
            }
            _faceCollapsed = collapsed;
            RelayoutDock();
        }

        private void SetMusicCollapsed(bool collapsed)
        {
            if (_musicCollapsed == collapsed)
            {
                return;
            }
            _musicCollapsed = collapsed;
            RelayoutDock();
        }

        private void BuildModelGroup()
        {
            float x = 10f;
            float w = GroupWModel - 20f;
            float y = -(DockTitleH + 6f);
            Color dim = new Color(0.76f, 0.82f, 0.88f, 1f);

            NativeUi.CreateButton(_groupModel.transform, false, "BtnSelectModel", "选择模型", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleModelList(), out _btnSelectModelLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupModel.transform, false, "BtnEdit", "进入编辑", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleEdit(), out _btnEditLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupModel.transform, true, "BtnLoadMotion", "导入动作数据", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleMotionData(), out _btnLoadMotionLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupModel.transform, true, "BtnPlay", "播放", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleReplay(), out _btnVmdPlayLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupModel.transform, false, "BtnPause", "暂停", 16f, new Vector2(x, y), new Vector2(w, 36f), () => TogglePause(), out _btnPauseLabel);

            _statusText = NativeUi.CreateLabel(_groupModel.transform, "Status", "待机", 11f, new Vector2(x, -250f), new Vector2(w, 16f), dim, TextAlignmentOptions.Left);
            _selText = NativeUi.CreateLabel(_groupModel.transform, "Sel", "", 10f, new Vector2(x, -266f), new Vector2(w, 14f), dim, TextAlignmentOptions.Left);
        }

        private void BuildCamGroup()
        {
            float x = 10f;
            float w = GroupWCam - 20f;
            float y = -(DockTitleH + 6f);
            Color dim = new Color(0.76f, 0.82f, 0.88f, 1f);

            NativeUi.CreateButton(_groupCam.transform, true, "BtnLoadCamera", "导入镜头", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleCameraData(), out _btnLoadCameraLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupCam.transform, false, "BtnCamBind", "绑定:开", 16f, new Vector2(x, y), new Vector2(w, 36f), () => ToggleCameraBind(), out _btnCamBindLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupCam.transform, false, "BtnCamPlay", "播放镜头", 16f, new Vector2(x, y), new Vector2(w, 36f), () => StartCameraOwnPlay(), out _);
            y -= 41f;
            NativeUi.CreateLabel(_groupCam.transform, "CamScaleL", "比例", 12f, new Vector2(x, y), new Vector2(34f, 28f), dim, TextAlignmentOptions.Left);
            _camScaleInput = Ui.CreateInputField("CamScaleInput", _groupCam.transform, "0.065", 12, new Vector2(x + 38f, y), new Vector2(60f, 28f), OnCameraScaleInputEnd);
            NativeUi.CreateLabel(_groupCam.transform, "CamOffYL", "Y偏移", 12f, new Vector2(x + 108f, y), new Vector2(44f, 28f), dim, TextAlignmentOptions.Left);
            _camOffsetYInput = Ui.CreateInputField("CamOffsetYInput", _groupCam.transform, "0", 12, new Vector2(x + 154f, y), new Vector2(w - 154f, 28f), OnCameraOffsetYInputEnd);
        }

        private void BuildBoneGroup()
        {
            float x = 10f;
            float gap = 10f;
            float w = (GroupWBone - 20f - gap) / 2f;
            float y = -(DockTitleH + 8f);
            float rowH = 40f;
            float rowGap = 18f;

            NativeUi.CreateButton(_groupBone.transform, false, "BtnRings", "旋转轴", 16f, new Vector2(x, y), new Vector2(w, rowH), () => ToggleRings(), out _);
            NativeUi.CreateButton(_groupBone.transform, false, "BtnUndo", "撤销", 16f, new Vector2(x + w + gap, y), new Vector2(w, rowH), () => Undo(), out _);
            y -= rowH + rowGap;
            NativeUi.CreateButton(_groupBone.transform, false, "BtnBones", "显示骨骼", 16f, new Vector2(x, y), new Vector2(w, rowH), () => ToggleBones(), out _btnBonesLabel);
            NativeUi.CreateButton(_groupBone.transform, false, "BtnRedo", "重做", 16f, new Vector2(x + w + gap, y), new Vector2(w, rowH), () => Redo(), out _);
            y -= rowH + rowGap;
            NativeUi.CreateButton(_groupBone.transform, false, "BtnReset", "复位所有", 16f, new Vector2(x, y), new Vector2(w, rowH), () => ResetAllPose(), out _);
            NativeUi.CreateButton(_groupBone.transform, false, "BtnTpose", "T-pose", 16f, new Vector2(x + w + gap, y), new Vector2(w, rowH), () => ApplyBindPose(), out _);
            y -= rowH + rowGap;
            NativeUi.CreateButton(_groupBone.transform, false, "BtnRetarget", "重定向调试", 15f, new Vector2(x, y), new Vector2(w * 2f + gap, rowH), () => ToggleRetargetPanel(), out _);

            NativeUi.CreateLabel(_groupBone.transform, "Hint", "可点击标题栏 - 最小化", 11f, new Vector2(10f, -278f), new Vector2(GroupWBone - 20f, 16f), new Color(0.76f, 0.82f, 0.88f, 1f), TextAlignmentOptions.Left);
        }

        private void BuildFaceGroup()
        {
            NativeUi.CreateButton(_groupFace.transform, false, "BtnMapPanel", "映射", 13f, new Vector2(GroupWFace - 96f, -5f), new Vector2(56f, 26f), () => ToggleMapPanel(), out _);
            float cellW = (GroupWFace - 16f - 10f) / 2f;
            float cellH = 108f;
            for (int b = 0; b < ExprBucketCount; b++)
            {
                int row = b / 2;
                int col = b % 2;
                GameObject cell = Ui.CreateUIObject("ExprCell" + b, _groupFace.transform);
                RectTransform crt = cell.GetComponent<RectTransform>();
                crt.anchorMin = new Vector2(0f, 1f);
                crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0f, 1f);
                crt.sizeDelta = new Vector2(cellW, cellH);
                crt.anchoredPosition = new Vector2(8f + col * (cellW + 10f), -(DockTitleH + 6f) - row * (cellH + 8f));
                BuildExprCell(b, cell, cellW, cellH);
            }
            NativeUi.CreateLabel(_groupFace.transform, "Hint", "四栏: 嘴 / 眼 / 眉 / 其他（标题栏 - 可最小化）", 10f, new Vector2(10f, -278f), new Vector2(GroupWFace - 20f, 16f), new Color(0.76f, 0.82f, 0.88f, 1f), TextAlignmentOptions.Left);
        }

        private void BuildExprCell(int b, GameObject cell, float cellW, float cellH)
        {
            Color dim = new Color(0.76f, 0.82f, 0.88f, 1f);
            NativeUi.CreateLabel(cell.transform, "Cat" + b, ExprBucketNames[b], 17f, new Vector2(0f, -1f), new Vector2(38f, 26f), Color.white, TextAlignmentOptions.Left);
            _exprValueInputs[b] = Ui.CreateInputField("ExprValue" + b, cell.transform, "0.000", 13, new Vector2(38f, 0f), new Vector2(74f, 26f), (string s) => OnExprValueInputEnd(b, s));
            if (_exprValueInputs[b].placeholder != null)
            {
                _exprValueInputs[b].placeholder.GetComponent<Text>().text = "0.000";
            }
            NativeUi.CreateButton(cell.transform, false, "ExprReg" + b, "注册", 12f, new Vector2(116f, 0f), new Vector2(cellW - 116f, 26f), () => OnExprRegister(b), out _);

            NativeUi.CreateButton(cell.transform, false, "ExprPrev" + b, "<", 14f, new Vector2(0f, -30f), new Vector2(24f, 28f), () => StepExprShape(b, -1), out _);
            GameObject selBg = Ui.CreateUIObject("ExprSelBg" + b, cell.transform);
            RectTransform srt = selBg.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0f, 1f);
            srt.anchorMax = new Vector2(0f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.sizeDelta = new Vector2(cellW - 56f, 28f);
            srt.anchoredPosition = new Vector2(28f, -30f);
            Image sImg = selBg.AddComponent<Image>();
            sImg.sprite = Ui.White();
            sImg.color = new Color(0.03f, 0.06f, 0.1f, 0.93f);
            sImg.raycastTarget = false;
            TextMeshProUGUI selLabel = NativeUi.CreateLabel(selBg.transform, "SelLabel", "选择形变", 12f, Vector2.zero, new Vector2(cellW - 56f, 28f), dim, TextAlignmentOptions.Center);
            RectTransform lrt = selLabel.GetComponent<RectTransform>();
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            _exprShapeLabels[b] = selLabel;
            NativeUi.CreateButton(cell.transform, false, "ExprNext" + b, ">", 14f, new Vector2(cellW - 24f, -30f), new Vector2(24f, 28f), () => StepExprShape(b, 1), out _);

            GameObject hit = Ui.CreateUIObject("ExprTrackHit" + b, cell.transform);
            RectTransform hrt = hit.GetComponent<RectTransform>();
            hrt.anchorMin = new Vector2(0f, 1f);
            hrt.anchorMax = new Vector2(0f, 1f);
            hrt.pivot = new Vector2(0f, 1f);
            hrt.anchoredPosition = new Vector2(0f, -62f);
            hrt.sizeDelta = new Vector2(cellW, 20f);
            _exprTrackRects[b] = hrt;
            _exprTrackWidths[b] = cellW;

            GameObject trackGo = Ui.CreateUIObject("Track" + b, hit.transform);
            RectTransform trt = trackGo.GetComponent<RectTransform>();
            trt.anchorMin = new Vector2(0f, 1f);
            trt.anchorMax = new Vector2(0f, 1f);
            trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = new Vector2(0f, -7f);
            trt.sizeDelta = new Vector2(cellW, 6f);
            Image trImg = trackGo.AddComponent<Image>();
            trImg.sprite = Ui.White();
            trImg.color = new Color(0.18f, 0.24f, 0.33f, 1f);
            trImg.raycastTarget = false;

            GameObject fillGo = Ui.CreateUIObject("Fill" + b, hit.transform);
            RectTransform frt = fillGo.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0f, 1f);
            frt.anchorMax = new Vector2(0f, 1f);
            frt.pivot = new Vector2(0f, 1f);
            frt.anchoredPosition = new Vector2(0f, -7f);
            frt.sizeDelta = new Vector2(0f, 6f);
            Image fImg = fillGo.AddComponent<Image>();
            fImg.sprite = Ui.White();
            fImg.color = new Color(0.6f, 0.74f, 0.9f, 0.9f);
            fImg.raycastTarget = false;
            _exprFillImages[b] = fImg;

            GameObject handleGo = Ui.CreateUIObject("Handle" + b, hit.transform);
            RectTransform handrt = handleGo.GetComponent<RectTransform>();
            handrt.anchorMin = new Vector2(0f, 1f);
            handrt.anchorMax = new Vector2(0f, 1f);
            handrt.pivot = new Vector2(0f, 1f);
            handrt.anchoredPosition = new Vector2(0f, -3f);
            handrt.sizeDelta = new Vector2(14f, 14f);
            Image hImg = handleGo.AddComponent<Image>();
            hImg.sprite = Ui.Square();
            hImg.color = Color.white;
            hImg.raycastTarget = false;
            _exprHandleRects[b] = handrt;

            _exprValueTexts[b] = NativeUi.CreateLabel(cell.transform, "ExprValText" + b, "0.000", 11f, new Vector2(0f, -84f), new Vector2(70f, 16f), dim, TextAlignmentOptions.Left);
            NativeUi.CreateLabel(cell.transform, "ExprValMax" + b, "100%", 11f, new Vector2(cellW - 70f, -84f), new Vector2(70f, 16f), dim, TextAlignmentOptions.Right);
            UpdateExprShapeLabel(b);
        }

        private void BuildMusicGroup()
        {
            float x = 10f;
            // 以「帧操作」那一行的宽度（x=10..340，共 330）为基准
            const float rowW = 330f;
            float half = (rowW - 8f) / 2f;
            float y = -(DockTitleH + 6f);

            NativeUi.CreateButton(_groupMusic.transform, false, "BtnLoadMusic", "导入音乐", 16f, new Vector2(x, y), new Vector2(half, 36f), () => ImportMusic(), out _);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnClearMusic", "清除音乐", 16f, new Vector2(x + half + 8f, y), new Vector2(half, 36f), () => ClearMusic(), out _);
            y -= 41f;
            NativeUi.CreateButton(_groupMusic.transform, true, "BtnMusicPlay", "播放", 16f, new Vector2(x, y), new Vector2(half, 36f), () => ToggleReplay(), out _btnMusicPlayLabel);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnVmdLoop", "循环: 开", 16f, new Vector2(x + half + 8f, y), new Vector2(half, 36f), () => ToggleVmdLoop(), out _btnVmdLoopLabel);
            y -= 41f;
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnMusicPause", "暂停", 16f, new Vector2(x, y), new Vector2(half, 36f), () => TogglePause(), out _btnMusicPauseLabel);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnReplay", "重播", 16f, new Vector2(x + half + 8f, y), new Vector2(half, 36f), () => OnReplayButton(), out _);
            y -= 41f;

            float rowH = 30f;
            Color dim = new Color(0.76f, 0.82f, 0.88f, 1f);
            NativeUi.CreateLabel(_groupMusic.transform, "LblFrame", "帧操作", 14f, new Vector2(x, y), new Vector2(52f, rowH), Color.white, TextAlignmentOptions.Left);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnFirst", "|<", 14f, new Vector2(x + 54f, y), new Vector2(38f, rowH), () => SeekFirst(), out _);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnPrev", "<", 14f, new Vector2(x + 96f, y), new Vector2(34f, rowH), () => SeekBy(-1), out _);
            _frameInput = Ui.CreateInputField("FrameInput", _groupMusic.transform, "0", 14, new Vector2(x + 134f, y), new Vector2(72f, rowH), OnFrameInputEnd);
            _frameTotalText = NativeUi.CreateLabel(_groupMusic.transform, "FrameTotal", "/ 0", 13f, new Vector2(x + 210f, y), new Vector2(40f, rowH), dim, TextAlignmentOptions.Left);
            // 总帧数不换行；放不下时自动缩小字号直到能放进一行
            _frameTotalText.enableWordWrapping = false;
            _frameTotalText.enableAutoSizing = true;
            _frameTotalText.fontSizeMin = 6f;
            _frameTotalText.fontSizeMax = 13f;
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnNext", ">", 14f, new Vector2(x + 250f, y), new Vector2(34f, rowH), () => SeekBy(1), out _);
            NativeUi.CreateButton(_groupMusic.transform, false, "BtnLast", ">|", 14f, new Vector2(x + 288f, y), new Vector2(42f, rowH), () => SeekLast(), out _);
            y -= 38f;

            // 偏移（对齐帧操作宽度：x=10..340）
            NativeUi.CreateLabel(_groupMusic.transform, "MusicOffsetLabel", "偏移", 13f, new Vector2(x, y), new Vector2(52f, rowH), dim, TextAlignmentOptions.Left);
            Button offMinus = NativeUi.CreateButton(_groupMusic.transform, false, "BtnMusicOffsetMinus", "-", 14f, new Vector2(x + 54f, y), new Vector2(44f, rowH), null, out _);
            _musicOffsetMinusRect = offMinus.GetComponent<RectTransform>();
            _musicOffsetInput = Ui.CreateInputField("MusicOffsetInput", _groupMusic.transform, _musicOffset.ToString("0.00"), 13, new Vector2(x + 102f, y), new Vector2(164f, rowH), OnMusicOffsetInputEnd);
            if (_musicOffsetInput.placeholder != null)
            {
                _musicOffsetInput.placeholder.GetComponent<Text>().text = "0.00";
            }
            NativeUi.CreateLabel(_groupMusic.transform, "MusicOffsetUnit", "s", 12f, new Vector2(x + 270f, y), new Vector2(16f, rowH), dim, TextAlignmentOptions.Left);
            Button offPlus = NativeUi.CreateButton(_groupMusic.transform, false, "BtnMusicOffsetPlus", "+", 14f, new Vector2(x + 290f, y), new Vector2(40f, rowH), null, out _);
            _musicOffsetPlusRect = offPlus.GetComponent<RectTransform>();
            y -= 38f;

            // 音量（在偏移下一行，同样对齐帧操作宽度）
            NativeUi.CreateLabel(_groupMusic.transform, "MusicVolumeLabel", "音量", 13f, new Vector2(x, y), new Vector2(52f, rowH), dim, TextAlignmentOptions.Left);
            Button volMinus = NativeUi.CreateButton(_groupMusic.transform, false, "BtnMusicVolMinus", "-", 14f, new Vector2(x + 54f, y), new Vector2(44f, rowH), null, out _);
            _musicVolMinusRect = volMinus.GetComponent<RectTransform>();
            _musicVolumeInput = Ui.CreateInputField("MusicVolumeInput", _groupMusic.transform, Mathf.RoundToInt(_musicVolume * 100f).ToString(), 13, new Vector2(x + 102f, y), new Vector2(164f, rowH), OnMusicVolumeInputEnd);
            if (_musicVolumeInput.placeholder != null)
            {
                _musicVolumeInput.placeholder.GetComponent<Text>().text = "100";
            }
            NativeUi.CreateLabel(_groupMusic.transform, "MusicVolumeUnit", "%", 12f, new Vector2(x + 270f, y), new Vector2(16f, rowH), dim, TextAlignmentOptions.Left);
            Button volPlus = NativeUi.CreateButton(_groupMusic.transform, false, "BtnMusicVolPlus", "+", 14f, new Vector2(x + 290f, y), new Vector2(40f, rowH), null, out _);
            _musicVolPlusRect = volPlus.GetComponent<RectTransform>();
        }

// ---------------- 表情四栏逻辑 ----------------

        private void EnsureExprBuckets()
        {
            EnsureFaceCategories();
            if (_exprBucketShapes == null)
            {
                _exprBucketShapes = new List<string>[ExprBucketCount];
            }
            for (int b = 0; b < ExprBucketCount; b++)
            {
                if (_exprBucketShapes[b] != null)
                {
                    continue;
                }
                List<string> list = new List<string>();
                string[] cats = ExprBucketCategories[b];
                for (int i = 0; i < cats.Length; i++)
                {
                    if (_faceCategoryShapes.TryGetValue(cats[i], out List<string> shapes) && shapes != null)
                    {
                        list.AddRange(shapes);
                    }
                }
                _exprBucketShapes[b] = list;
            }
        }

        private string GetExprShape(int b)
        {
            if (b < 0 || b >= ExprBucketCount || _exprBucketShapes == null || _exprBucketShapes[b] == null)
            {
                return null;
            }
            List<string> list = _exprBucketShapes[b];
            int idx = _exprBucketIndex[b];
            if (idx < 0 || idx >= list.Count)
            {
                return null;
            }
            return list[idx];
        }

        private static string ExprShapeLabel(string shape)
        {
            if (string.IsNullOrEmpty(shape))
            {
                return "选择形变";
            }
            for (int i = 0; i < FaceManualShapes.Length; i++)
            {
                if (FaceManualShapes[i] == shape)
                {
                    return FaceManualLabels[i];
                }
            }
            return ShortShapeLabel(shape);
        }

        private void UpdateExprShapeLabel(int b)
        {
            if (b < 0 || b >= ExprBucketCount || _exprShapeLabels == null || _exprShapeLabels[b] == null)
            {
                return;
            }
            string shape = GetExprShape(b);
            _exprShapeLabels[b].text = shape == null ? "选择形变" : ExprShapeLabel(shape);
            _exprShapeLabels[b].color = shape == null ? new Color(0.76f, 0.82f, 0.88f, 1f) : Color.white;
        }

        private void StepExprShape(int b, int delta)
        {
            if (b < 0 || b >= ExprBucketCount || _exprBucketShapes == null || _exprBucketShapes[b] == null || _exprBucketShapes[b].Count == 0)
            {
                return;
            }
            List<string> list = _exprBucketShapes[b];
            int idx = _exprBucketIndex[b];
            if (idx < 0)
            {
                idx = delta > 0 ? 0 : list.Count - 1;
            }
            else
            {
                idx = (idx + delta + list.Count) % list.Count;
            }
            _exprBucketIndex[b] = idx;
            UpdateExprShapeLabel(b);
            SyncFaceInputsFromModel();
            string shape = GetExprShape(b);
            SetStatus("表情选择: " + ExprShapeLabel(shape) + " (" + (idx + 1) + "/" + list.Count + ")");
        }

        private void OnExprValueInputEnd(int b, string text)
        {
            if (TryParseMusicNumber(text, out float value))
            {
                ApplyExprValue(b, Mathf.Clamp(value, 0f, 1f) * 100f, true);
            }
            else
            {
                SetStatus("表情数值输入无效");
                SyncFaceInputsFromModel();
            }
        }

        private void ApplyExprValue(int b, float value100, bool syncInput)
        {
            value100 = Mathf.Clamp(value100, 0f, 100f);
            string shape = GetExprShape(b);
            _exprValues[b] = value100;
            if (shape != null)
            {
                SetManualShape(shape, value100, false);
            }
            if (syncInput && _exprValueInputs[b] != null && !_exprValueInputs[b].isFocused)
            {
                SafeSetInputText(_exprValueInputs[b], (value100 / 100f).ToString("0.000", CultureInfo.InvariantCulture));
            }
            UpdateExprSliderVisual(b, value100);
        }

        private void UpdateExprSliderVisual(int b, float value100)
        {
            if (b < 0 || b >= ExprBucketCount || _exprHandleRects == null || _exprHandleRects[b] == null)
            {
                return;
            }
            float w = _exprTrackWidths[b];
            float frac = Mathf.Clamp01(value100 / 100f);
            _exprHandleRects[b].anchoredPosition = new Vector2(frac * Mathf.Max(0f, w - 14f), -3f);
            if (_exprFillImages != null && _exprFillImages[b] != null)
            {
                _exprFillImages[b].rectTransform.sizeDelta = new Vector2(frac * w, 6f);
            }
            if (_exprValueTexts != null && _exprValueTexts[b] != null)
            {
                _exprValueTexts[b].text = (value100 / 100f).ToString("0.000", CultureInfo.InvariantCulture);
            }
        }

        private void HandleExprSliderDrag()
        {
            if (_panel == null || !_panel.activeSelf || _exprTrackRects == null)
            {
                _exprDragBucket = -1;
                return;
            }
            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
            {
                _exprDragBucket = -1;
                for (int b = 0; b < ExprBucketCount; b++)
                {
                    RectTransform rt = _exprTrackRects[b];
                    if (rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, mouse, null))
                    {
                        _exprDragBucket = b;
                        UpdateExprFromMouse(b, mouse);
                        break;
                    }
                }
            }
            else if (_exprDragBucket >= 0 && Input.GetMouseButton(0))
            {
                UpdateExprFromMouse(_exprDragBucket, mouse);
            }
            if (Input.GetMouseButtonUp(0))
            {
                _exprDragBucket = -1;
            }
        }

        private void UpdateExprFromMouse(int b, Vector2 mouse)
        {
            if (b < 0 || b >= ExprBucketCount || _exprTrackRects[b] == null || GetExprShape(b) == null)
            {
                return;
            }
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_exprTrackRects[b], mouse, null, out Vector2 local))
            {
                return;
            }
            float w = Mathf.Max(1f, _exprTrackWidths[b]);
            float frac = Mathf.Clamp01(local.x / w);
            ApplyExprValue(b, Mathf.Round(frac * 1000f) / 10f, true);
        }

        private void OnExprRegister(int b)
        {
            string shape = GetExprShape(b);
            if (shape == null)
            {
                SetStatus("请先选择形变");
                return;
            }
            SetManualShape(shape, _exprValues[b], true);
            SetStatus("已注册: " + ExprShapeLabel(shape) + " = " + (_exprValues[b] / 100f).ToString("0.000", CultureInfo.InvariantCulture));
        }

// ---------------- 音乐微调长按 ----------------

        private static bool PointerOverRect(RectTransform rt, Vector2 screenPoint)
        {
            return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPoint, null);
        }

        private void ApplyMusicHoldStep(int kind)
        {
            if (kind == 1) StepMusicOffset(-0.05f);
            else if (kind == 2) StepMusicOffset(0.05f);
            else if (kind == 3) AdjustMusicVolume(-0.05f);
            else if (kind == 4) AdjustMusicVolume(0.05f);
        }

        /// <summary>音乐微调按钮：按一下走一步，按住 0.35s 后每 0.06s 连续走一步。</summary>
        private void HandleMusicHold()
        {
            if (_panel == null || !_panel.activeSelf)
            {
                _musicHoldKind = 0;
                return;
            }
            if (Input.GetMouseButtonDown(0))
            {
                Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
                int kind = 0;
                if (PointerOverRect(_musicOffsetMinusRect, mouse)) kind = 1;
                else if (PointerOverRect(_musicOffsetPlusRect, mouse)) kind = 2;
                else if (PointerOverRect(_musicVolMinusRect, mouse)) kind = 3;
                else if (PointerOverRect(_musicVolPlusRect, mouse)) kind = 4;
                _musicHoldKind = kind;
                if (kind != 0)
                {
                    ApplyMusicHoldStep(kind);
                    _musicHoldNextTime = Time.unscaledTime + MusicHoldDelay;
                }
            }
            if (_musicHoldKind == 0)
            {
                return;
            }
            if (!Input.GetMouseButton(0))
            {
                _musicHoldKind = 0;
                return;
            }
            if (Time.unscaledTime >= _musicHoldNextTime)
            {
                ApplyMusicHoldStep(_musicHoldKind);
                _musicHoldNextTime = Time.unscaledTime + MusicHoldRepeat;
            }
        }

        private void OnReplayButton()
        {
            bool anyMotion = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion != null)
                {
                    anyMotion = true;
                    break;
                }
            }
            if (!anyMotion)
            {
                SetStatus("请先导入动作数据");
                return;
            }
            ReplayAllMotion();
            RefreshTexts();
            RefreshFrameDisplay();
        }

/// <summary>面板左上角「退出」：退出编辑、停止动作/音乐、隐藏骨骼层并关闭面板。</summary>
        private void ExitFromPanel()
        {
            try
            {
                if (EditMode)
                {
                    ExitEditMode();
                }
                foreach (ModelMotion m in _modelMotions.Values)
                {
                    m.Playing = false;
                    m.Paused = false;
                }
                StopMusicPlayback();
                StopCameraPlaybackAndRestore();
                ResetAllFaces();
                if (_overlayRoot != null)
                {
                    _overlayRoot.SetActive(false);
                    ClearOverlayImages();
                }
                if (_panel != null)
                {
                    _panel.SetActive(false);
                }
                if (_facePanel != null) _facePanel.SetActive(false);
                if (_mapPanel != null) _mapPanel.SetActive(false);
                if (_morphEditPanel != null) _morphEditPanel.SetActive(false);
                if (_pickerPanel != null) _pickerPanel.SetActive(false);
                if (_rtPanel != null) _rtPanel.SetActive(false);
                if (_jointPanel != null) _jointPanel.SetActive(false);
                if (_modelListRoot != null) _modelListRoot.SetActive(false);
                SetStatus("已退出");
                RefreshTexts();
            }
            catch (Exception ex)
            {
                Log.Warning("[AvatarPoseEditor] 退出失败: " + ex.Message);
            }
        }
private void TryCreateEntryButton(bool light = false)
        {
            if (_entryButtonCreated) return;
            try
            {
                Button btn = NativeUi.AddEntryButton("姿态mod", () => OpenPanelFromEntry(), light);
                if (btn != null)
                {
                    _entryButtonCreated = true;
                    Log.Msg("[AvatarPoseEditor] 已添加原生入口按钮");
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[AvatarPoseEditor] 添加入口按钮失败: " + ex.Message);
            }
        }
/// <summary>点击原生入口按钮：如果面板还没构建，先构建再显示。</summary>
        private void OpenPanelFromEntry()
        {
            try
            {
                if (!_uiBuilt) BuildUI();
                if (_panel != null && !_panel.activeSelf) _panel.SetActive(true);
            }
            catch (Exception ex)
            {
                Log.Warning("[AvatarPoseEditor] 打开面板失败: " + ex.Message);
            }
        }
private void ToggleBones()
        {
            if (_overlayRoot == null)
            {
                return;
            }
            bool show = !_overlayRoot.activeSelf;
            if (show)
            {
                Camera latestCam = AvatarLocator.GetViewCamera();
                if (!AvatarLocator.IsNull(latestCam))
                {
                    ViewCam = latestCam;
                }
                // 只在模型/骨骼还没定位时 Locate；仅相机暂时为空不要重建骨骼，
                // 否则会清掉 SelectedBone/编辑基线，导致旋转轴环看起来消失。
                if (AvatarLocator.IsNull(AvatarRoot) || Bones == null || Bones.Count == 0)
                {
                    Locate();
                }
                if (Bones != null && Bones.Count > 0)
                {
                    BuildOverlay();
                    if (!EditMode)
                    {
                        SetStatus("骨骼已显示（旋转轴需进入编辑并选中骨骼）");
                    }
                    else if (!_showRings)
                    {
                        SetStatus("骨骼已显示（旋转轴已关闭，点“旋转轴”开启）");
                    }
                    else if (AvatarLocator.IsNull(SelectedBone))
                    {
                        SetStatus("骨骼已显示（选中骨骼后显示旋转轴）");
                    }
                    else
                    {
                        SetStatus("骨骼已显示");
                    }
                }
                else
                {
                    SetStatus("没有骨骼可显示");
                    return;
                }
            }
            else
            {
                _overlayRoot.SetActive(false);
                ClearOverlayImages();
            }
            RefreshTexts();
        }
private void ToggleEdit()
        {
            if (EditMode)
            {
                ExitEditMode();
            }
            else
            {
                EnterEditMode();
            }
            RefreshTexts();
        }
private void ToggleRings()
        {
            _showRings = !_showRings;
            SetStatus(_showRings ? "旋转轴: 显示" : "旋转轴: 隐藏");
        }
private void ToggleVmdLoop()
        {
            _vmdLoop = !_vmdLoop;
            SetStatus(_vmdLoop ? "VMD 循环: 开" : "VMD 循环: 关");
            if (_btnVmdLoopLabel != null)
            {
                _btnVmdLoopLabel.text = _vmdLoop ? "循环: 开" : "循环: 关";
            }
        }
private void RefreshModelList()
        {
            ClearModelButtons();
            if (_modelListRoot == null)
            {
                return;
            }
            List<Transform> roots = AvatarLocator.FindAllAvatarRoots();
            // 预计算名字，并把本地/主角排最前，其余按名字排序
            List<(Transform Root, string Name)> items = new List<(Transform, string)>();
            for (int i = 0; i < roots.Count; i++)
            {
                Transform r = roots[i];
                if (AvatarLocator.IsNull(r))
                {
                    continue;
                }
                items.Add((r, AvatarLocator.GetAvatarDisplayName(r)));
            }
            items.Sort((a, b) =>
            {
                bool la = AvatarLocator.IsLocalAvatar(a.Root);
                bool lb = AvatarLocator.IsLocalAvatar(b.Root);
                if (la != lb)
                {
                    return la ? -1 : 1;
                }
                return string.CompareOrdinal(a.Name, b.Name);
            });
            for (int i = 0; i < items.Count; i++)
            {
                Transform captured = items[i].Root;
                int slot = i;
                string name = items[i].Name;
                bool hasMotion = _modelMotions.TryGetValue(captured, out ModelMotion mm) && mm != null && (mm.HasMotionData || mm.Motion != null);
                // 名字按钮保持原宽；「同步/跟跳」按钮单独占右侧一列（见 PoseEditor.Sync.cs）
                Button b = NativeUi.CreateButton(_modelListRoot.transform, hasMotion, "ModelBtn" + slot, name, 14f, new Vector2(0f, -slot * 34f), new Vector2(ModelListWidth - 6f, 32f), () => SelectModelRoot(captured, name), out _);
                _modelButtons.Add(b.gameObject);
            }
            SyncOnModelListRefreshed(items);   // 联机同步：加同步/跟跳按钮 + 置灰
            SetStatus("已刷新模型列表: " + items.Count + " 个角色");
        }
private void ClearModelButtons()
        {
            for (int i = 0; i < _modelButtons.Count; i++)
            {
                if (!Ui.IsNull(_modelButtons[i]))
                {
                    UnityEngine.Object.Destroy(_modelButtons[i]);
                }
            }
            _modelButtons.Clear();
        }
private void ToggleModelList()
        {
            if (_modelListRoot == null)
            {
                return;
            }
            bool show = !_modelListRoot.activeSelf;
            _modelListRoot.SetActive(show);
            RelayoutDock();
            if (show)
            {
                RefreshModelList();
            }
        }
private float CanvasScale()
	{
		return ((Object)(object)_canvas != (Object)null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
	}
private bool OverPanelHeader(GameObject go, Vector2 mouse)
	{
		if ((Object)(object)go == (Object)null || !go.activeSelf)
		{
			return false;
		}
		RectTransform component = go.GetComponent<RectTransform>();
		if ((Object)(object)component == (Object)null)
		{
			return false;
		}
		float num = CanvasScale();
		float num2 = (((Transform)component).localScale.x > 0.0001f) ? ((Transform)component).localScale.x : 1f;
		float num3 = component.anchoredPosition.x * num;
		float num4 = (0f - component.anchoredPosition.y) * num;
		float num5 = component.sizeDelta.x * num * num2;
		float num6 = 32f * num * num2;
		float num7 = (float)Screen.height - mouse.y;
		return mouse.x >= num3 && mouse.x <= num3 + num5 && num7 >= num4 && num7 <= num4 + num6;
	}
private bool OverPanelRect(GameObject go, Vector2 mouse)
	{
		if ((Object)(object)go == (Object)null || !go.activeSelf)
		{
			return false;
		}
		RectTransform component = go.GetComponent<RectTransform>();
		if ((Object)(object)component == (Object)null)
		{
			return false;
		}
		return RectTransformUtility.RectangleContainsScreenPoint(component, mouse, null);
	}
private bool OverAnyPanel(Vector2 mouse)
	{
		return OverPanelRect(_pickerPanel, mouse) || OverPanelRect(_morphEditPanel, mouse) || OverPanelRect(_mapPanel, mouse) || OverPanelRect(_rtPanel, mouse) || OverPanelRect(_jointPanel, mouse) || OverPanelRect(_facePanel, mouse) || OverPanelRect(_modelListRoot, mouse) || OverPanelRect(_panel, mouse) || OverPanelRect(_dockHandleRect != null ? _dockHandleRect.gameObject : null, mouse) || OverPanelRect(_dockExitRect != null ? _dockExitRect.gameObject : null, mouse);
	}
private void HandleAllPanelDrag()
	{
		if (Input.GetMouseButtonDown(0))
		{
			Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
			GameObject[] array = new GameObject[5] { _pickerPanel, _morphEditPanel, _mapPanel, _rtPanel, _facePanel };
			for (int i = 0; i < array.Length; i++)
			{
				if (OverPanelHeader(array[i], mouse))
				{
					_dragPanelGo = array[i];
					_panelDragging = true;
					_panelDragStartMouse = mouse;
					_panelDragStartPos = array[i].GetComponent<RectTransform>().anchoredPosition;
					break;
				}
			}
		}
		if (_panelDragging && (Object)(object)_dragPanelGo != (Object)null && Input.GetMouseButton(0))
		{
			float num = CanvasScale();
			RectTransform component = _dragPanelGo.GetComponent<RectTransform>();
			Vector2 vector = new Vector2(Input.mousePosition.x, Input.mousePosition.y) - _panelDragStartMouse;
			Vector2 vector2 = _panelDragStartPos + new Vector2(vector.x / num, vector.y / num);
			float num2 = (((Transform)component).localScale.x > 0.0001f) ? ((Transform)component).localScale.x : 1f;
			float num3 = (float)Screen.width / num;
			float num4 = (float)Screen.height / num;
			float num5 = component.sizeDelta.x * num2;
			float num6 = component.sizeDelta.y * num2;
			vector2.x = Mathf.Clamp(vector2.x, 0f - (num5 - 48f), num3 - 48f);
			vector2.y = Mathf.Clamp(vector2.y, 0f - (num4 - 30f), 0f);
			component.anchoredPosition = vector2;
		}
		if (Input.GetMouseButtonUp(0))
		{
			_panelDragging = false;
			_dragPanelGo = null;
		}
	}
private void HandleDockDrag()
	{
		if ((Object)(object)_panel == (Object)null || !_panel.activeSelf || (Object)(object)_dockHandleRect == (Object)null)
		{
			_dockDragging = false;
			return;
		}
		Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
		if (Input.GetMouseButtonDown(0))
		{
			if (RectTransformUtility.RectangleContainsScreenPoint(_dockHandleRect, mouse, null))
			{
				_dockDragging = true;
				_dockDragStartMouse = mouse;
				_dockDragStartPos = _panel.GetComponent<RectTransform>().anchoredPosition;
			}
		}
		if (_dockDragging && Input.GetMouseButton(0))
		{
			float s = CanvasScale();
			RectTransform prt = _panel.GetComponent<RectTransform>();
			Vector2 delta = mouse - _dockDragStartMouse;
			Vector2 pos = _dockDragStartPos + new Vector2(delta.x / s, delta.y / s);
			float w = prt.sizeDelta.x;
			float h = prt.sizeDelta.y;
			float cw = (float)Screen.width / s;
			float ch = (float)Screen.height / s;
			// 保持面板与上方把手在屏幕内
			pos.x = Mathf.Clamp(pos.x, 0f - (w - 48f), cw - 48f);
			pos.y = Mathf.Clamp(pos.y, 0f - (h - 30f), ch - h - 48f);
			prt.anchoredPosition = pos;
		}
		if (Input.GetMouseButtonUp(0))
		{
			_dockDragging = false;
		}
	}
private void SetStatus(string s)
        {
            if (_statusText != null)
            {
                _statusText.text = s;
            }
        }
private void RefreshTexts()
        {
            if (_selText != null)
            {
                if (!AvatarLocator.IsNull(SelectedBone))
                {
                    Vector3 e = SelectedBone.localRotation.eulerAngles;
                    _selText.text = "选中: " + SelectedBone.name + "  " + e.x.ToString("0.#") + "," + e.y.ToString("0.#") + "," + e.z.ToString("0.#");
                }
                else
                {
                    _selText.text = "";
                }
            }
            if (_btnBonesLabel != null)
            {
                _btnBonesLabel.text = (_overlayRoot != null && _overlayRoot.activeSelf) ? "隐藏骨骼" : "显示骨骼";
            }
            if (_btnEditLabel != null)
            {
                _btnEditLabel.text = EditMode ? "退出编辑" : "进入编辑";
            }
            ModelMotion curMotion = CurrentMotion();
            bool hasMotionData = curMotion != null && (curMotion.HasMotionData || curMotion.Motion != null);
            if (_btnLoadMotionLabel != null)
            {
                _btnLoadMotionLabel.text = hasMotionData ? "清空动作数据" : "导入动作数据";
            }
            bool anyPlaying = false;
            bool anyUnpaused = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    if (!m.Paused) anyUnpaused = true;
                }
            }
            if (_btnVmdPlayLabel != null)
            {
                _btnVmdPlayLabel.text = anyPlaying ? "重放" : "播放";
            }
            if (_btnPauseLabel != null)
            {
                _btnPauseLabel.text = anyUnpaused ? "暂停" : (anyPlaying ? "继续" : "暂停");
            }
            if (_btnMusicPlayLabel != null)
            {
                _btnMusicPlayLabel.text = anyPlaying ? "重放" : "播放";
            }
            if (_btnMusicPauseLabel != null)
            {
                _btnMusicPauseLabel.text = anyUnpaused ? "暂停" : (anyPlaying ? "继续" : "暂停");
            }
            if (_btnLoadCameraLabel != null)
            {
                _btnLoadCameraLabel.text = HasCameraData ? "清空镜头" : "导入镜头";
            }
            if (_btnCamBindLabel != null)
            {
                _btnCamBindLabel.text = _camBindCenter ? "绑定:开" : "绑定:关";
            }
            SyncFaceInputsFromModel();
            SyncMusicVolumeUI();
        }
private static void SafeSetInputText(InputField input, string text)
	{
		if ((Object)(object)input == (Object)null)
		{
			return;
		}
		try
		{
			if (!input.isFocused && input.text != text)
			{
				input.SetTextWithoutNotify(text);
			}
		}
		catch (Exception)
		{
		}
	}
    }
}
