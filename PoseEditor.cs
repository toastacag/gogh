using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppProject.AvatarCustomScene;
using Il2CppProject.AvatarCustomScene.AvatarBlendShapeProxy;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AvatarPoseEditor
{
    /// <summary>
    /// 编辑引擎：角色定位、骨骼收集、关 Animator 摆动作（FK）、3D 旋转手柄、撤销/重做。
    /// UI 全部用 uGUI（本游戏 IMGUI 被裁剪）。
    /// </summary>
    public class PoseEditor
    {
        public Transform AvatarRoot;
        public Animator Animator;
        public Camera ViewCam;
        public List<Transform> Bones = new List<Transform>();
        public List<int> BoneParents = new List<int>();
        public Transform SelectedBone;
        public bool EditMode { get; private set; }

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
        private InputField _frameInput;
        private TextMeshProUGUI _frameTotalText;
        private int _lastShownFrame = -1;

        // 音乐同步
        private AudioSource _musicSource;
        private bool _musicLoaded;
        private bool _musicLoading;
        private bool _musicDiscardResult;
        private bool _musicPaused;
        private string _musicName = "";
        private string _musicTempPath = "";
        private float _musicOffset;              // 秒；AudioSource.time = 动作时间 + 偏移
        private float _musicVolume = 1f;
        private InputField _musicOffsetInput;
        private InputField _musicVolumeInput;
        private RectTransform _musicOffsetMinusRect;
        private RectTransform _musicOffsetPlusRect;
        private RectTransform _musicVolMinusRect;
        private RectTransform _musicVolPlusRect;
        private int _musicHoldKind;
        private float _musicHoldNextTime;
        private const float MusicHoldDelay = 0.35f;
        private const float MusicHoldRepeat = 0.06f;
        private Il2CppProject.IExternalAudioClipHandle _musicHandle;
        private Il2CppCysharp.Threading.Tasks.UniTask<Il2CppProject.IExternalAudioClipHandle> _musicLoadTask;
        private GameObject _modelListRoot;
        private readonly List<GameObject> _modelButtons = new List<GameObject>();
        private GameObject _overlayRoot;

        // overlay
        private List<Image> _boneDots;
        private List<Image> _boneInnerDots;
        private List<Image> _boneLines;
        private List<Image> _boneLinesB;
        private List<Image> _ringLines;

        private readonly Dictionary<Transform, Quaternion> _baselineRot = new Dictionary<Transform, Quaternion>();
        private readonly Dictionary<Transform, Vector3> _baselinePos = new Dictionary<Transform, Vector3>();
        private Dictionary<HumanBodyBones, Quaternion> _bindPoseLocal;

        /// <summary>大臂扭转修正（度数，绕世界 Y）：gogh 大臂 bindpose 自带约 -2.65° 扭转，MMD rest 假设 0°，这里抵消。</summary>
        private const float ArmTwistFix = 2.65f;

        private class BoneEdit
        {
            public Transform Bone;
            public Quaternion Before;
            public Quaternion After;
            public Vector3 BeforePos;
            public Vector3 AfterPos;
            public bool HasPos;
        }
        private readonly List<BoneEdit> _undo = new List<BoneEdit>();
        private readonly List<BoneEdit> _redo = new List<BoneEdit>();

        // 旋转手柄拖拽: -1 无, 0=X(红) 1=Y(绿) 2=Z(蓝), -2=方形手柄弯曲
        private int _dragAxis = -1;
        private float _dragStartAngle;
        private Quaternion _dragStartRot;
        private Vector3 _dragAxisLocal = Vector3.right;
        private Vector3 _dragAxisWorld;
        private Vector3 _dragU;
        private Vector3 _dragV;
        private Vector3 _dragBonePos;
        private Vector3 _aimTargetWorld;
        private Transform _aimUpper;
        private Transform _aimLower;
        private Transform _aimEnd;
        private Quaternion _upperStartLocalRot;
        private Quaternion _lowerStartLocalRot;
        private Quaternion _upperStartWorldRot;
        private Quaternion _lowerStartWorldRot;
        private Vector3 _poleDir = Vector3.back;

        // 面板拖动
        private bool _panelDragging;
        private GameObject _dragPanelGo;
        private Vector2 _panelDragStartMouse;
        private Vector2 _panelDragStartPos;

        // 编辑时被禁用的头像指针碰撞行为
        private readonly List<Behaviour> _disabledPointerBehaviours = new List<Behaviour>();

        private const int RingSegments = 32;
        private const float RingWorldRadius = 0.16f;
        private const float PanelScale = 1.2f;
        private const int MaxUndo = 200;

        private bool _uiBuilt;
        private bool _entryButtonCreated;
        private float _nextLocate;
        private float _nextMotionPrune;
        private float _nextEntryTry;
        private float _entryMenuReadyAt;
        private bool _showRings = true;

        // 骨骼点层显隐开关
        private bool _showBones = true;

        private Dictionary<HumanBodyBones, Transform> _boneMap;
        private string _poseDir;
        private bool _faceMapLoaded;

        // VMD 循环（面板设置）
        private bool _vmdLoop = true;

        // 每个模型一份动作状态（多模型各自加载/播放）
        private readonly Dictionary<Transform, ModelMotion> _modelMotions = new Dictionary<Transform, ModelMotion>();

        // 方形手柄（手肘/脚踝直接拖拽弯曲）
        private Dictionary<Transform, HumanBodyBones> _humanByBone;
        private Vector3 _handleBendLocal = Vector3.right;
        private static readonly HashSet<HumanBodyBones> HandleBones = new HashSet<HumanBodyBones>
        {
            HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
        };

        // ---------------- 每帧入口 ----------------

        public void Update()
        {
            if (!_uiBuilt)
            {
                // 完整 UI 在点击原生入口按钮时才构建，避免启动时截断游戏加载
                // UI 构建前只做轻量入口按钮探测：仅完整路径 GameObject.Find + 按名字查子节点，不做全局扫描/资源枚举
                if (Time.unscaledTime >= _nextEntryTry)
                {
                    _nextEntryTry = Time.unscaledTime + 1f;
                    bool exists = NativeUi.EntryButtonExistsLight();
                    _entryButtonCreated = exists;
                    if (exists)
                    {
                        _entryMenuReadyAt = 0f;
                    }
                    else if (NativeUi.MenuReadyLight())
                    {
                        if (_entryMenuReadyAt <= 0f) _entryMenuReadyAt = Time.unscaledTime + 1.5f;
                        if (Time.unscaledTime >= _entryMenuReadyAt)
                        {
                            TryCreateEntryButton(true);
                        }
                    }
                    else
                    {
                        _entryMenuReadyAt = 0f;
                    }
                }
                return;
            }
            if (Time.unscaledTime >= _nextEntryTry)
            {
                _nextEntryTry = Time.unscaledTime + 3f;
                bool exists = NativeUi.EntryButtonExistsLight();
                _entryButtonCreated = exists;
                if (!exists && NativeUi.MenuReadyLight())
                {
                    TryCreateEntryButton(true);
                }
            }
            if (Time.unscaledTime >= _nextMotionPrune)
            {
                _nextMotionPrune = Time.unscaledTime + 5f;
                PruneStaleMotions();
            }
            if (AvatarLocator.IsNull(AvatarRoot) && Time.unscaledTime >= _nextLocate)
            {
                _nextLocate = Time.unscaledTime + 2f;
                Locate();
            }
            HandlePanelDrag();
            HandleMusicHold();
            HandleOverlayInput();
            HandleKeys();
            TickMusicLoad();
            TickVmdPlayback();
#if APE_DEBUG
            if (Input.GetKeyDown(KeyCode.F11))
            {
                DumpCurrentFrameLog();
            }
#endif
        }

        public void LateUpdate()
        {
            UpdateOverlay();
        }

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

                // 面板（左上角，竖排版）
                _panel = Ui.CreateUIObject("Panel", _uiRoot.transform);
                RectTransform prt = _panel.GetComponent<RectTransform>();
                prt.anchorMin = new Vector2(0f, 1f);
                prt.anchorMax = new Vector2(0f, 1f);
                prt.pivot = new Vector2(0f, 1f);
                prt.anchoredPosition = new Vector2(20f, -20f);
                prt.sizeDelta = new Vector2(260f, 580f);
                // 整体放大 1.2 倍（面板、按钮、文字、下拉列表一起缩放）
                prt.localScale = new Vector3(PanelScale, PanelScale, 1f);
                Image pimg = _panel.AddComponent<Image>();
                Sprite bg = NativeUi.BgSprite();
                if (bg != null)
                {
                    pimg.sprite = bg;
                    pimg.type = Image.Type.Sliced;
                    pimg.pixelsPerUnitMultiplier = 2f;
                    pimg.color = Color.white;
                }
                else
                {
                    pimg.sprite = Ui.White();
                    pimg.color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
                }

                Color colTitle = Color.white;
                Color colDim = new Color(0.76f, 0.82f, 0.88f, 1f);

                NativeUi.CreateButton(_panel.transform, false, "BtnExit", "X", 14, new Vector2(14f, -10f), new Vector2(26f, 22f), () => ExitFromPanel(), out _);
                NativeUi.CreateLabel(_panel.transform, "Title", "AvatarPoseEditor", 17, new Vector2(44f, -10f), new Vector2(202f, 22f), colTitle, TextAlignmentOptions.Left);
                _statusText = NativeUi.CreateLabel(_panel.transform, "Status", "待机", 12, new Vector2(14f, -34f), new Vector2(232f, 30f), colDim, TextAlignmentOptions.Left);
                _selText = NativeUi.CreateLabel(_panel.transform, "Sel", "", 11, new Vector2(14f, -66f), new Vector2(232f, 14f), colDim, TextAlignmentOptions.Left);

                // ---------- 帧导航 ----------
                TextMeshProUGUI navFirstLabel, navPrevLabel, navNextLabel, navLastLabel;
                NativeUi.CreateButton(_panel.transform, false, "BtnFirst", "|<", 12, new Vector2(14f, -84f), new Vector2(30f, 24f), () => SeekFirst(), out navFirstLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnPrev", "<", 12, new Vector2(48f, -84f), new Vector2(26f, 24f), () => SeekBy(-1), out navPrevLabel);
                _frameInput = Ui.CreateInputField("FrameInput", _panel.transform, "0", 12, new Vector2(78f, -84f), new Vector2(52f, 24f), OnFrameInputEnd);
                _frameTotalText = NativeUi.CreateLabel(_panel.transform, "FrameTotal", "/ 0", 11, new Vector2(134f, -84f), new Vector2(46f, 24f), colDim, TextAlignmentOptions.Left);
                NativeUi.CreateButton(_panel.transform, false, "BtnNext", ">", 12, new Vector2(184f, -84f), new Vector2(26f, 24f), () => SeekBy(1), out navNextLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnLast", ">|", 12, new Vector2(214f, -84f), new Vector2(32f, 24f), () => SeekLast(), out navLastLabel);
                // 帧导航四个按钮的线条加粗约 2 倍
                NativeUi.ThickenLabel(navFirstLabel, 0.5f);
                NativeUi.ThickenLabel(navPrevLabel, 0.5f);
                NativeUi.ThickenLabel(navNextLabel, 0.5f);
                NativeUi.ThickenLabel(navLastLabel, 0.5f);

                // ---------- 模型操作 ----------
                NativeUi.CreateLabel(_panel.transform, "M1", "模型操作", 13, new Vector2(14f, -116f), new Vector2(232f, 16f), colDim, TextAlignmentOptions.Left);
                NativeUi.CreateButton(_panel.transform, false, "BtnSelectModel", "选择模型", 13, new Vector2(14f, -136f), new Vector2(232f, 26f), () => ToggleModelList(), out _btnSelectModelLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnEdit", "进入编辑", 13, new Vector2(14f, -166f), new Vector2(232f, 26f), () => ToggleEdit(), out _btnEditLabel);
                _modelListRoot = Ui.CreateUIObject("ModelList", _panel.transform);
                RectTransform mlr = _modelListRoot.GetComponent<RectTransform>();
                mlr.anchorMin = new Vector2(0f, 1f);
                mlr.anchorMax = new Vector2(0f, 1f);
                mlr.pivot = new Vector2(0f, 1f);
                mlr.anchoredPosition = new Vector2(246f, -136f);
                mlr.sizeDelta = new Vector2(232f, 150f);
                _modelListRoot.SetActive(false);

                // ---------- 骨骼操作 ----------
                NativeUi.CreateLabel(_panel.transform, "M2", "骨骼操作", 13, new Vector2(14f, -200f), new Vector2(232f, 16f), colDim, TextAlignmentOptions.Left);
                NativeUi.CreateButton(_panel.transform, false, "BtnRings", "旋转轴", 13, new Vector2(14f, -220f), new Vector2(70f, 26f), () => ToggleRings(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnBones", "显示骨骼", 13, new Vector2(92f, -220f), new Vector2(70f, 26f), () => ToggleBones(), out _btnBonesLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnReset", "复位所有", 13, new Vector2(170f, -220f), new Vector2(70f, 26f), () => ResetAllPose(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnRedo", "重做", 13, new Vector2(14f, -250f), new Vector2(70f, 26f), () => Redo(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnUndo", "撤销", 13, new Vector2(92f, -250f), new Vector2(70f, 26f), () => Undo(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnTpose", "T-pose", 13, new Vector2(170f, -250f), new Vector2(70f, 26f), () => ApplyBindPose(), out _);

                // ---------- 播放 ----------
                NativeUi.CreateLabel(_panel.transform, "M3", "播放", 13, new Vector2(14f, -284f), new Vector2(232f, 16f), colDim, TextAlignmentOptions.Left);
                NativeUi.CreateButton(_panel.transform, true, "BtnLoadMotion", "导入动作数据", 13, new Vector2(14f, -304f), new Vector2(232f, 26f), () => ToggleMotionData(), out _btnLoadMotionLabel);
                NativeUi.CreateButton(_panel.transform, true, "BtnPlay", "播放", 13, new Vector2(14f, -334f), new Vector2(112f, 26f), () => ToggleReplay(), out _btnVmdPlayLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnPause", "暂停", 13, new Vector2(134f, -334f), new Vector2(112f, 26f), () => TogglePause(), out _btnPauseLabel);
                NativeUi.CreateButton(_panel.transform, false, "BtnVmdLoop", "循环: 开", 13, new Vector2(14f, -364f), new Vector2(232f, 26f), () => ToggleVmdLoop(), out _btnVmdLoopLabel);

                // ---------- 音乐（同步播放） ----------
                NativeUi.CreateButton(_panel.transform, false, "BtnLoadMusic", "导入音乐", 13, new Vector2(14f, -394f), new Vector2(112f, 26f), () => ImportMusic(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnClearMusic", "清除音乐", 13, new Vector2(134f, -394f), new Vector2(112f, 26f), () => ClearMusic(), out _);
                NativeUi.CreateLabel(_panel.transform, "M4", "音乐微调", 13, new Vector2(14f, -424f), new Vector2(232f, 16f), colDim, TextAlignmentOptions.Left);
                Button offMinus = NativeUi.CreateButton(_panel.transform, false, "BtnMusicOffsetMinus", "-", 13, new Vector2(14f, -444f), new Vector2(34f, 26f), null, out _);
                _musicOffsetMinusRect = offMinus.GetComponent<RectTransform>();
                NativeUi.CreateLabel(_panel.transform, "MusicOffsetLabel", "偏移", 12, new Vector2(52f, -444f), new Vector2(36f, 26f), colDim, TextAlignmentOptions.Left);
                _musicOffsetInput = Ui.CreateInputField("MusicOffsetInput", _panel.transform, _musicOffset.ToString("0.00"), 12, new Vector2(90f, -444f), new Vector2(64f, 26f), OnMusicOffsetInputEnd);
                if (_musicOffsetInput.placeholder != null) _musicOffsetInput.placeholder.GetComponent<Text>().text = "0.00";
                NativeUi.CreateLabel(_panel.transform, "MusicOffsetUnit", "s", 12, new Vector2(156f, -444f), new Vector2(16f, 26f), colDim, TextAlignmentOptions.Left);
                Button offPlus = NativeUi.CreateButton(_panel.transform, false, "BtnMusicOffsetPlus", "+", 13, new Vector2(196f, -444f), new Vector2(36f, 26f), null, out _);
                _musicOffsetPlusRect = offPlus.GetComponent<RectTransform>();
                Button volMinus = NativeUi.CreateButton(_panel.transform, false, "BtnMusicVolMinus", "-", 13, new Vector2(14f, -474f), new Vector2(34f, 26f), null, out _);
                _musicVolMinusRect = volMinus.GetComponent<RectTransform>();
                NativeUi.CreateLabel(_panel.transform, "MusicVolumeLabel", "音量", 12, new Vector2(52f, -474f), new Vector2(36f, 26f), colDim, TextAlignmentOptions.Left);
                _musicVolumeInput = Ui.CreateInputField("MusicVolumeInput", _panel.transform, Mathf.RoundToInt(_musicVolume * 100f).ToString(), 12, new Vector2(90f, -474f), new Vector2(58f, 26f), OnMusicVolumeInputEnd);
                if (_musicVolumeInput.placeholder != null) _musicVolumeInput.placeholder.GetComponent<Text>().text = "100";
                NativeUi.CreateLabel(_panel.transform, "MusicVolumeUnit", "%", 12, new Vector2(150f, -474f), new Vector2(16f, 26f), colDim, TextAlignmentOptions.Left);
                Button volPlus = NativeUi.CreateButton(_panel.transform, false, "BtnMusicVolPlus", "+", 13, new Vector2(196f, -474f), new Vector2(36f, 26f), null, out _);
                _musicVolPlusRect = volPlus.GetComponent<RectTransform>();
                NativeUi.CreateButton(_panel.transform, false, "BtnFacePanel", "表情编辑", 13, new Vector2(14f, -504f), new Vector2(232f, 26f), () => ToggleFacePanel(), out _);
                NativeUi.CreateButton(_panel.transform, false, "BtnMapPanel", "映射比例调试", 13, new Vector2(14f, -534f), new Vector2(232f, 26f), () => ToggleMapPanel(), out _);
                BuildFacePanel();
                BuildMapPanel();

                RefreshFrameDisplay();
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
                ResetAllFaces();
                if (_overlayRoot != null)
                {
                    _overlayRoot.SetActive(false);
                    ClearOverlayImages();
                }
                if (_facePanel != null) _facePanel.SetActive(false);
                if (_mapPanel != null) _mapPanel.SetActive(false);
                if (_morphEditPanel != null) _morphEditPanel.SetActive(false);
                if (_pickerPanel != null) _pickerPanel.SetActive(false);
                if (_panel != null)
                {
                    _panel.SetActive(false);
                }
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
                Button btn = NativeUi.AddEntryButton("摆姿势", () => OpenPanelFromEntry(), light);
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
            int idx = 0;
            for (int i = 0; i < roots.Count; i++)
            {
                Transform r = roots[i];
                if (AvatarLocator.IsNull(r))
                {
                    continue;
                }
                string name = AvatarLocator.GetAvatarDisplayName(r);
                Transform captured = r;
                int slot = idx;
                GameObject b = Ui.CreateButton("ModelBtn" + slot, _modelListRoot.transform, name, 12, new Vector2(0f, -slot * 30f), new Vector2(220f, 26f), () => SelectModelRoot(captured, name));
                _modelButtons.Add(b);
                idx++;
            }
            SetStatus("已刷新模型列表: " + idx + " 个角色");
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
            if (show)
            {
                RefreshModelList();
            }
        }

        // ---------------- overlay ----------------

        private Image CreateOverlayImage(string name, Transform parent, Sprite sprite, Vector2 size)
        {
            GameObject go = Ui.CreateUIObject(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        private void BuildOverlay()
        {
            ClearOverlayImages();
            _overlayRoot.SetActive(true);
            int n = Bones.Count;
            _boneDots = new List<Image>(n);
            _boneInnerDots = new List<Image>(n);
            _boneLines = new List<Image>(n);
            _boneLinesB = new List<Image>(n);
            for (int i = 0; i < n; i++)
            {
                Sprite dotSprite = IsHandleBone(Bones[i]) ? Ui.Square() : Ui.Ring();
                Image dot = CreateOverlayImage("BoneDot", _overlayRoot.transform, dotSprite, new Vector2(18f, 18f));
                _boneDots.Add(dot);
                Image inner = CreateOverlayImage("BoneDotInner", _overlayRoot.transform, Ui.Ring(), new Vector2(10f, 10f));
                _boneInnerDots.Add(inner);
                if (BoneParents[i] >= 0)
                {
                    _boneLines.Add(CreateOverlayImage("BoneLine", _overlayRoot.transform, Ui.White(), new Vector2(2f, 2f)));
                    _boneLinesB.Add(CreateOverlayImage("BoneLineB", _overlayRoot.transform, Ui.White(), new Vector2(2f, 2f)));
                }
                else
                {
                    _boneLines.Add(null);
                    _boneLinesB.Add(null);
                }
            }
            _ringLines = new List<Image>(RingSegments * 3);
            for (int i = 0; i < RingSegments * 3; i++)
            {
                Image rl = CreateOverlayImage("RingLine", _overlayRoot.transform, Ui.White(), new Vector2(2f, 2f));
                rl.gameObject.SetActive(false);
                _ringLines.Add(rl);
            }
        }

        private void ClearOverlayImages()
        {
            if (_boneDots != null)
            {
                foreach (Image d in _boneDots)
                {
                    if (!Ui.IsNull(d))
                    {
                        UnityEngine.Object.Destroy(d.gameObject);
                    }
                }
            }
            if (_boneInnerDots != null)
            {
                foreach (Image d in _boneInnerDots)
                {
                    if (!Ui.IsNull(d))
                    {
                        UnityEngine.Object.Destroy(d.gameObject);
                    }
                }
            }
            if (_boneLines != null)
            {
                foreach (Image l in _boneLines)
                {
                    if (!Ui.IsNull(l))
                    {
                        UnityEngine.Object.Destroy(l.gameObject);
                    }
                }
            }
            if (_boneLinesB != null)
            {
                foreach (Image l in _boneLinesB)
                {
                    if (!Ui.IsNull(l))
                    {
                        UnityEngine.Object.Destroy(l.gameObject);
                    }
                }
            }
            if (_ringLines != null)
            {
                foreach (Image r in _ringLines)
                {
                    if (!Ui.IsNull(r)) UnityEngine.Object.Destroy(r.gameObject);
                }
            }
            _boneDots = null;
            _boneInnerDots = null;
            _boneLines = null;
            _boneLinesB = null;
            _ringLines = null;
        }

        private Vector2 WorldToAnchored(Vector2 worldPixel)
        {
            float s = (_canvas != null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
            return new Vector2((worldPixel.x - (float)Screen.width * 0.5f) / s, (worldPixel.y - (float)Screen.height * 0.5f) / s);
        }

        private static void SetLine(Image line, Vector2 a, Vector2 b, float thickness = 2.5f)
        {
            Vector2 d = b - a;
            RectTransform rt = line.rectTransform;
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(d.magnitude, thickness);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        private void ComputeRings(out Vector2 center, out Vector3[] axes, out Vector2[] pts, out bool[] vis)
        {
            center = Vector2.zero;
            axes = new Vector3[3];
            pts = new Vector2[RingSegments * 3];
            vis = new bool[RingSegments * 3];
            if (AvatarLocator.IsNull(SelectedBone))
            {
                return;
            }
            Vector3 sp = ViewCam.WorldToScreenPoint(SelectedBone.position);
            if (sp.z <= 0.05f)
            {
                return;
            }
            center = new Vector2(sp.x, sp.y);
            Vector3 bonePos = SelectedBone.position;
            Vector3 camFwd = ViewCam.transform.forward;
            Vector3[] locals = { Vector3.right, Vector3.up, Vector3.forward };
            for (int a = 0; a < 3; a++)
            {
                Vector3 axis = (SelectedBone.rotation * locals[a]).normalized;
                axes[a] = axis;
                Vector3 u = Vector3.Cross(axis, camFwd);
                if (u.sqrMagnitude < 0.0001f)
                {
                    u = Vector3.Cross(axis, Vector3.up);
                }
                u = u.normalized;
                Vector3 v = Vector3.Cross(axis, u).normalized;
                for (int s = 0; s < RingSegments; s++)
                {
                    float ang = (float)s / (float)RingSegments * Mathf.PI * 2f;
                    Vector3 wp = bonePos + (u * Mathf.Cos(ang) + v * Mathf.Sin(ang)) * RingWorldRadius;
                    Vector3 p = ViewCam.WorldToScreenPoint(wp);
                    int idx = a * RingSegments + s;
                    vis[idx] = p.z > 0.05f && p.x >= 0f && p.x <= (float)Screen.width && p.y >= 0f && p.y <= (float)Screen.height;
                    pts[idx] = new Vector2(p.x, p.y);
                }
            }
        }

        private void DrawRings(Vector2[] pts, bool[] vis)
        {
            for (int a = 0; a < 3; a++)
            {
                Color c = a == 0 ? new Color(1f, 0.35f, 0.35f, 0.9f) : (a == 1 ? new Color(0.4f, 1f, 0.45f, 0.9f) : new Color(0.4f, 0.6f, 1f, 0.9f));
                for (int s = 0; s < RingSegments; s++)
                {
                    int s2 = (s + 1) % RingSegments;
                    int i1 = a * RingSegments + s;
                    int i2 = a * RingSegments + s2;
                    Image line = _ringLines[i1];
                    if (vis[i1] && vis[i2])
                    {
                        line.gameObject.SetActive(true);
                        SetLine(line, WorldToAnchored(pts[i1]), WorldToAnchored(pts[i2]), 5f);
                        line.color = c;
                    }
                    else
                    {
                        line.gameObject.SetActive(false);
                    }
                }
            }
        }

        private void HideRings()
        {
            if (_ringLines == null)
            {
                return;
            }
            foreach (Image r in _ringLines)
            {
                if (!Ui.IsNull(r))
                {
                    r.gameObject.SetActive(false);
                }
            }
        }

        private void UpdateOverlay()
        {
            if (_overlayRoot == null || !_overlayRoot.activeSelf || _boneDots == null)
            {
                return;
            }
            if (!_showBones)
            {
                HideAllBones();
                return;
            }
            // 游戏切镜头/切场景后 ViewCam 可能为空或已换相机；不刷新会让所有骨骼点停在
            // BuildOverlay 时的初始中心位置，表现为“骨骼缩成屏幕中间一团”。
            Camera latestCam = AvatarLocator.GetViewCamera();
            if (!AvatarLocator.IsNull(latestCam))
            {
                ViewCam = latestCam;
            }
            if (AvatarLocator.IsNull(ViewCam) || AvatarLocator.IsNull(AvatarRoot) || Bones == null)
            {
                HideAllBones();
                return;
            }
            int n = _boneDots.Count;
            Vector2[] an = new Vector2[n];
            bool[] ok = new bool[n];

            // 第一遍：投影所有骨骼（外圈圆环 + 内点）
            for (int i = 0; i < n; i++)
            {
                Transform b = Bones[i];
                Image dot = _boneDots[i];
                if (AvatarLocator.IsNull(b) || Ui.IsNull(dot))
                {
                    continue;
                }
                Vector3 sp = ViewCam.WorldToScreenPoint(b.position);
                ok[i] = sp.z > 0.05f && sp.x >= 0f && sp.x <= (float)Screen.width && sp.y >= 0f && sp.y <= (float)Screen.height;
                if (!ok[i])
                {
                    dot.enabled = false;
                    if (_boneInnerDots != null && i < _boneInnerDots.Count && !Ui.IsNull(_boneInnerDots[i]))
                    {
                        _boneInnerDots[i].enabled = false;
                    }
                    continue;
                }
                dot.enabled = true;
                an[i] = WorldToAnchored(new Vector2(sp.x, sp.y));
                dot.rectTransform.anchoredPosition = an[i];
                Color c = (b == SelectedBone) ? new Color(1f, 0.9f, 0.2f, 1f) : (IsHandleBone(b) ? new Color(1f, 0.45f, 0.1f, 1f) : new Color(0.1f, 0.6f, 1f, 1f));
                dot.color = c;
                if (_boneInnerDots != null && i < _boneInnerDots.Count && !Ui.IsNull(_boneInnerDots[i]))
                {
                    _boneInnerDots[i].enabled = true;
                    _boneInnerDots[i].rectTransform.anchoredPosition = an[i];
                    _boneInnerDots[i].color = c;
                }
            }

            // 第二遍：画父子连线（双线箭头：从父骨两侧汇到子骨，尖端指向子骨，还原 FreeAccessory）
            for (int i = 0; i < n; i++)
            {
                Image line = _boneLines[i];
                Image lineB = (_boneLinesB != null && i < _boneLinesB.Count) ? _boneLinesB[i] : null;
                if (Ui.IsNull(line))
                {
                    continue;
                }
                int p = BoneParents[i];
                if (p >= 0 && ok[p] && ok[i])
                {
                    Vector2 a = an[p];
                    Vector2 bb = an[i];
                    Vector2 d = bb - a;
                    if (d.sqrMagnitude < 0.01f)
                    {
                        line.enabled = false;
                        if (!Ui.IsNull(lineB)) lineB.enabled = false;
                        continue;
                    }
                    Vector2 nrm = new Vector2(-d.y, d.x).normalized;
                    bool sel = Bones[i] == SelectedBone || Bones[p] == SelectedBone;
                    bool hdl = IsHandleBone(Bones[i]) || IsHandleBone(Bones[p]);
                    Color lc = sel ? new Color(1f, 0.9f, 0.2f, 0.9f) : (hdl ? new Color(1f, 0.45f, 0.1f, 0.9f) : new Color(0.1f, 0.6f, 1f, 0.9f));
                    line.enabled = true;
                    line.color = lc;
                    SetLine(line, a + nrm * 7f, bb);
                    if (!Ui.IsNull(lineB))
                    {
                        lineB.enabled = true;
                        lineB.color = lc;
                        SetLine(lineB, a - nrm * 7f, bb);
                    }
                }
                else
                {
                    line.enabled = false;
                    if (!Ui.IsNull(lineB)) lineB.enabled = false;
                }
            }

            // 旋转手柄（3D 轴环）
            if (EditMode && !AvatarLocator.IsNull(SelectedBone) && _showRings)
            {
                ComputeRings(out Vector2 center, out Vector3[] axes, out Vector2[] pts, out bool[] vis);
                DrawRings(pts, vis);
            }
            else
            {
                HideRings();
            }
        }

        // ---------------- 输入 ----------------

        private void HandleOverlayInput()
        {
            if (_overlayRoot == null || !_overlayRoot.activeSelf)
            {
                _dragAxis = -1;
                return;
            }
            if (AvatarLocator.IsNull(ViewCam) || AvatarLocator.IsNull(AvatarRoot) || Bones == null || Bones.Count == 0)
            {
                return;
            }
            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            bool hasSel = !AvatarLocator.IsNull(SelectedBone);
            Vector2 center = Vector2.zero;
            bool centerOk = false;
            if (hasSel)
            {
                Vector3 sp = ViewCam.WorldToScreenPoint(SelectedBone.position);
                centerOk = sp.z > 0f && sp.x >= 0f && sp.x <= (float)Screen.width && sp.y >= 0f && sp.y <= (float)Screen.height;
                center = new Vector2(sp.x, sp.y);
            }

            if (Input.GetMouseButtonDown(0))
            {
                if (OverPanel(mouse))
                {
                    return;
                }
                if (EditMode && hasSel && centerOk && _showRings)
                {
                    int axis = PickRing(mouse);
                    if (axis >= 0)
                    {
                        _dragAxis = axis;
                        StartRotationDrag(mouse, SelectedBone, axis == 0 ? Vector3.right : (axis == 1 ? Vector3.up : Vector3.forward));
                        return;
                    }
                }
                Transform hit = PickBone(mouse);
                if (!AvatarLocator.IsNull(hit))
                {
                    SelectedBone = hit;
                    Vector3 hsp = ViewCam.WorldToScreenPoint(hit.position);
                    if (EditMode && IsHandleBone(hit) && hsp.z > 0.05f)
                    {
                        _dragAxis = -2;
                        StartAimDrag(mouse, hit);
                        SetStatus("拖拽弯曲: " + hit.name);
                    }
                    else
                    {
                        SetStatus("选中骨骼: " + hit.name);
                    }
                    RefreshTexts();
                }
            }
            else if (_dragAxis >= 0 && hasSel)
            {
                if (Input.GetMouseButton(0))
                {
                    float cur = RingAngleAt(mouse, _dragBonePos, _dragU, _dragV);
                    float delta = Mathf.DeltaAngle(_dragStartAngle, cur);
                    SelectedBone.localRotation = _dragStartRot * Quaternion.AngleAxis(delta, _dragAxisLocal);
                }
                if (Input.GetMouseButtonUp(0))
                {
                    PushEdit(SelectedBone, _dragStartRot, SelectedBone.localRotation);
                    _dragAxis = -1;
                }
            }
            else if (_dragAxis == -2 && hasSel)
            {
                if (Input.GetMouseButton(0))
                {
                    AimHandleDrag(mouse);
                }
                if (Input.GetMouseButtonUp(0))
                {
                    if (!AvatarLocator.IsNull(_aimUpper))
                    {
                        PushEdit(_aimUpper, _upperStartLocalRot, _aimUpper.localRotation);
                    }
                    if (!AvatarLocator.IsNull(_aimLower))
                    {
                        PushEdit(_aimLower, _lowerStartLocalRot, _aimLower.localRotation);
                    }
                    _dragAxis = -1;
                }
            }
        }

        private static bool TextInputFocused()
        {
            if (EventSystem.current == null)
            {
                return false;
            }
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            return selected != null && (selected.GetComponent<InputField>() != null || selected.GetComponent<TMP_InputField>() != null);
        }

        private void HandleKeys()
        {
            if (!EditMode || AvatarLocator.IsNull(SelectedBone) || TextInputFocused())
            {
                return;
            }
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float step = shift ? 1f : 5f;
            Vector3 axis = Vector3.zero;
            if (Input.GetKeyDown(KeyCode.Q)) axis = Vector3.right;
            else if (Input.GetKeyDown(KeyCode.E)) axis = Vector3.left;
            else if (Input.GetKeyDown(KeyCode.A)) axis = Vector3.up;
            else if (Input.GetKeyDown(KeyCode.D)) axis = Vector3.down;
            else if (Input.GetKeyDown(KeyCode.Z)) axis = Vector3.forward;
            else if (Input.GetKeyDown(KeyCode.C)) axis = Vector3.back;
            if (axis != Vector3.zero)
            {
                Quaternion before = SelectedBone.localRotation;
                SelectedBone.Rotate(axis, step, Space.Self);
                PushEdit(SelectedBone, before, SelectedBone.localRotation);
                RefreshTexts();
            }
            if (Input.GetKeyDown(KeyCode.R))
            {
                ResetAllPose();
            }
        }

        private bool PointerOverRect(RectTransform rt, Vector2 screenPoint)
        {
            return rt != null && RectTransformUtility.RectangleContainsScreenPoint(rt, screenPoint, null);
        }

        private void ApplyMusicHoldStep(int kind)
        {
            if (kind == 1) AdjustMusicOffset(-0.05f);
            else if (kind == 2) AdjustMusicOffset(0.05f);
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

        private void HandlePanelDrag()
        {
            if (_panel == null || !_panel.activeSelf)
            {
                _panelDragging = false;
                _dragPanelGo = null;
                return;
            }
            Vector2 mouse = new Vector2(Input.mousePosition.x, Input.mousePosition.y);
            if (Input.GetMouseButtonDown(0))
            {
                GameObject dragGo = null;
                if (OverPanelHeader(_pickerPanel, mouse)) dragGo = _pickerPanel;
                else if (OverPanelHeader(_morphEditPanel, mouse)) dragGo = _morphEditPanel;
                else if (OverPanelHeader(_mapPanel, mouse)) dragGo = _mapPanel;
                else if (OverPanelHeader(_facePanel, mouse)) dragGo = _facePanel;
                else if (OverPanelTitle(mouse)) dragGo = _panel;
                if (dragGo != null)
                {
                    _panelDragging = true;
                    _dragPanelGo = dragGo;
                    _panelDragStartMouse = mouse;
                    _panelDragStartPos = dragGo.GetComponent<RectTransform>().anchoredPosition;
                }
            }
            if (_panelDragging && Input.GetMouseButton(0) && _dragPanelGo != null)
            {
                float s = (_canvas != null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
                RectTransform rt = _dragPanelGo.GetComponent<RectTransform>();
                Vector2 delta = mouse - _panelDragStartMouse;
                rt.anchoredPosition = _panelDragStartPos + new Vector2(delta.x / s, delta.y / s);
            }
            if (Input.GetMouseButtonUp(0))
            {
                _panelDragging = false;
                _dragPanelGo = null;
            }
        }

        private bool OverPanelHeader(GameObject go, Vector2 mouse)
        {
            if (go == null || !go.activeSelf)
            {
                return false;
            }
            RectTransform rt = go.GetComponent<RectTransform>();
            if (rt == null)
            {
                return false;
            }
            float s = (_canvas != null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
            float ps = (rt.localScale.x > 0.0001f) ? rt.localScale.x : 1f;
            float left = rt.anchoredPosition.x * s;
            float top = -rt.anchoredPosition.y * s;
            float w = rt.sizeDelta.x * s * ps;
            float my = (float)Screen.height - mouse.y;
            return mouse.x >= left && mouse.x <= left + w && my >= top && my <= top + 32f * s * ps;
        }

        private bool OverPanelTitle(Vector2 mouse)
        {
            if (_panel == null || !_panel.activeSelf)
            {
                return false;
            }
            float s = (_canvas != null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
            RectTransform rt = _panel.GetComponent<RectTransform>();
            float ps = (rt.localScale.x > 0.0001f) ? rt.localScale.x : 1f;
            float left = rt.anchoredPosition.x * s;
            float top = -rt.anchoredPosition.y * s;
            float w = rt.sizeDelta.x * s * ps;
            float my = (float)Screen.height - mouse.y;
            return mouse.x >= left && mouse.x <= left + w && my >= top && my <= top + 28f * s * ps;
        }

        private static readonly string[] BlockedInteractionTypes = new string[]
        {
            "PointerCollisionEventProvideBehaviour",
            "AvatarDragHandleObjectView",
            "AvatarTapChangeAnimationBehaviour",
        };

        private void DisableAvatarPointer()
        {
            EnableAvatarPointer();
            try
            {
                Il2CppArrayBase<MonoBehaviour> all = Resources.FindObjectsOfTypeAll<MonoBehaviour>();
                for (int i = 0; i < all.Length; i++)
                {
                    MonoBehaviour mb = all[i];
                    if (AvatarLocator.IsNull(mb) || !mb.enabled)
                    {
                        continue;
                    }
                    string tn = GameReflect.GetTrueTypeName(mb);
                    for (int j = 0; j < BlockedInteractionTypes.Length; j++)
                    {
                        if (tn.IndexOf(BlockedInteractionTypes[j], StringComparison.Ordinal) >= 0)
                        {
                            mb.enabled = false;
                            _disabledPointerBehaviours.Add(mb);
                            break;
                        }
                    }
                }
                Log.Msg("[AvatarPoseEditor] 已禁用头像拖拽/点击 " + _disabledPointerBehaviours.Count + " 个");
            }
            catch (Exception ex)
            {
                Log.Warning("[AvatarPoseEditor] 禁用头像交互失败: " + ex.Message);
            }
        }

        private void EnableAvatarPointer()
        {
            foreach (Behaviour b in _disabledPointerBehaviours)
            {
                if (!AvatarLocator.IsNull(b))
                {
                    b.enabled = true;
                }
            }
            _disabledPointerBehaviours.Clear();
        }

        private bool OverPanelRect(GameObject go, Vector2 mouse)
        {
            if (go == null || !go.activeSelf)
            {
                return false;
            }
            RectTransform rt = go.GetComponent<RectTransform>();
            if (rt == null)
            {
                return false;
            }
            float s = (_canvas != null && _canvas.scaleFactor > 0.0001f) ? _canvas.scaleFactor : 1f;
            float ps = (rt.localScale.x > 0.0001f) ? rt.localScale.x : 1f;
            float left = rt.anchoredPosition.x * s;
            float top = -rt.anchoredPosition.y * s;
            float w = rt.sizeDelta.x * s * ps;
            float h = rt.sizeDelta.y * s * ps;
            float my = (float)Screen.height - mouse.y;
            return mouse.x >= left && mouse.x <= left + w && my >= top && my <= top + h;
        }

        private bool OverPanel(Vector2 mouse)
        {
            return OverPanelRect(_facePanel, mouse)
                || OverPanelRect(_mapPanel, mouse)
                || OverPanelRect(_morphEditPanel, mouse)
                || OverPanelRect(_pickerPanel, mouse)
                || OverPanelRect(_panel, mouse);
        }

        private int PickRing(Vector2 mouse)
        {
            ComputeRings(out Vector2 center, out Vector3[] axes, out Vector2[] pts, out bool[] vis);
            int best = -1;
            float bestD = 14f;
            for (int a = 0; a < 3; a++)
            {
                for (int s = 0; s < RingSegments; s++)
                {
                    int idx = a * RingSegments + s;
                    if (!vis[idx])
                    {
                        continue;
                    }
                    float d = Vector2.Distance(mouse, pts[idx]);
                    if (d < bestD)
                    {
                        bestD = d;
                        best = a;
                    }
                }
            }
            return best;
        }

        private Transform PickBone(Vector2 mouse)
        {
            float best = 24f;
            Transform hit = null;
            for (int i = 0; i < Bones.Count; i++)
            {
                Transform b = Bones[i];
                if (AvatarLocator.IsNull(b))
                {
                    continue;
                }
                Vector3 sp = ViewCam.WorldToScreenPoint(b.position);
                if (sp.z <= 0f || sp.x < 0f || sp.x > (float)Screen.width || sp.y < 0f || sp.y > (float)Screen.height)
                {
                    continue;
                }
                float d = Vector2.Distance(mouse, new Vector2(sp.x, sp.y));
                if (d < best)
                {
                    best = d;
                    hit = b;
                }
            }
            return hit;
        }

        // ---------------- 定位与骨骼 ----------------

        public void Locate()
        {
            ViewCam = AvatarLocator.GetViewCamera();
            AvatarRoot = AvatarLocator.FindLocalAvatarRoot();
            if (!AvatarLocator.IsNull(AvatarRoot))
            {
                Animator = AvatarLocator.GetAnimator(AvatarRoot);
                RebuildBones();
                if (_overlayRoot != null && _overlayRoot.activeSelf)
                {
                    BuildOverlay();
                }
                SetStatus("已定位: " + AvatarRoot.name + "，骨骼 " + Bones.Count + " 根");
            }
            else
            {
                SetStatus("未找到本地角色 (进房间/捏人界面后重试)");
            }
            RefreshTexts();
        }

        private void RebuildBones()
        {
            Bones = AvatarLocator.CollectBones(Animator, AvatarRoot);
            BoneParents = new List<int>(Bones.Count);
            Dictionary<Transform, int> map = new Dictionary<Transform, int>();
            for (int i = 0; i < Bones.Count; i++)
            {
                if (!AvatarLocator.IsNull(Bones[i]))
                {
                    map[Bones[i]] = i;
                }
            }
            for (int i = 0; i < Bones.Count; i++)
            {
                Transform b = Bones[i];
                int idx = -1;
                if (!AvatarLocator.IsNull(b))
                {
                    Transform p = b.parent;
                    while (!AvatarLocator.IsNull(p))
                    {
                        if (map.TryGetValue(p, out idx))
                        {
                            break;
                        }
                        p = p.parent;
                    }
                }
                BoneParents.Add(idx);
            }

            _boneMap = new Dictionary<HumanBodyBones, Transform>();
            if (!AvatarLocator.IsNull(Animator) && Animator.isHuman)
            {
                foreach (HumanBodyBones hb in Enum.GetValues(typeof(HumanBodyBones)))
                {
                    if (hb == HumanBodyBones.LastBone)
                    {
                        continue;
                    }
                    Transform t = Animator.GetBoneTransform(hb);
                    if (!AvatarLocator.IsNull(t))
                    {
                        _boneMap[hb] = t;
                    }
                }
            }

            _humanByBone = new Dictionary<Transform, HumanBodyBones>();
            foreach (KeyValuePair<HumanBodyBones, Transform> kv in _boneMap)
            {
                if (!AvatarLocator.IsNull(kv.Value))
                {
                    _humanByBone[kv.Value] = kv.Key;
                }
            }

            CaptureBindPoseAndSetupRetarget();

            SelectedBone = null;
            _undo.Clear();
            _redo.Clear();
            _baselineRot.Clear();
            _baselinePos.Clear();
        }

        // ---------------- 编辑模式 / 撤销重做 ----------------

        private void EnterEditMode()
        {
            if (AvatarLocator.IsNull(Animator))
            {
                SetStatus("没有 Animator，无法进入编辑");
                return;
            }
            _baselineRot.Clear();
            _baselinePos.Clear();
            for (int i = 0; i < Bones.Count; i++)
            {
                Transform b = Bones[i];
                if (!AvatarLocator.IsNull(b))
                {
                    _baselineRot[b] = b.localRotation;
                    _baselinePos[b] = b.localPosition;
                }
            }
            _undo.Clear();
            _redo.Clear();
            _dragAxis = -1;
            Animator.enabled = false;
            EditMode = true;
            DisableAvatarPointer();
            CaptureBindPoseAndSetupRetarget();
            SetStatus("编辑模式: Animator 已关闭，头像拖拽已禁用");
        }

        private void CaptureBindPoseAndSetupRetarget()
        {
            if (AvatarLocator.IsNull(AvatarRoot) || _humanByBone == null || _humanByBone.Count == 0)
            {
                return;
            }
            Dictionary<HumanBodyBones, Quaternion> world = new Dictionary<HumanBodyBones, Quaternion>();
            Dictionary<HumanBodyBones, Vector3> bindPositions = new Dictionary<HumanBodyBones, Vector3>();
            try
            {
                var smrs = AvatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    if (AvatarLocator.IsNull(smr)) continue;
                    Mesh mesh = smr.sharedMesh;
                    if (AvatarLocator.IsNull(mesh)) continue;
                    var bindposes = mesh.bindposes;
                    var bones = smr.bones;
                    if (bindposes == null || bones == null) continue;
                    for (int j = 0; j < bones.Length && j < bindposes.Length; j++)
                    {
                        Transform bone = bones[j];
                        if (AvatarLocator.IsNull(bone)) continue;
                        if (!_humanByBone.TryGetValue(bone, out HumanBodyBones hb)) continue;
                        if (world.ContainsKey(hb)) continue;
                        Matrix4x4 bind = bindposes[j];
                        Quaternion bindRot = Quaternion.LookRotation(new Vector3(bind.m02, bind.m12, bind.m22), new Vector3(bind.m01, bind.m11, bind.m21));
                        Quaternion boneRot = Quaternion.Inverse(bindRot);
                        world[hb] = boneRot;
                        Vector3 bindT = new Vector3(bind.m03, bind.m13, bind.m23);
                        bindPositions[hb] = -(boneRot * bindT);
                    }
                }
            }
            catch (Exception)
            {
                SetStatus("标定失败: 无法读取 T-pose");
                return;
            }
            if (world.Count == 0)
            {
                SetStatus("标定失败: 无骨骼 T-pose 数据");
                return;
            }
            // 大臂扭转修正：抵消 gogh 大臂 bindpose 自带的绕世界 Y 小扭转
            Quaternion armFix = Quaternion.Euler(0f, ArmTwistFix, 0f);
            if (world.TryGetValue(HumanBodyBones.LeftUpperArm, out Quaternion la)) world[HumanBodyBones.LeftUpperArm] = armFix * la;
            if (world.TryGetValue(HumanBodyBones.RightUpperArm, out Quaternion ra)) world[HumanBodyBones.RightUpperArm] = armFix * ra;
            Dictionary<HumanBodyBones, Quaternion> local = new Dictionary<HumanBodyBones, Quaternion>();
            Dictionary<HumanBodyBones, HumanBodyBones> parentMap = new Dictionary<HumanBodyBones, HumanBodyBones>();
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in world)
            {
                HumanBodyBones bone = kv.Key;
                if (!_boneMap.TryGetValue(bone, out Transform t) || AvatarLocator.IsNull(t)) continue;
                // 直接父骨可能是非 humanoid 的中间骨（肩P/腕捩等），向上找最近的 humanoid 父骨。
                Transform p = t.parent;
                bool parentFound = false;
                while (!AvatarLocator.IsNull(p))
                {
                    if (_humanByBone.TryGetValue(p, out HumanBodyBones pb) && world.TryGetValue(pb, out Quaternion pw))
                    {
                        local[bone] = Quaternion.Inverse(pw) * kv.Value;
                        parentMap[bone] = pb;
                        parentFound = true;
                        break;
                    }
                    p = p.parent;
                }
                if (!parentFound)
                {
                    local[bone] = kv.Value;
                }
            }
            _bindPoseLocal = local;
            BoneMapper.ApplyArmAposeCorrection(world, bindPositions);
            BoneMapper.SetupRetarget(world, parentMap);
            SetStatus("已标定 " + world.Count + " 根骨骼 (MMD 重定向就绪)");
        }

        private void ExitEditMode()
        {
            if (!AvatarLocator.IsNull(Animator))
            {
                Animator.enabled = true;
            }
            // 恢复正常动画：恢复所有模型的 Animator，并停止所有播放
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (!AvatarLocator.IsNull(m.Animator) && m.Animator != Animator)
                {
                    m.Animator.enabled = true;
                }
                m.Playing = false;
                m.Paused = false;
            }
            StopMusicPlayback();
            ResetAllFaces();
            EnableAvatarPointer();
            EditMode = false;
            _baselineRot.Clear();
            _baselinePos.Clear();
            _undo.Clear();
            _redo.Clear();
            _dragAxis = -1;
            SetStatus("已退出编辑模式 (Animator 已恢复)");
        }

        private void Undo()
        {
            if (_undo.Count == 0)
            {
                SetStatus("没有可撤销");
                return;
            }
            BoneEdit e = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            if (!AvatarLocator.IsNull(e.Bone))
            {
                if (e.HasPos)
                {
                    e.Bone.localPosition = e.BeforePos;
                }
                e.Bone.localRotation = e.Before;
            }
            _redo.Add(e);
            SetStatus("撤销");
            RefreshTexts();
        }

        private void Redo()
        {
            if (_redo.Count == 0)
            {
                SetStatus("没有可重做");
                return;
            }
            BoneEdit e = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            if (!AvatarLocator.IsNull(e.Bone))
            {
                if (e.HasPos)
                {
                    e.Bone.localPosition = e.AfterPos;
                }
                e.Bone.localRotation = e.After;
            }
            _undo.Add(e);
            SetStatus("重做");
            RefreshTexts();
        }

        private void ResetAllPose()
        {
            if (_baselineRot == null || _baselineRot.Count == 0)
            {
                SetStatus("没有基线，先进入编辑模式");
                return;
            }
            int n = 0;
            foreach (KeyValuePair<Transform, Quaternion> kv in _baselineRot)
            {
                if (!AvatarLocator.IsNull(kv.Key))
                {
                    kv.Key.localRotation = kv.Value;
                    n++;
                }
            }
            foreach (KeyValuePair<Transform, Vector3> kv in _baselinePos)
            {
                if (!AvatarLocator.IsNull(kv.Key))
                {
                    kv.Key.localPosition = kv.Value;
                }
            }
            _undo.Clear();
            _redo.Clear();
            SetStatus("已复位全部姿势 (" + n + " 根骨骼)");
            RefreshTexts();
        }

        private void PushEdit(Transform bone, Quaternion before, Quaternion after)
        {
            if (AvatarLocator.IsNull(bone))
            {
                return;
            }
            if (_undo.Count >= MaxUndo)
            {
                _undo.RemoveAt(0);
            }
            _undo.Add(new BoneEdit { Bone = bone, Before = before, After = after });
            _redo.Clear();
        }

        // ---------------- 动作导入 ----------------

        private void EnsurePoseDir()
        {
            if (_poseDir == null)
            {
                _poseDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData", "AvatarPoseEditor"));
            }
            try
            {
                Directory.CreateDirectory(_poseDir);
            }
            catch
            {
            }
        }

        /// <summary>当前模型有动作数据时清空，没有时打开导入对话框。</summary>
        private void ToggleMotionData()
        {
            ModelMotion cm = CurrentMotion();
            if (cm != null && (cm.HasMotionData || cm.Motion != null))
            {
                ClearCurrentMotion(cm);
                return;
            }
            ImportMotionData();
        }

        private void ClearCurrentMotion(ModelMotion cm)
        {
            if (cm == null)
            {
                return;
            }
            string name = cm.MotionName;
            bool hasBaseline = _baselineRot != null && _baselineRot.Count > 0;
            ClearMotionFor(cm);
            // 清掉模组覆盖后，让游戏自己的 Animator 接管这个模型（包括多人房里的其他角色）。
            if (!AvatarLocator.IsNull(cm.Animator))
            {
                cm.Animator.enabled = true;
            }
            if (hasBaseline)
            {
                ResetAllPose();
            }
            _lastShownFrame = -1;
            RefreshFrameDisplay();
            RefreshTexts();
            SetStatus(string.IsNullOrEmpty(name) ? "已清空动作数据" : ("已清空动作数据: " + name));
        }

        public void ImportMotionData()
        {
            EnsurePoseDir();
            string path = NativeFileDialogs.OpenMotionFile(_poseDir);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            if (_boneMap == null || _boneMap.Count == 0)
            {
                Locate();
            }
            if (_boneMap == null || _boneMap.Count == 0)
            {
                SetStatus("没有骨骼映射，先选择模型");
                return;
            }
            ModelMotion cm = CurrentMotion();
            if (cm == null)
            {
                SetStatus("没有选中模型");
                return;
            }
            // 清空该模型旧动作，防止两套数据重叠
            ClearMotionFor(cm);
            string ext = Path.GetExtension(path).ToLower();
            bool imported = false;
            if (ext == ".vmd")
            {
                try
                {
                    VmdMotion m = VmdParser.Load(path);
                    cm.Motion = m;
                    cm.MotionName = Path.GetFileName(path);
                    cm.HasMotionData = true;
                    cm.BaselineReady = false;
                    cm.Time = 0f;
                    cm.Playing = false;
                    cm.Paused = false;
                    if (!AvatarLocator.IsNull(cm.Animator))
                    {
                        cm.Animator.enabled = false;
                    }
                    Dictionary<HumanBodyBones, Quaternion> rot = VmdParser.SampleAt(m, 0);
                    ApplyPoseTo(cm, rot);
                    ApplyFaceFrame(m, cm, 0f);
                    imported = true;
                    SetStatus("导入VMD: " + cm.MotionName + " (骨骼帧 " + m.BoneFrames.Count + ", 映射 " + rot.Count + ", 表情 " + (cm.DirectFace != null ? cm.DirectFace.Count : 0) + ")");
                }
                catch (Exception ex)
                {
                    SetStatus("VMD 解析失败: " + ex.Message);
                }
            }
            else if (ext == ".json")
            {
                try
                {
                    Dictionary<HumanBodyBones, Quaternion> rot = VrmPoseParser.ParseFile(path);
                    ApplyPoseTo(cm, rot);
                    cm.MotionName = Path.GetFileName(path);
                    cm.HasMotionData = true;
                    imported = true;
                    SetStatus("导入VRM姿势: " + cm.MotionName);
                }
                catch (Exception ex)
                {
                    SetStatus("VRM姿势解析失败: " + ex.Message);
                }
            }
            else
            {
                SetStatus("不支持的文件类型: " + ext);
            }
            if (imported)
            {
                _lastShownFrame = -1;
                RefreshFrameDisplay();
                RefreshTexts();
            }
        }

        // ---------------- 帧导航 / 播放控制 ----------------

        private void EnsureVmdBaseline(ModelMotion st)
        {
            if (st == null || st.BaselineReady || st.Motion == null || st.BoneMap == null)
            {
                return;
            }
            if (st.BoneMap.TryGetValue(HumanBodyBones.Hips, out Transform hips) && !AvatarLocator.IsNull(hips))
            {
                st.HipsStartPos = hips.localPosition;
            }
            st.RootStartPos = VmdParser.SampleRootPos(st.Motion, 0f);
            CaptureLegIkRest(st.BoneMap, st);
            st.BaselineReady = true;
        }

        private void SeekFrame(int frame)
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null)
            {
                SetStatus("请先导入动作数据");
                return;
            }
            float last = cm.Motion.LastFrame;
            if (last <= 0f)
            {
                return;
            }
            frame = Mathf.Clamp(frame, 0, (int)last);
            if (!EditMode)
            {
                EnterEditMode();
            }
            if (!AvatarLocator.IsNull(cm.Animator))
            {
                cm.Animator.enabled = false;
            }
            EnsureVmdBaseline(cm);
            cm.Time = frame / 30f;
            ApplyVmdFrame(cm.Motion, cm.BoneMap, cm, frame);
            if (MusicReady)
            {
                SeekMusicTo(frame / 30f);
            }
            SetStatus("帧: " + frame + " / " + (int)last);
            RefreshFrameDisplay();
        }

        private void SeekBy(int delta)
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null)
            {
                return;
            }
            int cur = (int)Mathf.Round(cm.Time * 30f);
            SeekFrame(cur + delta);
        }

        private void SeekFirst()
        {
            SeekFrame(0);
        }

        private void SeekLast()
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null)
            {
                return;
            }
            SeekFrame((int)cm.Motion.LastFrame);
        }

        private void RefreshFrameDisplay()
        {
            ModelMotion cm = CurrentMotion();
            if (cm == null || cm.Motion == null)
            {
                if (_frameInput != null && !_frameInput.isFocused)
                {
                    _frameInput.SetTextWithoutNotify("0");
                }
                if (_frameTotalText != null)
                {
                    _frameTotalText.text = "/ 0";
                }
                return;
            }
            int cur = (int)Mathf.Round(cm.Time * 30f);
            if (_frameInput != null && !_frameInput.isFocused)
            {
                _frameInput.SetTextWithoutNotify(cur.ToString());
            }
            if (_frameTotalText != null)
            {
                _frameTotalText.text = "/ " + (int)cm.Motion.LastFrame;
            }
        }

        private void OnFrameInputEnd(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                RefreshFrameDisplay();
                return;
            }
            if (int.TryParse(s.Trim(), out int f))
            {
                SeekFrame(f);
            }
            else
            {
                RefreshFrameDisplay();
            }
        }

        private void ToggleReplay()
        {
            bool anyMotion = false;
            bool anyPlaying = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion != null) anyMotion = true;
                if (m.Playing) anyPlaying = true;
            }
            if (!anyMotion)
            {
                SetStatus("请先导入动作数据");
                return;
            }
            if (!anyPlaying)
            {
                PlayAllMotion();
            }
            else
            {
                ReplayAllMotion();
            }
            RefreshTexts();
            RefreshFrameDisplay();
        }

        private void PlayAllMotion()
        {
            int n = 0;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion == null || m.BoneMap == null)
                {
                    continue;
                }
                if (!AvatarLocator.IsNull(m.Animator))
                {
                    m.Animator.enabled = false;
                }
                EnsureVmdBaseline(m);
                m.Time = 0f;
                m.Paused = false;
                m.Playing = true;
                n++;
            }
            if (MusicReady)
            {
                StartMusicAt(0f);
            }
            SetStatus("已开始播放 " + n + " 个模型的动作");
        }

        private void ReplayAllMotion()
        {
            int n = 0;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Motion == null)
                {
                    continue;
                }
                m.Time = 0f;
                m.Paused = false;
                m.Playing = true;
                n++;
            }
            if (MusicReady)
            {
                StartMusicAt(0f);
            }
            SetStatus("重新播放 " + n + " 个模型的动作");
        }

        private void TogglePause()
        {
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
            if (!anyPlaying)
            {
                SetStatus("没有在播放");
                return;
            }
            bool pause = anyUnpaused;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing) m.Paused = pause;
            }
            if (MusicReady)
            {
                if (pause) PauseMusic(); else ResumeMusic();
            }
            SetStatus(pause ? "已全部暂停" : "已全部继续");
            RefreshTexts();
        }

        /// <summary>一键切到中立姿势（bindpose/A-pose），用于导入动作前让基线稳定。</summary>
        private void ApplyBindPose()
        {
            if (_bindPoseLocal == null || _bindPoseLocal.Count == 0)
            {
                SetStatus("没有 A-pose 数据，先定位角色并进入编辑模式");
                return;
            }
            if (_boneMap == null)
            {
                return;
            }
            ModelMotion cm = CurrentMotion();
            if (cm != null && cm.Playing)
            {
                cm.Playing = false;
                cm.Paused = false;
            }
            int n = 0;
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in _bindPoseLocal)
            {
                if (_boneMap.TryGetValue(kv.Key, out Transform t) && !AvatarLocator.IsNull(t))
                {
                    t.localRotation = kv.Value;
                    n++;
                }
            }
            // 复位 Hips 位置到进入编辑时的基线位置，避免位置漂移
            if (_boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hipsT) && !AvatarLocator.IsNull(hipsT) && _baselinePos.TryGetValue(hipsT, out Vector3 bp))
            {
                hipsT.localPosition = bp;
            }
            SetStatus("已切换到 A-pose (" + n + " 根骨骼)，可导入动作");
        }

        private void SelectModelRoot(Transform r, string name)
        {
            bool wasEditing = EditMode;
            // 不恢复旧模型的 Animator（多模型播放各自保持）
            AvatarRoot = r;
            Animator = AvatarLocator.GetAnimator(r);
            RebuildBones();
            if (wasEditing)
            {
                EditMode = false;
                EnterEditMode();
            }
            if (_overlayRoot != null && _overlayRoot.activeSelf)
            {
                BuildOverlay();
            }
            if (_btnSelectModelLabel != null)
            {
                _btnSelectModelLabel.text = name;
            }
            if (_modelListRoot != null)
            {
                _modelListRoot.SetActive(false);
            }
            SetStatus("已选中模型: " + name + (wasEditing ? "（编辑态保持）" : ""));
            RefreshTexts();
            RefreshFrameDisplay();
        }

        private void HideAllBones()
        {
            if (_boneDots != null) foreach (Image d in _boneDots) if (!Ui.IsNull(d)) d.enabled = false;
            if (_boneInnerDots != null) foreach (Image d in _boneInnerDots) if (!Ui.IsNull(d)) d.enabled = false;
            if (_boneLines != null) foreach (Image l in _boneLines) if (!Ui.IsNull(l)) l.enabled = false;
            if (_boneLinesB != null) foreach (Image l in _boneLinesB) if (!Ui.IsNull(l)) l.enabled = false;
            HideRings();
        }

        // ---------------- 音乐同步 ----------------

        private bool MusicReady
        {
            get
            {
                return _musicLoaded
                    && !AvatarLocator.IsNull(_musicSource)
                    && !AvatarLocator.IsNull(_musicSource.clip);
            }
        }

        private void EnsureMusicSource()
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                return;
            }
            GameObject go = new GameObject("AvatarPoseEditorAudio");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _musicSource = go.AddComponent<AudioSource>();
            _musicSource.playOnAwake = false;
            _musicSource.loop = false;
            _musicSource.spatialBlend = 0f;
            _musicSource.volume = _musicVolume;
        }

        private string MusicOffsetText()
        {
            string sign = _musicOffset >= 0f ? "+" : "";
            return sign + _musicOffset.ToString("F2") + "s";
        }

        private void AdjustMusicOffset(float delta)
        {
            SetMusicOffset(_musicOffset + delta);
        }

        private void SetMusicOffset(float value)
        {
            float currentMotion = MusicReady ? Mathf.Max(0f, MusicTime() - _musicOffset) : 0f;
            _musicOffset = Mathf.Round(Mathf.Clamp(value, -5f, 5f) * 100f) / 100f;
            if (Mathf.Abs(_musicOffset) < 0.0005f) _musicOffset = 0f;
            if (MusicReady)
            {
                // 保持当前动作时间不变，只让音频前后挪，方便边看边对拍。
                SeekMusicTo(currentMotion);
            }
            UpdateMusicControls();
            SetStatus("音乐偏移: " + MusicOffsetText());
        }

        private void AdjustMusicVolume(float delta)
        {
            SetMusicVolume(_musicVolume + delta);
        }

        private void SetMusicVolume(float value)
        {
            _musicVolume = Mathf.Clamp01(value);
            ApplyMusicVolume();
            UpdateMusicControls();
            SetStatus("音乐音量: " + Mathf.RoundToInt(_musicVolume * 100f) + "%");
        }

        private static bool TryParseMusicNumber(string text, out float value)
        {
            value = 0f;
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            string s = text.Trim()
                .Replace("，", ".")
                .Replace(",", ".")
                .Replace("s", "")
                .Replace("S", "")
                .Replace("秒", "")
                .Replace("%", "")
                .Replace("％", "");
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private void OnMusicOffsetInputEnd(string text)
        {
            if (TryParseMusicNumber(text, out float value))
            {
                SetMusicOffset(value);
            }
            else
            {
                SetStatus("音乐偏移输入无效");
                UpdateMusicControls();
            }
        }

        private void OnMusicVolumeInputEnd(string text)
        {
            if (TryParseMusicNumber(text, out float value))
            {
                int percent = Mathf.Clamp(Mathf.RoundToInt(value), 0, 100);
                SetMusicVolume(percent / 100f);
            }
            else
            {
                SetStatus("音量输入无效");
                UpdateMusicControls();
            }
        }

        private void ApplyMusicVolume()
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.volume = _musicVolume; } catch { }
            }
        }

        private void UpdateMusicControls()
        {
            if (_musicOffsetInput != null && !_musicOffsetInput.isFocused)
            {
                _musicOffsetInput.text = _musicOffset.ToString("0.00");
            }
            if (_musicVolumeInput != null && !_musicVolumeInput.isFocused)
            {
                _musicVolumeInput.text = Mathf.RoundToInt(_musicVolume * 100f).ToString();
            }
        }

        private void CleanupMusicTemp()
        {
            if (string.IsNullOrEmpty(_musicTempPath))
            {
                return;
            }
            try
            {
                if (File.Exists(_musicTempPath)) File.Delete(_musicTempPath);
            }
            catch { }
            _musicTempPath = "";
        }

        private void CleanupMusicCacheDir()
        {
            try
            {
                if (string.IsNullOrEmpty(_poseDir)) return;
                string dir = Path.Combine(_poseDir, "music_cache");
                if (!Directory.Exists(dir)) return;
                string[] files = Directory.GetFiles(dir);
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                }
            }
            catch { }
        }

        /// <summary>释放游戏返回的音频句柄，UnityWebRequest / MiniAudio 两种实现通过反射调用 Dispose。</summary>
        private void DisposeMusicHandle()
        {
            if (_musicHandle == null)
            {
                return;
            }
            try
            {
                object h = _musicHandle;
                MethodInfo dispose = h.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (dispose != null)
                {
                    dispose.Invoke(h, null);
                }
                else
                {
                    object casted = GameReflect.SyncCastToReal(h, typeof(Il2CppProject.UnityWebRequestExternalAudioClipHandle));
                    if (casted != null && !ReferenceEquals(casted, h))
                    {
                        dispose = casted.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (dispose != null) dispose.Invoke(casted, null);
                    }
                    else
                    {
                        casted = GameReflect.SyncCastToReal(h, typeof(Il2CppProject.MiniAudioExternalAudioClipHandle));
                        if (casted != null && !ReferenceEquals(casted, h))
                        {
                            dispose = casted.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                            if (dispose != null) dispose.Invoke(casted, null);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 释放音频句柄失败: " + ex.Message);
            }
            _musicHandle = null;
        }

        private string PrepareMusicTempPath(string sourcePath)
        {
            try
            {
                string ext = Path.GetExtension(sourcePath);
                if (string.IsNullOrEmpty(ext)) ext = ".mp3";
                string dir = Path.Combine(_poseDir, "music_cache");
                Directory.CreateDirectory(dir);
                string temp = Path.Combine(dir, "music_" + Guid.NewGuid().ToString("N") + ext);
                File.Copy(sourcePath, temp, true);
                return temp;
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 复制临时路径失败: " + ex.Message);
                return sourcePath;
            }
        }

        private void ImportMusic()
        {
            if (_musicLoading)
            {
                SetStatus("音乐正在加载...");
                return;
            }
            EnsurePoseDir();
            string path = NativeFileDialogs.OpenAudioFile(_poseDir);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            Log.Msg("[APE-MUSIC] 选择音乐: " + path);
            // 旧的音乐先停掉
            _musicLoaded = false;
            _musicPaused = false;
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
            }
            DisposeMusicHandle();
            _musicDiscardResult = false;
            _musicName = Path.GetFileName(path);
            try
            {
                // 复制到纯 ASCII 临时路径再加载，避开路径里的特殊/私有区字符
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                string loadPath = PrepareMusicTempPath(path);
                if (loadPath != path)
                {
                    _musicTempPath = loadPath;
                    Log.Msg("[APE-MUSIC] 复制到临时路径: " + loadPath);
                }
                Il2CppProject.IExternalAudioClipLoader loader = ResolveAudioLoader();
                if (loader != null)
                {
                    Log.Msg("[APE-MUSIC] 使用游戏容器里的 IExternalAudioClipLoader");
                    _musicLoadTask = loader.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None);
                }
                else
                {
                    Log.Warning("[APE-MUSIC] 容器解析失败，尝试直接 new ExternalAudioClipLoader");
                    Il2CppProject.ExternalAudioClipLoader concrete = new Il2CppProject.ExternalAudioClipLoader();
                    _musicLoadTask = concrete.LoadAudioClipFromFileAsync(loadPath, Il2CppSystem.Threading.CancellationToken.None);
                }
                _musicLoading = true;
                SetStatus("正在加载音乐: " + _musicName);
            }
            catch (Exception ex)
            {
                _musicLoading = false;
                _musicDiscardResult = false;
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                Log.Error("[APE-MUSIC] ImportMusic 异常: " + ex);
                SetStatus("音乐加载失败: " + ex.Message);
            }
        }

        /// <summary>从游戏 DiContainer 里取 IExternalAudioClipLoader（直接 new 缺内部注入）。</summary>
        private static Il2CppProject.IExternalAudioClipLoader ResolveAudioLoader()
        {
            // 1. 项目根容器（ProjectContext）
            try
            {
                Il2CppZenject.ProjectContext pc = Il2CppZenject.ProjectContext.Instance;
                if (pc != null && pc.Container != null)
                {
                    Log.Msg("[APE-MUSIC] 尝试从 ProjectContext 容器解析");
                    Il2CppProject.IExternalAudioClipLoader loader = pc.Container.Resolve<Il2CppProject.IExternalAudioClipLoader>();
                    if (loader != null) return loader;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] ProjectContext 解析失败: " + ex.Message);
            }

            // 2. 场景容器（SceneContext）
            try
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<Il2CppZenject.SceneContext> scenes =
                    Resources.FindObjectsOfTypeAll<Il2CppZenject.SceneContext>();
                if (scenes != null)
                {
                    for (int i = 0; i < scenes.Length; i++)
                    {
                        Il2CppZenject.SceneContext sc = scenes[i];
                        if (sc == null || sc.Container == null) continue;
                        try
                        {
                            Log.Msg("[APE-MUSIC] 尝试从 SceneContext 容器解析");
                            Il2CppProject.IExternalAudioClipLoader loader = sc.Container.Resolve<Il2CppProject.IExternalAudioClipLoader>();
                            if (loader != null) return loader;
                        }
                        catch (Exception ex)
                        {
                            Log.Warning("[APE-MUSIC] SceneContext 解析失败: " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-MUSIC] 查找 SceneContext 失败: " + ex.Message);
            }
            return null;
        }

        private void ClearMusic()
        {
            // 若仍在异步加载，不丢弃任务：等它完成后由 TickMusicLoad 释放句柄并丢弃结果。
            _musicDiscardResult = _musicLoading;
            _musicLoaded = false;
            _musicPaused = false;
            _musicName = "";
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
            }
            DisposeMusicHandle();
            // 正在异步加载时保留缓存文件，等加载完成丢弃结果后再删除，避免读取中的文件被删。
            if (!_musicLoading)
            {
                CleanupMusicTemp();
                CleanupMusicCacheDir();
            }
            Log.Msg("[APE-MUSIC] 已清除音乐");
            SetStatus("已清除音乐");
            RefreshTexts();
        }

        private void TickMusicLoad()
        {
            if (!_musicLoading)
            {
                return;
            }
            try
            {
                Il2CppCysharp.Threading.Tasks.UniTaskStatus st = _musicLoadTask.Status;
                if (st == Il2CppCysharp.Threading.Tasks.UniTaskStatus.Pending)
                {
                    return;
                }
                _musicLoading = false;
                Log.Msg("[APE-MUSIC] 加载结果: " + st + " (" + _musicName + ")");
                if (st == Il2CppCysharp.Threading.Tasks.UniTaskStatus.Succeeded)
                {
                    Il2CppProject.IExternalAudioClipHandle handle = _musicLoadTask.GetAwaiter().GetResult();
                    if (_musicDiscardResult)
                    {
                        _musicDiscardResult = false;
                        _musicHandle = handle;
                        DisposeMusicHandle();
                        CleanupMusicTemp();
                        CleanupMusicCacheDir();
                        return;
                    }
                    _musicHandle = handle;
                    AudioClip clip = (handle != null) ? handle.AudioClip : null;
                    Log.Msg("[APE-MUSIC] handle=" + (handle != null ? handle.GetType().FullName : "null")
                        + " clip=" + (clip != null ? clip.name + " (" + clip.length.ToString("0.00") + "s)" : "null"));
                    if (!AvatarLocator.IsNull(clip))
                    {
                        EnsureMusicSource();
                        _musicSource.clip = clip;
                        _musicLoaded = true;
                        _musicPaused = false;
                        Log.Msg("[APE-MUSIC] 已加载: " + _musicName + " length=" + clip.length.ToString("0.00"));
                        SetStatus("音乐已加载: " + _musicName + " (" + clip.length.ToString("0.0") + "s)");
                        RefreshTexts();
                        // 如果动作已经在播放，从当前动作帧开始同步音乐
                        TryStartMusicForPlayingMotions();
                        return;
                    }
                    LogMusicHandleRequestError(handle);
                    DisposeMusicHandle();
                }
                if (_musicDiscardResult)
                {
                    _musicDiscardResult = false;
                    CleanupMusicTemp();
                    CleanupMusicCacheDir();
                    return;
                }
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                SetStatus("音乐加载失败");
            }
            catch (Exception ex)
            {
                _musicLoading = false;
                _musicDiscardResult = false;
                _musicLoaded = false;
                if (!AvatarLocator.IsNull(_musicSource))
                {
                    try { _musicSource.Stop(); _musicSource.clip = null; } catch { }
                }
                DisposeMusicHandle();
                CleanupMusicTemp();
                CleanupMusicCacheDir();
                Log.Error("[APE-MUSIC] TickMusicLoad 异常: " + ex);
                SetStatus("音乐加载失败: " + ex.Message);
            }
        }

        /// <summary>若 handle 是 UnityWebRequest 结果且音频为空，尽量把请求错误打印出来。</summary>
        private static void LogMusicHandleRequestError(object handle)
        {
            try
            {
                if (handle == null) return;
                object concrete = GameReflect.SyncCastToReal(handle, typeof(Il2CppProject.UnityWebRequestExternalAudioClipHandle));
                if (concrete == null) return;
                object request = GameReflect.GetMember(concrete, "_request");
                if (request == null) return;
                object result = GameReflect.GetMember(request, "result");
                object code = GameReflect.GetMember(request, "responseCode");
                object err = GameReflect.GetMember(request, "error");
                object url = GameReflect.GetMember(request, "url");
                Log.Warning("[APE-MUSIC] 请求错误: result=" + result + " code=" + code
                    + " error=" + err + " url=" + url);
            }
            catch { }
        }

        /// <summary>音乐加载完成时，如果动作已经在播放，就从当前动作帧开始同步音乐。</summary>
        private void TryStartMusicForPlayingMotions()
        {
            if (!MusicReady)
            {
                return;
            }
            bool anyPlaying = false;
            bool anyPaused = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    if (m.Paused) anyPaused = true;
                }
            }
            if (!anyPlaying || anyPaused)
            {
                return;
            }
            ModelMotion cm = CurrentMotion();
            float t = (cm != null) ? cm.Time : 0f;
            StartMusicAt(t);
        }

        private void StartMusicAt(float seconds)
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                _musicPaused = false;
                _musicSource.Stop();
                float len = _musicSource.clip.length;
                float audioSeconds = seconds + _musicOffset;
                if (len > 0f)
                {
                    audioSeconds = Mathf.Clamp(audioSeconds, 0f, len);
                }
                _musicSource.time = audioSeconds;
                _musicSource.Play();
            }
            catch { }
        }

        private void StopMusicPlayback()
        {
            if (!AvatarLocator.IsNull(_musicSource))
            {
                try { _musicSource.Stop(); } catch { }
            }
            _musicPaused = false;
        }

        private void PauseMusic()
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                if (_musicSource.isPlaying)
                {
                    _musicSource.Pause();
                    _musicPaused = true;
                }
            }
            catch { }
        }

        private void ResumeMusic()
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                if (_musicPaused)
                {
                    _musicSource.UnPause();
                    _musicPaused = false;
                }
                else if (!_musicSource.isPlaying)
                {
                    _musicSource.Play();
                }
            }
            catch { }
        }

        private void SeekMusicTo(float seconds)
        {
            if (!MusicReady)
            {
                return;
            }
            try
            {
                float len = _musicSource.clip.length;
                float audioSeconds = seconds + _musicOffset;
                if (len > 0f)
                {
                    audioSeconds = Mathf.Clamp(audioSeconds, 0f, len);
                }
                _musicSource.time = audioSeconds;
            }
            catch { }
        }

        private float MusicTime()
        {
            if (!MusicReady)
            {
                return 0f;
            }
            try { return _musicSource.time; }
            catch { return 0f; }
        }

        private void StopAllMotionAtEnd()
        {
            foreach (KeyValuePair<Transform, ModelMotion> kv in _modelMotions)
            {
                ModelMotion st = kv.Value;
                if (st.Motion == null || st.BoneMap == null)
                {
                    continue;
                }
                st.Time = st.Motion.LastFrame / 30f;
                st.Playing = false;
                st.Paused = false;
                ApplyVmdFrame(st.Motion, st.BoneMap, st, st.Motion.LastFrame);
            }
            _musicPaused = false;
            RefreshFrameDisplay();
        }

        private void TickVmdPlayback()
        {
            if (_modelMotions.Count == 0)
            {
                return;
            }
            bool anyPlaying = false;
            foreach (ModelMotion m in _modelMotions.Values)
            {
                if (m.Playing)
                {
                    anyPlaying = true;
                    break;
                }
            }
            if (!anyPlaying)
            {
                if (MusicReady && _musicSource.isPlaying)
                {
                    try { _musicSource.Pause(); } catch { }
                }
                return;
            }

            bool musicReady = MusicReady;
            bool musicSync = false;
            float musicTime = 0f;
            float motionTime = 0f;
            if (musicReady)
            {
                musicTime = MusicTime();
                musicSync = _musicSource.isPlaying || _musicPaused || musicTime > 0.0001f;
                if (musicSync)
                {
                    // 音乐播完了：循环就从头再来，否则结束
                    bool audioEnded = !_musicSource.isPlaying && !_musicPaused
                        && _musicSource.clip.length > 0f
                        && musicTime >= _musicSource.clip.length - 0.05f;
                    if (audioEnded)
                    {
                        if (_vmdLoop)
                        {
                            StartMusicAt(0f);
                            musicTime = MusicTime();
                        }
                        else
                        {
                            if (_musicSource.isPlaying) _musicSource.Pause();
                            StopAllMotionAtEnd();
                            return;
                        }
                    }

                    motionTime = Mathf.Max(0f, musicTime - _musicOffset);
                    // 以当前选中模型的动作长度作为循环/结束基准
                    ModelMotion cmCur = CurrentMotion();
                    if (cmCur != null && cmCur.Motion != null && cmCur.Motion.LastFrame > 0f
                        && motionTime * 30f >= cmCur.Motion.LastFrame)
                    {
                        if (_vmdLoop)
                        {
                            StartMusicAt(0f);
                            musicTime = MusicTime();
                            motionTime = Mathf.Max(0f, musicTime - _musicOffset);
                        }
                        else
                        {
                            if (_musicSource.isPlaying) _musicSource.Pause();
                            StopAllMotionAtEnd();
                            return;
                        }
                    }
                }
            }

            foreach (KeyValuePair<Transform, ModelMotion> kv in _modelMotions)
            {
                ModelMotion st = kv.Value;
                if (!st.Playing || st.Motion == null || st.BoneMap == null || st.BoneMap.Count == 0)
                {
                    continue;
                }
                // 播放中的模型关闭 Animator，姿势才不会被覆盖
                if (!AvatarLocator.IsNull(st.Animator) && st.Animator.enabled)
                {
                    st.Animator.enabled = false;
                }
                if (musicSync)
                {
                    // 音乐是主时钟；正偏移 = 音乐相对动作提前
                    st.Time = motionTime;
                }
                else if (!st.Paused)
                {
                    st.Time += Time.unscaledDeltaTime;
                }
                float last = st.Motion.LastFrame;
                if (last <= 0f)
                {
                    st.Playing = false;
                    continue;
                }
                float frame = st.Time * 30f;
                if (_vmdLoop)
                {
                    while (frame > last)
                    {
                        frame -= last;
                        st.Time -= last / 30f;
                    }
                }
                else if (frame >= last)
                {
                    frame = last;
                    st.Time = last / 30f;
                    st.Playing = false;
                    st.Paused = false;
                    ApplyVmdFrame(st.Motion, st.BoneMap, st, frame);
                    continue;
                }
                ApplyVmdFrame(st.Motion, st.BoneMap, st, frame);
            }
            // 当前模型帧显示
            ModelMotion cm = CurrentMotion();
            if (cm != null)
            {
                int cur = (int)Mathf.Round(cm.Time * 30f);
                if (cur != _lastShownFrame)
                {
                    _lastShownFrame = cur;
                    RefreshFrameDisplay();
                }
            }
        }

        // ---------------- 表情（VMD morph → gogh blendshape） ----------------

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

	private readonly TextMeshProUGUI[] _faceRowLabels = new TextMeshProUGUI[9];

	private readonly InputField[] _faceRowInputs = new InputField[9];

	private readonly TextMeshProUGUI[] _faceRowPreviewLabels = new TextMeshProUGUI[9];

	private static List<string> _manualShapeList;

	private static List<string> _manualLabelList;

	private static readonly string[] FaceManualShapes = new string[36]
	{
		"ME_FACE_BlendShape_FACE_LIPSYNC_A", "ME_FACE_BlendShape_FACE_LIPSYNC_I", "ME_FACE_BlendShape_FACE_LIPSYNC_U", "ME_FACE_BlendShape_FACE_LIPSYNC_E", "ME_FACE_BlendShape_FACE_LIPSYNC_O", "ME_FACE_BlendShape_FACE_MOUTH_Smile", "ME_FACE_BlendShape_FACE_MOUTH_Smile_Open", "ME_FACE_BlendShape_FACE_MOUTH_Sulk", "ME_FACE_BlendShape_FACE_MOUTH_Neko", "ME_FACE_BlendShape_FACE_MOUTH_Small",
		"ME_FACE_BlendShape_FACE_MOUTH_Wide", "ME_FACE_BlendShape_FACE_MOUTH_Up", "ME_FACE_BlendShape_FACE_MOUTH_Down", "ME_FACE_BlendShape_FACE_MOUTH_Awawa", "ME_FACE_BlendShape_FACE_MOUTH_Gununu", "ME_FACE_BlendShape_FACE_EYE_Close", "ME_FACE_BlendShape_FACE_EYE_Close_L", "ME_FACE_BlendShape_FACE_EYE_Close_R", "ME_FACE_BlendShape_FACE_EYE_Smile", "ME_FACE_BlendShape_FACE_EYE_Gallant",
		"ME_FACE_BlendShape_FACE_EYE_Droop", "ME_FACE_BlendShape_FACE_EYE_Bank", "ME_FACE_BlendShape_FACE_EYE_Jitome_UP", "ME_FACE_BlendShape_FACE_EYE_Cool", "ME_FACE_BlendShape_FACE_EYE_Sleepy", "ME_FACE_BlendShape_FACE_EYE_Large", "ME_FACE_BlendShape_FACE_EYE_Small", "ME_BROWS_BlendShape_BROWS_Anger", "ME_BROWS_BlendShape_BROWS_Trouble", "ME_BROWS_BlendShape_BROWS_Surprise",
		"ME_BROWS_BlendShape_BROWS_Up", "ME_BROWS_BlendShape_BROWS_Down", "ME_EYE_BlendShape_EYE_Iris_Up", "ME_EYE_BlendShape_EYE_Iris_Down", "ME_EYE_BlendShape_EYE_Iris_Small", "ME_EYE_BlendShape_EYE_Iris_Wide"
	};

	private static readonly string[] FaceManualLabels = new string[36]
	{
		"口 あ (A)", "口 い (I)", "口 う (U)", "口 え (E)", "口 お (O)", "嘴 微笑", "嘴 张嘴笑", "嘴 へ字", "嘴 猫ω", "嘴 小",
		"嘴 宽", "嘴 上", "嘴 下", "嘴 慌张", "嘴 咬牙", "眼 闭", "眼 左闭", "眼 右闭", "眼 笑", "眼 凛",
		"眼 垂", "眼 睁大", "眼 半眯", "眼 冷", "眼 困", "眼 大", "眼 小", "眉 怒", "眉 困", "眉 惊",
		"眉 上", "眉 下", "瞳 上", "瞳 下", "瞳 小", "瞳 大"
	};

	private static List<string> _faceCategoryNames;

	private static Dictionary<string, List<string>> _faceCategoryShapes;

	private static int _faceCategoryIndex;

	private GameObject _mapPanel;

	private TextMeshProUGUI _mapPageLabel;

	private int _mapPage;

	private const int MapRowsPerPage = 9;

	private readonly TextMeshProUGUI[] _mapRowLabels = new TextMeshProUGUI[9];

	private readonly InputField[] _mapRowInputs = new InputField[9];

	private bool _mapScalesLoaded;

	private TextMeshProUGUI _mapPresetLabel;

	private TextMeshProUGUI _mapPreviewLabel;

	private readonly TextMeshProUGUI[] _mapRowPreviewLabels = new TextMeshProUGUI[9];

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

	private readonly TextMeshProUGUI[] _editRowLabels = new TextMeshProUGUI[9];

	private readonly InputField[] _editRowInputs = new InputField[9];

	private InputField _mapAddScaleInput;

	private string _mapAddTarget;

	private TextMeshProUGUI _mapAddTargetLabel;

	private InputField _editGateInput;

	private TextMeshProUGUI _editGateInfo;

	private InputField _mapGateInput;

	private TextMeshProUGUI _mapGateInfo;

	private TextMeshProUGUI _sumModeLabel;

	private bool _pickerForEdit;

	private GameObject _pickerPanel;

	private TextMeshProUGUI _pickerTitleLabel;

	private TextMeshProUGUI _pickerPageLabel;

	private int _pickerPage;

	private int _pickerMode;

	private readonly List<string> _pickerOptions = new List<string>();

	private readonly TextMeshProUGUI[] _pickerButtonLabels = new TextMeshProUGUI[9];

	private TextMeshProUGUI _pickerCatLabel;

	private int _pickerCategoryIndex;

	private GameObject _pickerCatPrevGo;

	private GameObject _pickerCatNextGo;

	private string _previewMorph;

	private readonly Dictionary<string, float> _previewShapes = new Dictionary<string, float>(StringComparer.Ordinal);

        private void EnsureFaceMapLoaded()
        {
            if (_faceMapLoaded)
            {
                return;
            }
            _faceMapLoaded = true;
            EnsurePoseDir();
            string mapPath = Path.Combine(_poseDir, "face_map.json");
            bool loaded = MmdFaceMap.LoadMap(mapPath);
            if (!loaded)
            {
                string scalesPath = Path.Combine(_poseDir, "face_scales.json");
                if (File.Exists(scalesPath))
                {
                    MmdFaceMap.LoadScales(scalesPath);
                }
            }
            Log.Msg("[APE-FACE] map=" + (loaded ? "file" : "default") + " bindings=" + MmdFaceMap.Targets.Count + " path=" + mapPath);
        }

        private static void SafeSetInputText(InputField input, string text)
        {
            if (input == null)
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
            catch
            {
            }
        }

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
			"口型 LIPSYNC", "嘴型 MOUTH", "眼型 EYE", "眉 BROWS", "虹膜/瞳孔 IRIS", "睫毛/高光 LASH", "牙 TOOTH", "胡须 BEARD", "体型 BODY", "腮红 CHEEK",
			"其他 OTHERS"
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
			string item = ShortShapeLabel(text);
			if (index == 0)
			{
				for (int j = 0; j < FaceManualShapes.Length; j++)
				{
					if (FaceManualShapes[j] == text)
					{
						item = FaceManualLabels[j];
						break;
					}
				}
			}
			_manualLabelList.Add(item);
		}
	}

	private static void EnsureManualShapeList()
	{
		if (_manualShapeList == null)
		{
			FillManualCategory(_faceCategoryIndex);
		}
	}

	private AvatarBlendShapeProxy FindFaceProxy(Transform root)
	{
		if (AvatarLocator.IsNull(root))
		{
			return null;
		}
		AvatarBlendShapeProxy val = ((Component)root).GetComponentInChildren<AvatarBlendShapeProxy>(true);
		if (AvatarLocator.IsNull(val))
		{
			val = ((Component)root).GetComponentInParent<AvatarBlendShapeProxy>();
		}
		return val;
	}

	private AvatarBlendShapeProxy EnsureFaceProxy(ModelMotion st)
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
		if (m != null && st != null && m.MorphTracks != null && m.MorphTracks.Count != 0)
		{
			EnsureFaceMapLoaded();
			st.DirectFace = MmdFaceMap.Build(st.LastMorphs = VmdParser.SampleMorphs(m, frame));
			st.HasFaceInput = true;
			UpdateFaceDriver(st);
		}
	}

	private void EnsureFaceBindings(ModelMotion st, AvatarBlendShapeProxy proxy)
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
			AvatarBlendShape val = ((Il2CppArrayBase<AvatarBlendShape>)(object)blendShape)[i];
			if (val == null)
			{
				continue;
			}
			string name = val.Name;
			int meshIndex = val.MeshIndex;
			int index = val.Index;
			if (!string.IsNullOrEmpty(name) && meshIndex >= 0 && meshIndex < ((Il2CppArrayBase<SkinnedMeshRenderer>)(object)blendshapeMesh).Length)
			{
				SkinnedMeshRenderer val2 = ((Il2CppArrayBase<SkinnedMeshRenderer>)(object)blendshapeMesh)[meshIndex];
				if (!AvatarLocator.IsNull(val2))
				{
					st.FaceBindings.Add(new FaceBinding
					{
						Renderer = val2,
						Index = index
					});
					st.FaceBindingNames.Add(name);
				}
			}
		}
	}

	private void ActivateDirectFace(ModelMotion st, AvatarBlendShapeProxy proxy)
	{
		if (st.DirectMode)
		{
			return;
		}
		EnsureFaceBindings(st, proxy);
		if (st.FaceBindings != null && st.FaceBindings.Count != 0)
		{
			st.DirectProxy = proxy;
			if (!AvatarLocator.IsNull(proxy))
			{
				(proxy).enabled = false;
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
		AvatarBlendShapeProxy val = st.DirectProxy;
		if (AvatarLocator.IsNull(val))
		{
			val = st.FaceProxy;
		}
		if (!AvatarLocator.IsNull(val))
		{
			(val).enabled = true;
		}
		st.DirectMode = false;
		st.DirectProxy = null;
		st.FaceBaseWeights = null;
		st.FaceWrittenWeights = null;
	}

	private static Dictionary<string, float> GateFaceWeights(Dictionary<string, float> source)
	{
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		if (source == null || source.Count == 0)
		{
			return dictionary;
		}
		Dictionary<string, float> dictionary2 = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> item in source)
		{
			if (item.Value > 0f)
			{
				string key = FaceShapeMeta.GroupKey(item.Key);
				if (dictionary2.TryGetValue(key, out var value))
				{
					dictionary2[key] = value + item.Value;
				}
				else
				{
					dictionary2[key] = item.Value;
				}
			}
		}
		Dictionary<string, float> dictionary3 = new Dictionary<string, float>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, float> item2 in dictionary2)
		{
			float num = MmdFaceMap.GetGroupGateRatio(item2.Key) * 100f;
			dictionary3[item2.Key] = ((item2.Value > num && item2.Value > 0.0001f) ? (num / item2.Value) : 1f);
		}
		foreach (KeyValuePair<string, float> item3 in source)
		{
			float num2 = Mathf.Max(0f, item3.Value);
			string key2 = FaceShapeMeta.GroupKey(item3.Key);
			if (dictionary3.TryGetValue(key2, out var value2))
			{
				num2 *= value2;
			}
			if (num2 > 0.05f)
			{
				dictionary[item3.Key] = num2;
			}
		}
		return dictionary;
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
		AvatarBlendShapeProxy val = EnsureFaceProxy(st);
		if (!st.DirectMode)
		{
			if (AvatarLocator.IsNull(val))
			{
				return;
			}
			ActivateDirectFace(st, val);
		}
		if (!st.DirectMode || st.FaceBindings == null || st.FaceBaseWeights == null)
		{
			return;
		}
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		if (st.HasFacePreview)
		{
			if (st.FacePreview != null)
			{
				foreach (KeyValuePair<string, float> item in st.FacePreview)
				{
					if (item.Value > 0.05f)
					{
						dictionary[item.Key] = item.Value;
					}
				}
			}
		}
		else
		{
			if (st.HasFaceInput && st.DirectFace != null)
			{
				foreach (KeyValuePair<string, float> item2 in st.DirectFace)
				{
					if (item2.Value > 0.05f)
					{
						dictionary[item2.Key] = item2.Value;
					}
				}
			}
			if (st.HasFaceManual && st.ManualDirect != null)
			{
				foreach (KeyValuePair<string, float> item3 in st.ManualDirect)
				{
					if (item3.Value > 0.05f)
					{
						dictionary[item3.Key] = item3.Value;
					}
				}
			}
		}
		dictionary = GateFaceWeights(dictionary);
		HashSet<int> hashSet = new HashSet<int>();
		foreach (KeyValuePair<string, float> item4 in dictionary)
		{
			if (FaceShapeMeta.TryGet(item4.Key, out var meta) && !meta.IsNotExclusive)
			{
				hashSet.Add(meta.Group);
			}
		}
		int count = st.FaceBindings.Count;
		for (int i = 0; i < count; i++)
		{
			FaceBinding faceBinding = st.FaceBindings[i];
			if (!AvatarLocator.IsNull(faceBinding.Renderer))
			{
				string text = st.FaceBindingNames[i];
				float num = st.FaceBaseWeights[i];
				if (FaceShapeMeta.TryGet(text, out var meta2) && hashSet.Contains(meta2.Group) && !meta2.IsNotExclusive && !dictionary.ContainsKey(text))
				{
					num = 0f;
				}
				if (dictionary.TryGetValue(text, out var value))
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
		if (st != null)
		{
			st.HasFaceInput = false;
			st.DirectFace = null;
			UpdateFaceDriver(st);
		}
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
		if (_facePanel != null)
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
		(component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _facePanel.AddComponent<Image>();
		Sprite val2 = NativeUi.BgSprite();
		if (val2 != null)
		{
			val.sprite = val2;
			val.type = Image.Type.Sliced;
			val.pixelsPerUnitMultiplier = 2f;
			(val).color = Color.white;
		}
		else
		{
			val.sprite = Ui.White();
			(val).color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color color = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_facePanel != null)
			{
				_facePanel.SetActive(false);
			}
		}, out var labelTmp);
		NativeUi.CreateLabel(_facePanel.transform, "FaceTitle", "表情 (直控形变)", 15f, new Vector2(44f, -10f), new Vector2(140f, 22f), Color.white, TextAlignmentOptions.Left);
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
		_facePageLabel = NativeUi.CreateLabel(_facePanel.transform, "FacePage", "1/4", 12f, new Vector2(92f, -40f), new Vector2(60f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceNext", "下一页", 12f, new Vector2(156f, -40f), new Vector2(84f, 24f), () =>
		{
			EnsureManualShapeList();
			if ((_facePage + 1) * 9 < _manualShapeList.Count)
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
		_faceCatLabel = NativeUi.CreateLabel(_facePanel.transform, "FaceCat", "", 12f, new Vector2(74f, -70f), new Vector2(170f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_facePanel.transform, primary: false, "BtnFaceCatNext", "类>", 12f, new Vector2(250f, -70f), new Vector2(60f, 24f), () =>
		{
			StepFaceCategory(1);
		}, out labelTmp);
		for (int num = 0; num < 9; num++)
		{
			int rowIndex = num;
			float num2 = -104f - (float)num * 34f;
			_faceRowLabels[num] = NativeUi.CreateLabel(_facePanel.transform, "FaceL" + num, "", 11f, new Vector2(14f, num2), new Vector2(150f, 24f), color, TextAlignmentOptions.Left);
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FaceMinus" + num, "-", 12f, new Vector2(166f, num2), new Vector2(20f, 24f), () =>
			{
				StepFaceRow(rowIndex, -10f);
			}, out labelTmp);
			_faceRowInputs[num] = Ui.CreateInputField("FaceInput" + num, _facePanel.transform, "0", 11, new Vector2(188f, num2), new Vector2(46f, 24f), (string text) =>
			{
				OnFaceRowInputEnd(rowIndex, text);
			});
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FacePlus" + num, "+", 12f, new Vector2(236f, num2), new Vector2(22f, 24f), () =>
			{
				StepFaceRow(rowIndex, 10f);
			}, out labelTmp);
			NativeUi.CreateButton(_facePanel.transform, primary: false, "FacePreview" + num, "试1", 11f, new Vector2(260f, num2), new Vector2(46f, 24f), () =>
			{
				ToggleManualShapePreview(rowIndex);
			}, out var labelTmp2);
			_faceRowPreviewLabels[num] = labelTmp2;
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
		FillManualCategory((_faceCategoryIndex + delta + count) % count);
		_facePage = 0;
		ApplyFacePage();
		SyncFaceInputsFromModel();
	}

	private int FacePageCount()
	{
		EnsureManualShapeList();
		return (_manualShapeList.Count + 9 - 1) / 9;
	}

	private string FaceRowShape(int row)
	{
		EnsureManualShapeList();
		int num = _facePage * 9 + row;
		if (num >= 0 && num < _manualShapeList.Count)
		{
			return _manualShapeList[num];
		}
		return null;
	}

	private void ApplyFacePage()
	{
		EnsureManualShapeList();
		for (int i = 0; i < 9; i++)
		{
			int num = _facePage * 9 + i;
			if (!(_faceRowLabels[i] == null))
			{
				(_faceRowLabels[i]).text = ((num >= 0 && num < _manualLabelList.Count) ? _manualLabelList[num] : "");
			}
		}
		if (_facePageLabel != null)
		{
			(_facePageLabel).text = _facePage + 1 + "/" + FacePageCount();
		}
		if (_faceCatLabel != null)
		{
			EnsureFaceCategories();
			(_faceCatLabel).text = "类别: " + _faceCategoryNames[_faceCategoryIndex] + " (" + (_faceCategoryIndex + 1) + "/" + _faceCategoryNames.Count + ")";
		}
		UpdateFacePreviewVisuals();
	}

	private void ToggleFacePanel()
	{
		if (_facePanel == null)
		{
			BuildFacePanel();
		}
		if (_facePanel == null)
		{
			return;
		}
		bool flag = !_facePanel.activeSelf;
		_facePanel.SetActive(flag);
		if (flag)
		{
			if (AvatarLocator.IsNull(AvatarRoot))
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
		if (text2 != null)
		{
			if (int.TryParse((text ?? "").Trim(), out var result))
			{
				SetManualShape(text2, result, syncInput: true);
			}
			else
			{
				SyncFaceInputsFromModel();
			}
		}
	}

	private void StepFaceRow(int row, float delta)
	{
		string text = FaceRowShape(row);
		if (text != null)
		{
			ModelMotion modelMotion = CurrentMotion();
			float num = 0f;
			if (modelMotion != null && modelMotion.ManualDirect != null && modelMotion.ManualDirect.TryGetValue(text, out var value))
			{
				num = value;
			}
			SetManualShape(text, num + delta, syncInput: true);
		}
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
		for (int i = 0; i < 9; i++)
		{
			InputField val = _faceRowInputs[i];
			if (!(val == null) && !val.isFocused)
			{
				string text = FaceRowShape(i);
				float value = 0f;
				if (modelMotion != null && modelMotion.ManualDirect != null && text != null)
				{
					modelMotion.ManualDirect.TryGetValue(text, out value);
				}
				SafeSetInputText(val, Mathf.RoundToInt(value).ToString());
			}
		}
	}

	private string FaceScalesPath()
	{
		EnsurePoseDir();
		if (_poseDir == null)
		{
			return "face_scales.json";
		}
		return Path.Combine(_poseDir, "face_scales.json");
	}

	private string FaceMapPath()
	{
		EnsurePoseDir();
		if (_poseDir == null)
		{
			return "face_map.json";
		}
		return Path.Combine(_poseDir, "face_map.json");
	}

	private void BuildMapPanel()
	{
		if (_mapPanel != null)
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
		(component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _mapPanel.AddComponent<Image>();
		Sprite val2 = NativeUi.BgSprite();
		if (val2 != null)
		{
			val.sprite = val2;
			val.type = Image.Type.Sliced;
			val.pixelsPerUnitMultiplier = 2f;
			(val).color = Color.white;
		}
		else
		{
			val.sprite = Ui.White();
			(val).color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color color = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_mapPanel != null)
			{
				_mapPanel.SetActive(false);
			}
		}, out var labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapTitle", "映射比例调试", 16f, new Vector2(44f, -10f), new Vector2(130f, 22f), Color.white, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapReset", "重置", 12f, new Vector2(312f, -8f), new Vector2(86f, 24f), () =>
		{
			ResetMapScales();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapDefault", "默认映射", 12f, new Vector2(222f, -8f), new Vector2(86f, 24f), () =>
		{
			ResetMapDefaults();
		}, out labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapPresetL", "预设", 12f, new Vector2(14f, -40f), new Vector2(36f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPresetPrev", "<", 13f, new Vector2(52f, -40f), new Vector2(22f, 24f), () =>
		{
			StepMapPreset(-1);
		}, out labelTmp);
		_mapPresetLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPreset", "默认 (1/1)", 12f, new Vector2(78f, -40f), new Vector2(130f, 24f), color, TextAlignmentOptions.Left);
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
		_mapPageLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPage", "1/1", 12f, new Vector2(92f, -70f), new Vector2(60f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapNext", "下一页", 12f, new Vector2(156f, -70f), new Vector2(84f, 24f), () =>
		{
			if ((_mapPage + 1) * 9 < MmdFaceMap.Targets.Count)
			{
				_mapPage++;
				ApplyMapPage();
				SyncMapInputs();
				UpdateMapPreviewVisuals();
			}
		}, out labelTmp);
		for (int num = 0; num < 9; num++)
		{
			int rowIndex = num;
			float num2 = -104f - (float)num * 34f;
			_mapRowLabels[num] = NativeUi.CreateLabel(_mapPanel.transform, "MapL" + num, "", 12f, new Vector2(14f, num2), new Vector2(200f, 24f), color, TextAlignmentOptions.Left);
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapPreview" + num, "试1", 12f, new Vector2(218f, num2), new Vector2(56f, 24f), () =>
			{
				ToggleMapRowPreview(rowIndex);
			}, out var labelTmp2);
			_mapRowPreviewLabels[num] = labelTmp2;
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapEdit" + num, "编辑", 12f, new Vector2(278f, num2), new Vector2(64f, 24f), () =>
			{
				OpenMorphEditorForRow(rowIndex);
			}, out labelTmp);
			NativeUi.CreateButton(_mapPanel.transform, primary: false, "MapDel" + num, "删", 12f, new Vector2(346f, num2), new Vector2(52f, 24f), () =>
			{
				DeleteMapRow(rowIndex);
			}, out labelTmp);
		}
		_mapPreviewLabel = NativeUi.CreateLabel(_mapPanel.transform, "MapPreviewInfo", "", 11f, new Vector2(14f, -408f), new Vector2(400f, 32f), color, TextAlignmentOptions.Left);
		NativeUi.CreateLabel(_mapPanel.transform, "MapAddTitle", "新增映射 (VMD morph → 模型形变)", 12f, new Vector2(14f, -446f), new Vector2(400f, 20f), color, TextAlignmentOptions.Left);
		_mapAddMorphInput = Ui.CreateInputField("MapAddMorph", _mapPanel.transform, "", 12, new Vector2(14f, -470f), new Vector2(130f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPickMorph", "选morph", 12f, new Vector2(148f, -470f), new Vector2(112f, 24f), () =>
		{
			OpenPicker(0);
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnPickTarget", "选形变", 12f, new Vector2(264f, -470f), new Vector2(136f, 24f), () =>
		{
			OpenPicker(1);
		}, out var labelTmp3);
		_mapAddTargetLabel = labelTmp3;
		NativeUi.CreateLabel(_mapPanel.transform, "MapAddScaleL", "比例", 12f, new Vector2(14f, -504f), new Vector2(40f, 24f), color, TextAlignmentOptions.Left);
		_mapAddScaleInput = Ui.CreateInputField("MapAddScale", _mapPanel.transform, "1.00", 12, new Vector2(56f, -504f), new Vector2(64f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapAdd", "添加", 12f, new Vector2(128f, -504f), new Vector2(84f, 24f), () =>
		{
			AddMapBinding();
		}, out labelTmp);
		NativeUi.CreateLabel(_mapPanel.transform, "MapSumL", "叠加", 12f, new Vector2(14f, -538f), new Vector2(36f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnSumMode", "按比例", 12f, new Vector2(52f, -538f), new Vector2(78f, 24f), () =>
		{
			CycleSumMode();
		}, out var labelTmp4);
		_sumModeLabel = labelTmp4;
		NativeUi.CreateLabel(_mapPanel.transform, "MapGateL", "门禁", 12f, new Vector2(134f, -538f), new Vector2(36f, 24f), color, TextAlignmentOptions.Left);
		_mapGateInput = Ui.CreateInputField("MapGateInput", _mapPanel.transform, "1.00", 12, new Vector2(172f, -538f), new Vector2(52f, 24f), null);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapSetGate", "设", 12f, new Vector2(228f, -538f), new Vector2(36f, 24f), () =>
		{
			ApplyMapGate();
		}, out labelTmp);
		NativeUi.CreateButton(_mapPanel.transform, primary: false, "BtnMapPrevGate", "预览门", 12f, new Vector2(268f, -538f), new Vector2(74f, 24f), () =>
		{
			PreviewMapGateValue();
		}, out labelTmp);
		_mapGateInfo = NativeUi.CreateLabel(_mapPanel.transform, "MapGateInfo", "未选", 11f, new Vector2(346f, -538f), new Vector2(60f, 24f), color, TextAlignmentOptions.Left);
		UpdateSumModeLabel();
		UpdateMapPresetLabel();
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		_mapPanel.SetActive(false);
	}

	private void UpdateMapPresetLabel()
	{
		if (_mapPresetLabel != null)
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
			(_mapPresetLabel).text = MmdFaceMap.ActivePreset + " (" + (num + 1) + "/" + MmdFaceMap.Presets.Count + ")";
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
		if (MmdFaceMap.SwitchPreset(name))
		{
			MmdFaceMap.SaveMap(FaceMapPath());
			_mapPage = 0;
			ApplyMapPage();
			SyncMapInputs();
			UpdateMapPreviewVisuals();
			UpdateMapPresetLabel();
			ReapplyFaceScales();
			SetStatus("已切换映射预设: " + name);
		}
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
		int index = (num + dir + count) % count;
		SwitchMapPreset(MmdFaceMap.Presets[index].Name);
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
		return (MapMorphs().Count + 9 - 1) / 9;
	}

	private string MapRowMorph(int row)
	{
		List<string> list = MapMorphs();
		int num = _mapPage * 9 + row;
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
		int num = (list.Count + 9 - 1) / 9;
		if (num < 1)
		{
			num = 1;
		}
		if (_mapPage >= num)
		{
			_mapPage = num - 1;
		}
		for (int i = 0; i < 9; i++)
		{
			if (!(_mapRowLabels[i] == null))
			{
				int num2 = _mapPage * 9 + i;
				(_mapRowLabels[i]).text = ((num2 >= 0 && num2 < list.Count) ? MapRowLabel(list[num2]) : "");
			}
		}
		if (_mapPageLabel != null)
		{
			(_mapPageLabel).text = _mapPage + 1 + "/" + num;
		}
		UpdateMapPreviewVisuals();
	}

	private void ToggleMapPanel()
	{
		if (_mapPanel == null)
		{
			BuildMapPanel();
		}
		if (!(_mapPanel == null))
		{
			bool flag = !_mapPanel.activeSelf;
			_mapPanel.SetActive(flag);
			if (flag)
			{
				ApplyMapPage();
				SyncMapInputs();
				UpdateMapPreviewVisuals();
			}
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
		if (_mapAddTargetLabel != null)
		{
			(_mapAddTargetLabel).text = "选形变";
		}
		UpdateSumModeLabel();
		if (_editTargetLabel != null)
		{
			(_editTargetLabel).text = "选形变";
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
		if (text != null)
		{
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
	}

	private void AddMapBinding()
	{
		string text = ((_mapAddMorphInput != null) ? _mapAddMorphInput.text.Trim() : "");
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
		if (_mapAddScaleInput != null && !MmdFaceMap.TryParseScale(_mapAddScaleInput.text, out scale))
		{
			scale = 1f;
		}
		MmdFaceMap.AddBinding(text, _mapAddTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		int num = MapMorphs().IndexOf(text);
		_mapPage = ((num >= 0) ? (num / 9) : 0);
		ApplyMapPage();
		SyncMapInputs();
		UpdateMapPreviewVisuals();
		ReapplyFaceScales();
		SetStatus("已添加映射: " + text + " → " + ShortShapeLabel(_mapAddTarget));
	}

	private void BuildMorphEditPanel()
	{
		if (_morphEditPanel != null)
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
		(component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _morphEditPanel.AddComponent<Image>();
		Sprite val2 = NativeUi.BgSprite();
		if (val2 != null)
		{
			val.sprite = val2;
			val.type = Image.Type.Sliced;
			val.pixelsPerUnitMultiplier = 2f;
			(val).color = Color.white;
		}
		else
		{
			val.sprite = Ui.White();
			(val).color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color color = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_morphEditPanel != null)
			{
				_morphEditPanel.SetActive(false);
			}
			_editMorph = null;
		}, out var labelTmp);
		_editTitleLabel = NativeUi.CreateLabel(_morphEditPanel.transform, "EditTitle", "编辑 morph", 15f, new Vector2(44f, -10f), new Vector2(250f, 22f), Color.white, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPreview", "试1", 12f, new Vector2(304f, -8f), new Vector2(60f, 24f), () =>
		{
			ToggleEditPreview();
		}, out var labelTmp2);
		_editPreviewLabel = labelTmp2;
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPrev", "<", 13f, new Vector2(14f, -40f), new Vector2(22f, 24f), () =>
		{
			if (_editPage > 0)
			{
				_editPage--;
				ApplyEditPage();
				SyncEditInputs();
			}
		}, out labelTmp);
		_editInfoLabel = NativeUi.CreateLabel(_morphEditPanel.transform, "EditInfo", "", 11f, new Vector2(42f, -40f), new Vector2(316f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditNext", ">", 13f, new Vector2(362f, -40f), new Vector2(22f, 24f), () =>
		{
			if ((_editPage + 1) * 9 < MmdFaceMap.CountForMorph(_editMorph))
			{
				_editPage++;
				ApplyEditPage();
				SyncEditInputs();
			}
		}, out labelTmp);
		for (int num = 0; num < 9; num++)
		{
			int rowIndex = num;
			float num2 = -72f - (float)num * 34f;
			_editRowLabels[num] = NativeUi.CreateLabel(_morphEditPanel.transform, "EditL" + num, "", 12f, new Vector2(14f, num2), new Vector2(220f, 24f), color, TextAlignmentOptions.Left);
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditMinus" + num, "-", 13f, new Vector2(238f, num2), new Vector2(22f, 24f), () =>
			{
				StepEditRow(rowIndex, -0.1f);
			}, out labelTmp);
			_editRowInputs[num] = Ui.CreateInputField("EditInput" + num, _morphEditPanel.transform, "1.00", 12, new Vector2(262f, num2), new Vector2(54f, 24f), (string text) =>
			{
				OnEditRowInputEnd(rowIndex, text);
			});
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditPlus" + num, "+", 13f, new Vector2(318f, num2), new Vector2(26f, 24f), () =>
			{
				StepEditRow(rowIndex, 0.1f);
			}, out labelTmp);
			NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "EditDel" + num, "删", 12f, new Vector2(348f, num2), new Vector2(52f, 24f), () =>
			{
				DeleteEditRow(rowIndex);
			}, out labelTmp);
		}
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPickTarget", "选形变", 12f, new Vector2(14f, -382f), new Vector2(150f, 26f), () =>
		{
			OpenPicker(1);
		}, out var labelTmp3);
		_editTargetLabel = labelTmp3;
		NativeUi.CreateLabel(_morphEditPanel.transform, "EditScaleL", "比例", 12f, new Vector2(170f, -382f), new Vector2(36f, 26f), color, TextAlignmentOptions.Left);
		_editAddScaleInput = Ui.CreateInputField("EditAddScale", _morphEditPanel.transform, "1.00", 12, new Vector2(208f, -382f), new Vector2(60f, 26f), null);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditAdd", "添加", 12f, new Vector2(274f, -382f), new Vector2(90f, 26f), () =>
		{
			AddEditBinding();
		}, out labelTmp);
		NativeUi.CreateLabel(_morphEditPanel.transform, "EditGateL", "门禁", 12f, new Vector2(14f, -414f), new Vector2(36f, 24f), color, TextAlignmentOptions.Left);
		_editGateInput = Ui.CreateInputField("EditGateInput", _morphEditPanel.transform, "1.00", 12, new Vector2(52f, -414f), new Vector2(54f, 24f), null);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditSetGate", "设", 12f, new Vector2(110f, -414f), new Vector2(40f, 24f), () =>
		{
			ApplyEditGate();
		}, out labelTmp);
		NativeUi.CreateButton(_morphEditPanel.transform, primary: false, "BtnEditPrevGate", "预览门值", 12f, new Vector2(154f, -414f), new Vector2(88f, 24f), () =>
		{
			PreviewGateValue();
		}, out labelTmp);
		_editGateInfo = NativeUi.CreateLabel(_morphEditPanel.transform, "EditGateInfo", "未选形变", 11f, new Vector2(246f, -414f), new Vector2(160f, 24f), color, TextAlignmentOptions.Left);
		_morphEditPanel.SetActive(false);
	}

	private void OpenMorphEditor(string morph)
	{
		BuildMorphEditPanel();
		_editMorph = morph;
		_editPage = 0;
		_editTarget = null;
		(_editTitleLabel).text = "编辑 morph: " + morph;
		if (_editTargetLabel != null)
		{
			(_editTargetLabel).text = "选形变";
		}
		SyncGateInput();
		ApplyEditPage();
		SyncEditInputs();
		_morphEditPanel.SetActive(true);
		SetStatus("编辑 morph: " + morph + "（可添加多个 Gogh 形变）");
	}

	private MmdFaceTarget EditRowTarget(int row)
	{
		int num = _editPage * 9 + row;
		if (num >= 0 && num < _editIndices.Count)
		{
			int num2 = _editIndices[num];
			if (num2 >= 0 && num2 < MmdFaceMap.Targets.Count)
			{
				return MmdFaceMap.Targets[num2];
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
		int num = (count + 9 - 1) / 9;
		if (num < 1)
		{
			num = 1;
		}
		if (_editPage >= num)
		{
			_editPage = num - 1;
		}
		for (int j = 0; j < 9; j++)
		{
			if (!(_editRowLabels[j] == null))
			{
				MmdFaceTarget mmdFaceTarget = EditRowTarget(j);
				(_editRowLabels[j]).text = ((mmdFaceTarget != null) ? (ShortShapeLabel(mmdFaceTarget.BlendShape) + GateSuffix(mmdFaceTarget.BlendShape)) : "");
			}
		}
		if (_editInfoLabel != null)
		{
			(_editInfoLabel).text = count + " 个 Gogh 形变（morph=1 合并）  " + (_editPage + 1) + "/" + num;
		}
		UpdateMapPreviewVisuals();
	}

	private void SyncEditInputs()
	{
		for (int i = 0; i < 9; i++)
		{
			InputField val = _editRowInputs[i];
			if (!(val == null) && !val.isFocused)
			{
				MmdFaceTarget mmdFaceTarget = EditRowTarget(i);
				SafeSetInputText(val, (mmdFaceTarget != null) ? MmdFaceMap.FormatScale(mmdFaceTarget.Scale) : "");
			}
		}
		SyncGateInput();
	}

	private void OnEditRowInputEnd(int row, string text)
	{
		MmdFaceTarget mmdFaceTarget = EditRowTarget(row);
		if (mmdFaceTarget != null)
		{
			if (MmdFaceMap.TryParseScale(text, out var scale))
			{
				SetEditRowScale(mmdFaceTarget, scale);
			}
			else
			{
				SyncEditInputs();
			}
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
		int num = _editPage * 9 + row;
		if (num < 0 || num >= _editIndices.Count)
		{
			return;
		}
		int index = _editIndices[num];
		MmdFaceTarget mmdFaceTarget = MmdFaceMap.Targets[index];
		if (_previewMorph == mmdFaceTarget.Morph)
		{
			ClearFacePreview(silent: true);
		}
		MmdFaceMap.RemoveBindingAt(index);
		MmdFaceMap.SaveMap(FaceMapPath());
		if (string.IsNullOrEmpty(_editMorph) || MmdFaceMap.CountForMorph(_editMorph) == 0)
		{
			if (_morphEditPanel != null)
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
		SetStatus("已删除形变: " + ShortShapeLabel(mmdFaceTarget.BlendShape));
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
		if (_editAddScaleInput != null && !MmdFaceMap.TryParseScale(_editAddScaleInput.text, out scale))
		{
			scale = 1f;
		}
		MmdFaceMap.AddBinding(_editMorph, _editTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		int num = MmdFaceMap.CountForMorph(_editMorph);
		_editPage = (num - 1) / 9;
		_editTarget = null;
		if (_editTargetLabel != null)
		{
			(_editTargetLabel).text = "选形变";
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
		if (_sumModeLabel != null)
		{
			(_sumModeLabel).text = MmdFaceMap.SumModeLabel;
		}
	}

	private void CycleSumMode()
	{
		MmdFaceMap.SetSumMode((MmdFaceMap.SumMode == "Max") ? "Normalize" : "Max");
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
		bool flag = !string.IsNullOrEmpty(_editTarget);
		if (_editGateInput != null && !_editGateInput.isFocused)
		{
			SafeSetInputText(_editGateInput, flag ? MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_editTarget)) : "");
		}
		if (_editGateInfo != null)
		{
			(_editGateInfo).text = (flag ? (MmdFaceMap.GateGroupKey(_editTarget) + " " + MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_editTarget)) + " / 1.00") : "未选形变");
		}
		bool flag2 = !string.IsNullOrEmpty(_mapAddTarget);
		if (_mapGateInput != null && !_mapGateInput.isFocused)
		{
			SafeSetInputText(_mapGateInput, flag2 ? MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_mapAddTarget)) : "");
		}
		if (_mapGateInfo != null)
		{
			(_mapGateInfo).text = (flag2 ? (MmdFaceMap.GateGroupKey(_mapAddTarget) + " " + MmdFaceMap.FormatGate(MmdFaceMap.GetGateRatio(_mapAddTarget))) : "未选");
		}
	}

	private void ApplyEditGate()
	{
		if (string.IsNullOrEmpty(_editTarget))
		{
			SetStatus("请先选择要设置门禁的 Gogh 形变");
			return;
		}
		float scale = 1f;
		if (_editGateInput != null && !MmdFaceMap.TryParseScale(_editGateInput.text, out scale))
		{
			scale = 1f;
		}
		scale = Mathf.Clamp(scale, 0f, 1f);
		MmdFaceMap.SetGateRatio(_editTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		float gateRatio = MmdFaceMap.GetGateRatio(_editTarget);
		RefreshPreviewForGate(_editTarget, gateRatio * 100f);
		ReapplyFaceScales();
		SyncEditInputs();
		ApplyEditPage();
		UpdateMapPreviewVisuals();
		SetStatus("已设置门禁: " + FaceShapeMeta.GroupDisplay(MmdFaceMap.GateGroupKey(_editTarget)) + "(" + MmdFaceMap.GateGroupKey(_editTarget) + ") = " + MmdFaceMap.FormatGate(gateRatio));
	}

	private void ApplyMapGate()
	{
		if (string.IsNullOrEmpty(_mapAddTarget))
		{
			SetStatus("请先选择要设置门禁的 Gogh 形变");
			return;
		}
		float scale = 1f;
		if (_mapGateInput != null && !MmdFaceMap.TryParseScale(_mapGateInput.text, out scale))
		{
			scale = 1f;
		}
		scale = Mathf.Clamp(scale, 0f, 1f);
		MmdFaceMap.SetGateRatio(_mapAddTarget, scale);
		MmdFaceMap.SaveMap(FaceMapPath());
		float gateRatio = MmdFaceMap.GetGateRatio(_mapAddTarget);
		RefreshPreviewForGate(_mapAddTarget, gateRatio * 100f);
		ReapplyFaceScales();
		SyncGateInput();
		ApplyMapPage();
		UpdateMapPreviewVisuals();
		SetStatus("已设置门禁: " + FaceShapeMeta.GroupDisplay(MmdFaceMap.GateGroupKey(_mapAddTarget)) + "(" + MmdFaceMap.GateGroupKey(_mapAddTarget) + ") = " + MmdFaceMap.FormatGate(gateRatio));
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

	private void BuildPickerPanel()
	{
		if (_pickerPanel != null)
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
		(component).localScale = new Vector3(1.2f, 1.2f, 1f);
		Image val = _pickerPanel.AddComponent<Image>();
		Sprite val2 = NativeUi.BgSprite();
		if (val2 != null)
		{
			val.sprite = val2;
			val.type = Image.Type.Sliced;
			val.pixelsPerUnitMultiplier = 2f;
			(val).color = Color.white;
		}
		else
		{
			val.sprite = Ui.White();
			(val).color = new Color(0.04f, 0.09f, 0.15f, 0.96f);
		}
		Color color = new Color(0.76f, 0.82f, 0.88f, 1f);
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickClose", "X", 14f, new Vector2(14f, -10f), new Vector2(26f, 22f), () =>
		{
			if (_previewMorph == null && _previewShapes.Count > 0)
			{
				ClearFacePreview(silent: true);
			}
			if (_pickerPanel != null)
			{
				_pickerPanel.SetActive(false);
			}
		}, out var labelTmp);
		_pickerTitleLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickTitle", "选择", 15f, new Vector2(44f, -10f), new Vector2(270f, 22f), Color.white, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickPrev", "上一页", 12f, new Vector2(14f, -40f), new Vector2(72f, 24f), () =>
		{
			if (_pickerPage > 0)
			{
				_pickerPage--;
				ApplyPickerPage();
			}
		}, out labelTmp);
		_pickerPageLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickPage", "1/1", 12f, new Vector2(92f, -40f), new Vector2(60f, 24f), color, TextAlignmentOptions.Left);
		NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickNext", "下一页", 12f, new Vector2(156f, -40f), new Vector2(84f, 24f), () =>
		{
			if ((_pickerPage + 1) * 9 < _pickerOptions.Count)
			{
				_pickerPage++;
				ApplyPickerPage();
			}
		}, out labelTmp);
		Button val3 = NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickCatPrev", "<类", 12f, new Vector2(14f, -70f), new Vector2(56f, 24f), () =>
		{
			StepPickerCategory(-1);
		}, out labelTmp);
		_pickerCatPrevGo = ((Component)val3).gameObject;
		_pickerCatLabel = NativeUi.CreateLabel(_pickerPanel.transform, "PickCat", "", 12f, new Vector2(74f, -70f), new Vector2(190f, 24f), color, TextAlignmentOptions.Left);
		Button val4 = NativeUi.CreateButton(_pickerPanel.transform, primary: false, "BtnPickCatNext", "类>", 12f, new Vector2(268f, -70f), new Vector2(58f, 24f), () =>
		{
			StepPickerCategory(1);
		}, out labelTmp);
		_pickerCatNextGo = ((Component)val4).gameObject;
		_pickerCatPrevGo.SetActive(false);
		_pickerCatNextGo.SetActive(false);
		for (int num = 0; num < 9; num++)
		{
			int rowIndex = num;
			float num2 = -104f - (float)num * 34f;
			NativeUi.CreateButton(_pickerPanel.transform, primary: false, "PickRow" + num, "", 12f, new Vector2(14f, num2), new Vector2(230f, 28f), () =>
			{
				OnPickerRow(rowIndex);
			}, out var labelTmp2);
			_pickerButtonLabels[num] = labelTmp2;
			NativeUi.CreateButton(_pickerPanel.transform, primary: false, "PickPreview" + num, "试", 12f, new Vector2(248f, num2), new Vector2(78f, 28f), () =>
			{
				PreviewPickerRow(rowIndex);
			}, out labelTmp);
		}
		_pickerPanel.SetActive(false);
	}

	private void OpenPicker(int mode)
	{
		BuildPickerPanel();
		_pickerForEdit = mode == 1 && _morphEditPanel != null && _morphEditPanel.activeSelf;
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
			(_pickerTitleLabel).text = "选择 VMD morph";
		}
		else
		{
			EnsureFaceCategories();
			_pickerCategoryIndex = 0;
			_pickerOptions.Clear();
			_pickerOptions.AddRange(_faceCategoryShapes[_faceCategoryNames[0]]);
			(_pickerTitleLabel).text = "选择模型形变（分类）";
			if (_pickerCatPrevGo != null)
			{
				_pickerCatPrevGo.SetActive(true);
			}
			if (_pickerCatNextGo != null)
			{
				_pickerCatNextGo.SetActive(true);
			}
			UpdatePickerCategoryLabel();
		}
		if (mode == 0)
		{
			if (_pickerCatPrevGo != null)
			{
				_pickerCatPrevGo.SetActive(false);
			}
			if (_pickerCatNextGo != null)
			{
				_pickerCatNextGo.SetActive(false);
			}
			if (_pickerCatLabel != null)
			{
				(_pickerCatLabel).text = "";
			}
		}
		if (_pickerPanel != null)
		{
			_pickerPanel.transform.SetAsLastSibling();
		}
		_pickerPanel.SetActive(true);
		ApplyPickerPage();
	}

	private void UpdatePickerCategoryLabel()
	{
		if (_pickerCatLabel != null)
		{
			EnsureFaceCategories();
			(_pickerCatLabel).text = "类别: " + _faceCategoryNames[_pickerCategoryIndex] + " (" + (_pickerCategoryIndex + 1) + "/" + _faceCategoryNames.Count + ")";
		}
	}

	private void StepPickerCategory(int delta)
	{
		if (_pickerMode == 1)
		{
			EnsureFaceCategories();
			int count = _faceCategoryNames.Count;
			_pickerCategoryIndex = (_pickerCategoryIndex + delta + count) % count;
			_pickerOptions.Clear();
			_pickerOptions.AddRange(_faceCategoryShapes[_faceCategoryNames[_pickerCategoryIndex]]);
			_pickerPage = 0;
			UpdatePickerCategoryLabel();
			ApplyPickerPage();
		}
	}

	private void ApplyPickerPage()
	{
		for (int i = 0; i < 9; i++)
		{
			if (!(_pickerButtonLabels[i] == null))
			{
				int num = _pickerPage * 9 + i;
				string text = "";
				if (num >= 0 && num < _pickerOptions.Count)
				{
					text = ((_pickerMode == 1) ? ShortShapeLabel(_pickerOptions[num]) : _pickerOptions[num]);
				}
				(_pickerButtonLabels[i]).text = text;
			}
		}
		if (_pickerPageLabel != null)
		{
			int num2 = (_pickerOptions.Count + 9 - 1) / 9;
			if (num2 < 1)
			{
				num2 = 1;
			}
			(_pickerPageLabel).text = _pickerPage + 1 + "/" + num2;
		}
	}

	private void PreviewPickerRow(int row)
	{
		if (_pickerMode != 1)
		{
			return;
		}
		int num = _pickerPage * 9 + row;
		if (num < 0 || num >= _pickerOptions.Count)
		{
			return;
		}
		string text = _pickerOptions[num];
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull(AvatarRoot))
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
		int num = _pickerPage * 9 + row;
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
			if (_mapAddMorphInput != null)
			{
				_mapAddMorphInput.text = text;
			}
		}
		else if (_pickerForEdit)
		{
			_editTarget = text;
			if (_editTargetLabel != null)
			{
				(_editTargetLabel).text = ShortShapeLabel(text);
			}
			SyncGateInput();
		}
		else
		{
			_mapAddTarget = text;
			if (_mapAddTargetLabel != null)
			{
				(_mapAddTargetLabel).text = ShortShapeLabel(text);
			}
			SyncGateInput();
		}
		if (_pickerPanel != null)
		{
			_pickerPanel.SetActive(false);
		}
	}

	private void BuildMorphPreview(string morph, Dictionary<string, float> dest)
	{
		dest.Clear();
		Dictionary<string, float> dictionary = new Dictionary<string, float>(StringComparer.Ordinal);
		for (int i = 0; i < MmdFaceMap.Targets.Count; i++)
		{
			MmdFaceTarget mmdFaceTarget = MmdFaceMap.Targets[i];
			if (!(mmdFaceTarget.Morph != morph))
			{
				float num = mmdFaceTarget.Scale * 100f;
				if (dictionary.TryGetValue(mmdFaceTarget.BlendShape, out var value))
				{
					dictionary[mmdFaceTarget.BlendShape] = MmdFaceMap.Accumulate(value, num);
				}
				else
				{
					dictionary[mmdFaceTarget.BlendShape] = num;
				}
			}
		}
		foreach (KeyValuePair<string, float> item in dictionary)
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
		foreach (KeyValuePair<string, float> item in GateFaceWeights(shapes))
		{
			if (text.Length > 0)
			{
				text += " + ";
			}
			text = text + ShortShapeLabel(item.Key) + " " + item.Value.ToString("0.#");
		}
		return text;
	}

	private bool StartFacePreview(Dictionary<string, float> shapes, string morphName, string statusLabel)
	{
		ModelMotion modelMotion = CurrentMotion();
		if (modelMotion == null)
		{
			if (AvatarLocator.IsNull(AvatarRoot))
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
			if (AvatarLocator.IsNull(AvatarRoot))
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
		string statusLabel = "预览(morph=1): " + text + " → " + DescribePreviewShapes2(dictionary);
		StartFacePreview(dictionary, text, statusLabel);
	}

	private void ApplyFacePreview(ModelMotion st)
	{
		if (st != null && st.HasFacePreview)
		{
			st.FacePreview = new Dictionary<string, float>(_previewShapes, StringComparer.Ordinal);
			UpdateFaceDriver(st);
		}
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
			if (AvatarLocator.IsNull(AvatarRoot))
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
		for (int i = 0; i < 9; i++)
		{
			TextMeshProUGUI val = _faceRowPreviewLabels[i];
			if (!(val == null))
			{
				string text = FaceRowShape(i);
				bool flag = text != null && modelMotion != null && modelMotion.HasFacePreview && _previewMorph == null && _previewShapes.Count == 1 && _previewShapes.ContainsKey(text);
				(val).text = (flag ? "试0" : "试1");
			}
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
		for (int i = 0; i < 9; i++)
		{
			TextMeshProUGUI val = _mapRowPreviewLabels[i];
			if (!(val == null))
			{
				string text = MapRowMorph(i);
				bool flag = text != null && _previewMorph != null && text == _previewMorph;
				(val).text = (flag ? "试0" : "试1");
			}
		}
		if (_editPreviewLabel != null)
		{
			(_editPreviewLabel).text = ((_previewMorph != null && _editMorph != null && _previewMorph == _editMorph) ? "试0" : "试1");
		}
		if (_mapPreviewLabel != null)
		{
			if (_previewShapes.Count == 0)
			{
				(_mapPreviewLabel).text = "预览: 关（点「试1」按整条 morph 组合预览）";
			}
			else if (_previewMorph != null)
			{
				(_mapPreviewLabel).text = "预览(morph=1): " + _previewMorph + "\n→ " + DescribePreviewShapes();
			}
			else
			{
				(_mapPreviewLabel).text = "预览形变: " + DescribePreviewShapes();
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
			if (AvatarLocator.IsNull(AvatarRoot))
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

        /// <summary>每个模型一份动作状态（骨骼映射 + 动作 + 播放时间 + 足IK 基准）。</summary>
        private class ModelMotion
        {
            public Animator Animator;
            public Dictionary<HumanBodyBones, Transform> BoneMap;
            public VmdMotion Motion;
            public string MotionName;
            public bool HasMotionData;
            public float Time;
            public bool Playing;
            public bool Paused;
            public bool BaselineReady;
            public Vector3 HipsStartPos;
            public Vector3 RootStartPos;
            public Vector3 FootRestL;
            public Vector3 FootRestR;
            public Vector3 ToeRestVecL;
            public Vector3 ToeRestVecR;
            public Vector3 IkRestL;
            public Vector3 IkRestR;
            public Transform Root;
            public AvatarBlendShapeProxy FaceProxy;
            public Dictionary<string, float> DirectFace;
            public Dictionary<string, float> LastMorphs;
            public bool HasFaceInput;
            public Dictionary<string, float> ManualDirect;
            public bool HasFaceManual;
            public bool HasFacePreview;
            public Dictionary<string, float> FacePreview;
            public bool DirectMode;
            public AvatarBlendShapeProxy DirectProxy;
            public List<FaceBinding> FaceBindings;
            public List<string> FaceBindingNames;
            public float[] FaceBaseWeights;
            public float[] FaceWrittenWeights;
        }

        /// <summary>清理已销毁模型（换房间/玩家离开）留下的动作状态，避免字典无限增长。</summary>
        private void PruneStaleMotions()
        {
            if (_modelMotions.Count == 0)
            {
                return;
            }
            List<Transform> stale = null;
            foreach (KeyValuePair<Transform, ModelMotion> kv in _modelMotions)
            {
                if (AvatarLocator.IsNull(kv.Key))
                {
                    if (stale == null) stale = new List<Transform>();
                    stale.Add(kv.Key);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
                    if (_modelMotions.TryGetValue(stale[i], out ModelMotion staleMotion))
                    {
                        ResetFace(staleMotion);
                    }
                    _modelMotions.Remove(stale[i]);
                }
            }
        }

        private ModelMotion CurrentMotion()
        {
            if (AvatarLocator.IsNull(AvatarRoot))
            {
                return null;
            }
            if (!_modelMotions.TryGetValue(AvatarRoot, out ModelMotion m))
            {
                m = new ModelMotion();
                _modelMotions[AvatarRoot] = m;
            }
            m.Animator = Animator;
            m.BoneMap = _boneMap;
            m.Root = AvatarRoot;
            return m;
        }

        private void ClearMotionFor(ModelMotion cm)
        {
            if (cm == null)
            {
                return;
            }
            cm.Motion = null;
            cm.MotionName = "";
            cm.HasMotionData = false;
            cm.Playing = false;
            cm.Paused = false;
            cm.BaselineReady = false;
            cm.Time = 0f;
            ResetFace(cm);
        }

        private void ApplyPoseTo(ModelMotion cm, Dictionary<HumanBodyBones, Quaternion> rotations)
        {
            if (cm == null || cm.BoneMap == null)
            {
                return;
            }
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in rotations)
            {
                if (cm.BoneMap.TryGetValue(kv.Key, out Transform t) && !AvatarLocator.IsNull(t))
                {
                    t.localRotation = kv.Value;
                }
            }
        }

        /// <summary>把 VMD 某一帧的姿势（旋转 + センター 位置 + 足IK）应用到指定模型上。</summary>
        private void ApplyVmdFrame(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame)
        {
            if (m == null || boneMap == null || boneMap.Count == 0)
            {
                return;
            }
            Dictionary<HumanBodyBones, Quaternion> rot = VmdParser.SampleAtInterp(m, frame);
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in rot)
            {
                if (boneMap.TryGetValue(kv.Key, out Transform t) && !AvatarLocator.IsNull(t))
                {
                    t.localRotation = kv.Value;
                }
            }
            // 全身位移：有些动作把位移放在 グルーブ 或 全ての親 上，不只是 センター。
            if (boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hipsT) && !AvatarLocator.IsNull(hipsT))
            {
                Vector3 root = VmdParser.SampleRootPos(m, frame);
                hipsT.localPosition = st.HipsStartPos + BoneMapper.MmdPosToUnity(root - st.RootStartPos);
            }
            // 足ＩＫ → 双腿 2 骨 IK
            ApplyLegIK(m, boneMap, st, frame);
            // 足尖ＩＫ是 MMD 的单骨 IK（控制脚踝/脚掌），映射为 gogh 脚骨的滚转
            ApplyToeIK(m, boneMap, st, frame);
            // VMD morph → 游戏 blendshape 表情
            ApplyFaceFrame(m, st, frame);
        }

        /// <summary>记录播放起点时双脚的世界位置与 足ＩＫ 第 0 帧位置，作为 IK 的相对基准。</summary>
        private void CaptureLegIkRest(Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st)
        {
            st.FootRestL = st.FootRestR = Vector3.zero;
            st.ToeRestVecL = st.ToeRestVecR = Vector3.zero;
            st.IkRestL = st.IkRestR = Vector3.zero;
            if (boneMap == null)
            {
                return;
            }
            if (boneMap.TryGetValue(HumanBodyBones.LeftFoot, out Transform lf) && !AvatarLocator.IsNull(lf))
            {
                st.FootRestL = lf.position;
                if (boneMap.TryGetValue(HumanBodyBones.LeftToes, out Transform lt) && !AvatarLocator.IsNull(lt))
                {
                    st.ToeRestVecL = lt.position - lf.position;
                }
            }
            if (boneMap.TryGetValue(HumanBodyBones.RightFoot, out Transform rf) && !AvatarLocator.IsNull(rf))
            {
                st.FootRestR = rf.position;
                if (boneMap.TryGetValue(HumanBodyBones.RightToes, out Transform rt) && !AvatarLocator.IsNull(rt))
                {
                    st.ToeRestVecR = rt.position - rf.position;
                }
            }
            if (st.Motion != null)
            {
                st.IkRestL = VmdParser.SampleBonePos(st.Motion, "左足ＩＫ", 0f);
                st.IkRestR = VmdParser.SampleBonePos(st.Motion, "右足ＩＫ", 0f);
            }
        }

        /// <summary>用 足ＩＫ 目标位置驱动双腿 2 骨 IK（脚摆位 + 膝盖弯曲）。</summary>
        private void ApplyLegIK(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame)
        {
            // 只在 VMD 明确启用足IK时覆盖FK腿；关闭时保留重定向得到的FK腿旋转。
            if (VmdParser.IsIkEnabled(m, "左足ＩＫ", frame))
            {
                ApplyLegIKOne(m, boneMap, frame, "左足ＩＫ", HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, st.IkRestL, st.FootRestL);
            }
            if (VmdParser.IsIkEnabled(m, "右足ＩＫ", frame))
            {
                ApplyLegIKOne(m, boneMap, frame, "右足ＩＫ", HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, st.IkRestR, st.FootRestR);
            }
        }

        /// <summary>
        /// MMD 足尖ＩＫ（左つま先ＩＫ/右つま先ＩＫ）本身是控制脚踝（足首）的单骨 IK。
        /// gogh 模型没有脚踝 IK 控制骨，只有脚趾/脚掌旋转骨，因此这里按用户要求把足尖 IK
        /// 的位置偏移和 rotation 都映射到 gogh 的 LeftToes/RightToes，而不是 LeftFoot/RightFoot
        /// （不再扭脚腕）。带权重的脚趾变形骨（足先EX）仍由 BoneMapper 的 FK 映射负责。
        /// </summary>
        private void ApplyToeIK(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, float frame)
        {
            if (m == null || boneMap == null || st == null)
            {
                return;
            }
            if (VmdParser.IsIkEnabled(m, "左つま先ＩＫ", frame))
            {
                ApplyToeIKOne(m, boneMap, frame, "左つま先ＩＫ", HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, st.ToeRestVecL);
            }
            if (VmdParser.IsIkEnabled(m, "右つま先ＩＫ", frame))
            {
                ApplyToeIKOne(m, boneMap, frame, "右つま先ＩＫ", HumanBodyBones.RightFoot, HumanBodyBones.RightToes, st.ToeRestVecR);
            }
        }

        private void ApplyToeIKOne(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, float frame, string ikName, HumanBodyBones footBone, HumanBodyBones toeBone, Vector3 toeRestVec)
        {
            if (!m.BoneTracks.TryGetValue(ikName, out List<VmdBoneFrame> track) || track == null || track.Count == 0)
            {
                return;
            }
            if (toeRestVec.sqrMagnitude < 1e-8f)
            {
                return;
            }
            if (!boneMap.TryGetValue(footBone, out Transform foot) || !boneMap.TryGetValue(toeBone, out Transform toe))
            {
                return;
            }
            if (AvatarLocator.IsNull(foot) || AvatarLocator.IsNull(toe))
            {
                return;
            }
            // 足尖ＩＫ 的位置是相对静止脚形的局部偏移；用 gogh 自己的脚→趾向量做基准，
            // 只追加相对滚转，避免零位移轨道把脚掰回 T-pose。
            Vector3 delta = BoneMapper.MmdPosToUnity(VmdParser.SampleBonePos(m, ikName, frame));
            Transform hipsT = null;
            boneMap.TryGetValue(HumanBodyBones.Hips, out hipsT);
            bool hasRoot = !AvatarLocator.IsNull(hipsT) && !AvatarLocator.IsNull(hipsT.parent);
            if (hasRoot)
            {
                delta = hipsT.parent.rotation * delta;
            }
            Vector3 targetVec = toeRestVec + delta;
            if (targetVec.sqrMagnitude < 1e-8f)
            {
                return;
            }
            Quaternion roll = Quaternion.FromToRotation(toeRestVec, targetVec);
            // 很多动作（如 [A]ddiction）足尖 IK 的位置是 0，只动目标 rotation；只取位置会完全看不到脚趾变化。
            // VMD rotation 是相对控制骨自身 local axes 的，必须用 つま先ＩＫ 的静止朝向共轭后再当世界旋转，
            // 否则原本的“上下”会变成绕世界 Y 的“左右扭”。
            Quaternion targetLocal = BoneMapper.MmdToUnityQuat(VmdParser.SampleBoneLocal(m, ikName, frame));
            Quaternion targetRest = BoneMapper.ToeIkTargetRest;
            Quaternion targetRot = targetRest * targetLocal * Quaternion.Inverse(targetRest);
            toe.rotation = targetRot * roll * toe.rotation;
        }

        private void ApplyLegIKOne(VmdMotion m, Dictionary<HumanBodyBones, Transform> boneMap, float frame, string ikName, HumanBodyBones upBone, HumanBodyBones lowBone, HumanBodyBones footBone, Vector3 ikRest, Vector3 footRest)
        {
            if (boneMap == null || !m.BoneTracks.TryGetValue(ikName, out List<VmdBoneFrame> track) || track == null || track.Count == 0)
            {
                return;
            }
            if (!boneMap.TryGetValue(upBone, out Transform upper) || !boneMap.TryGetValue(lowBone, out Transform lower) || !boneMap.TryGetValue(footBone, out Transform foot))
            {
                return;
            }
            if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
            {
                return;
            }
            // 足ＩＫ 是 MMD 世界坐标；乘以头像根旋转（hipsT.parent.rotation）转到 gogh 场景空间
            Transform hipsT = null;
            boneMap.TryGetValue(HumanBodyBones.Hips, out hipsT);
            bool hasRoot = !AvatarLocator.IsNull(hipsT) && !AvatarLocator.IsNull(hipsT.parent);
            Vector3 delta = BoneMapper.MmdPosToUnity(VmdParser.SampleBonePos(m, ikName, frame) - ikRest);
            if (hasRoot)
            {
                delta = hipsT.parent.rotation * delta;
            }
            Vector3 target = footRest + delta;
            Vector3 pole = !AvatarLocator.IsNull(hipsT) ? hipsT.forward : Vector3.forward;
            SolveTwoBoneIK(upper, lower, foot, target, pole);
        }

        /// <summary>2 骨 IK：把脚摆到 target，弯曲 upper/lower。gogh 腿长轴 = 局部 +Y。</summary>
        private void SolveTwoBoneIK(Transform upper, Transform lower, Transform foot, Vector3 target, Vector3 pole)
        {
            Vector3 hip = upper.position;
            Vector3 knee = lower.position;
            float l1 = Vector3.Distance(hip, knee);
            float l2 = Vector3.Distance(knee, foot.position);
            if (l1 < 1e-4f || l2 < 1e-4f)
            {
                return;
            }
            Vector3 toTarget = target - hip;
            float d = toTarget.magnitude;
            if (d < 1e-5f)
            {
                return;
            }
            Vector3 dir = toTarget / d;
            d = Mathf.Clamp(d, Mathf.Abs(l1 - l2) + 1e-4f, l1 + l2 - 1e-4f);

            float a = (l1 * l1 - l2 * l2 + d * d) / (2f * d);
            Vector3 kneeCenter = hip + dir * a;
            float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));

            Vector3 poleProj = pole - dir * Vector3.Dot(pole, dir);
            if (poleProj.sqrMagnitude < 1e-6f)
            {
                poleProj = Vector3.Cross(dir, Vector3.up);
            }
            poleProj = poleProj.normalized;
            Vector3 kneeTarget = kneeCenter + poleProj * h;

            Vector3 upDir = (upper.rotation * Vector3.up).normalized;
            Quaternion upRot = Quaternion.FromToRotation(upDir, (kneeTarget - hip).normalized);
            upper.rotation = upRot * upper.rotation;

            // 大腿已转，重新取小腿当前方向（修复：之前用的是旧方向，导致二次叠加）
            Vector3 loDir = (lower.rotation * Vector3.up).normalized;
            Quaternion loRot = Quaternion.FromToRotation(loDir, (target - kneeTarget).normalized);
            lower.rotation = loRot * lower.rotation;
        }

        private bool IsHandleBone(Transform t)
        {
            return _humanByBone != null && _humanByBone.TryGetValue(t, out HumanBodyBones h) && HandleBones.Contains(h);
        }

        private void StartRotationDrag(Vector2 mouse, Transform bone, Vector3 axisLocal)
        {
            _dragStartRot = bone.localRotation;
            _dragAxisLocal = axisLocal;
            _dragAxisWorld = (bone.rotation * axisLocal).normalized;
            Vector3 camFwd = ViewCam.transform.forward;
            _dragU = Vector3.Cross(_dragAxisWorld, camFwd);
            if (_dragU.sqrMagnitude < 0.0001f)
            {
                _dragU = Vector3.Cross(_dragAxisWorld, Vector3.up);
            }
            _dragU = _dragU.normalized;
            _dragV = Vector3.Cross(_dragAxisWorld, _dragU).normalized;
            _dragBonePos = bone.position;
            _dragStartAngle = RingAngleAt(mouse, _dragBonePos, _dragU, _dragV);
        }

        private static HumanBodyBones[] UpperLowerEndOf(HumanBodyBones h)
        {
            switch (h)
            {
                case HumanBodyBones.LeftHand: return new HumanBodyBones[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm };
                case HumanBodyBones.RightHand: return new HumanBodyBones[] { HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm };
                case HumanBodyBones.LeftFoot: return new HumanBodyBones[] { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg };
                case HumanBodyBones.RightFoot: return new HumanBodyBones[] { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg };
                default: return null;
            }
        }

        /// <summary>方形手柄：2 骨 IK（抓手腕 → 大臂+手肘弯曲；抓脚踝 → 大腿+膝盖弯曲）。</summary>
        private void StartAimDrag(Vector2 mouse, Transform handleBone)
        {
            _aimUpper = null;
            _aimLower = null;
            _aimEnd = null;
            bool isHand = false;
            if (_humanByBone != null && _humanByBone.TryGetValue(handleBone, out HumanBodyBones hb))
            {
                isHand = hb == HumanBodyBones.LeftHand || hb == HumanBodyBones.RightHand;
                HumanBodyBones[] pair = UpperLowerEndOf(hb);
                if (pair != null && _boneMap != null)
                {
                    _boneMap.TryGetValue(pair[0], out _aimUpper);
                    _boneMap.TryGetValue(pair[1], out _aimLower);
                }
            }
            if (AvatarLocator.IsNull(_aimUpper) || AvatarLocator.IsNull(_aimLower))
            {
                return;
            }
            _aimEnd = handleBone;
            _upperStartLocalRot = _aimUpper.localRotation;
            _lowerStartLocalRot = _aimLower.localRotation;
            _upperStartWorldRot = _aimUpper.rotation;
            _lowerStartWorldRot = _aimLower.rotation;
            _dragBonePos = _aimUpper.position;
            _aimTargetWorld = handleBone.position;
            // 弯曲方向：手肘向后、膝盖向前（相对角色朝向）
            Vector3 hipsFwd = Vector3.forward;
            if (_boneMap != null && _boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hipsT) && !AvatarLocator.IsNull(hipsT))
            {
                hipsFwd = hipsT.forward;
            }
            _poleDir = isHand ? -hipsFwd : hipsFwd;
        }

        private void AimHandleDrag(Vector2 mouse)
        {
            if (AvatarLocator.IsNull(_aimUpper) || AvatarLocator.IsNull(_aimLower) || AvatarLocator.IsNull(_aimEnd))
            {
                return;
            }
            Ray ray = ViewCam.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f));
            Vector3 n = -ViewCam.transform.forward;
            float denom = Vector3.Dot(ray.direction, n);
            if (Mathf.Abs(denom) < 0.0001f)
            {
                return;
            }
            float t = Vector3.Dot(_aimTargetWorld - ray.origin, n) / denom;
            if (t < 0f)
            {
                return;
            }
            Vector3 target = ray.origin + ray.direction * t;
            SolveTwoBoneIK(_aimUpper, _aimLower, _aimEnd, target, _poleDir);
        }

        /// <summary>用射线打到轴环平面，算鼠标在轴环上的真实 3D 角度（修掉 2D 角度导致的上下反向）。</summary>
        private float RingAngleAt(Vector2 mouse, Vector3 bonePos, Vector3 u, Vector3 v)
        {
            Ray ray = ViewCam.ScreenPointToRay(new Vector3(mouse.x, mouse.y, 0f));
            Vector3 n = Vector3.Cross(u, v);
            float denom = Vector3.Dot(ray.direction, n);
            if (Mathf.Abs(denom) < 0.0001f)
            {
                return 0f;
            }
            float t = Vector3.Dot(bonePos - ray.origin, n) / denom;
            if (t < 0f)
            {
                return 0f;
            }
            Vector3 hit = ray.origin + ray.direction * t;
            Vector3 d = hit - bonePos;
            return Mathf.Atan2(Vector3.Dot(d, v), Vector3.Dot(d, u)) * Mathf.Rad2Deg;
        }

#if APE_DEBUG
        /// <summary>F11：打印当前选中模型、当前帧的 VMD 原始采样、重定向结果和实际骨骼变换。</summary>
        private void DumpCurrentFrameLog()
        {
            try
            {
                ModelMotion cm = CurrentMotion();
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                sb.AppendLine("[APE-FRAME] ===== FRAME DUMP BEGIN =====");
                string rootName = AvatarLocator.IsNull(AvatarRoot) ? "?" : AvatarRoot.name;
                string modelLabel = _btnSelectModelLabel != null ? _btnSelectModelLabel.text : "";
                sb.AppendLine("[APE-FRAME] model=" + rootName + " label=" + modelLabel
                    + " editMode=" + EditMode
                    + " animator=" + (AvatarLocator.IsNull(Animator) ? "null" : Animator.enabled.ToString()));
                Camera cam = !AvatarLocator.IsNull(ViewCam) ? ViewCam : AvatarLocator.GetViewCamera();
                sb.AppendLine("[APE-FRAME] viewCam=" + (AvatarLocator.IsNull(cam) ? "(null)" : cam.name)
                    + " camEnabled=" + (!AvatarLocator.IsNull(cam) && cam.enabled)
                    + " camPos=" + (AvatarLocator.IsNull(cam) ? "(null)" : FmtV3(cam.transform.position))
                    + " targetTexture=" + (AvatarLocator.IsNull(cam) || cam.targetTexture == null ? "(null)" : cam.targetTexture.name)
                    + " pixelRect=" + (AvatarLocator.IsNull(cam) ? "(null)" : (cam.pixelRect.x.ToString("F0") + "," + cam.pixelRect.y.ToString("F0") + "," + cam.pixelRect.width.ToString("F0") + "," + cam.pixelRect.height.ToString("F0")))
                    + " screen=" + Screen.width + "x" + Screen.height
                    + " canvasScale=" + (_canvas != null ? _canvas.scaleFactor.ToString("F3") : "-"));
                sb.AppendLine("[APE-FRAME] overlayActive=" + (_overlayRoot != null && _overlayRoot.activeSelf)
                    + " showBones=" + _showBones
                    + " showRings=" + _showRings
                    + " selected=" + (AvatarLocator.IsNull(SelectedBone) ? "(null)" : SelectedBone.name)
                    + " ringLines=" + (_ringLines != null ? _ringLines.Count : -1));
                if (cm == null)
                {
                    sb.AppendLine("[APE-FRAME] no selected model");
                    sb.AppendLine("[APE-FRAME] ===== FRAME DUMP END =====");
                    Log.Msg(sb.ToString());
                    SetStatus("已打印当前状态日志 (F11)");
                    return;
                }
                sb.AppendLine("[APE-FRAME] hasMotionData=" + cm.HasMotionData
                    + " playing=" + cm.Playing
                    + " paused=" + cm.Paused
                    + " time=" + cm.Time.ToString("F4")
                    + " motion=" + (string.IsNullOrEmpty(cm.MotionName) ? "(none)" : cm.MotionName)
                    + " musicReady=" + MusicReady
                    + " musicTime=" + (MusicReady ? MusicTime().ToString("F4") : "-")
                    + " musicOffset=" + _musicOffset.ToString("F2")
                    + " musicVolume=" + Mathf.RoundToInt(_musicVolume * 100f));
                sb.AppendLine("[APE-FRAME] face hasInput=" + cm.HasFaceInput
                    + " directMode=" + cm.DirectMode
                    + " proxy=" + (AvatarLocator.IsNull(cm.FaceProxy) ? "(null)" : cm.FaceProxy.name)
                    + " bindings=" + (cm.FaceBindings != null ? cm.FaceBindings.Count : -1)
                    + " morphTracks=" + (cm.Motion != null && cm.Motion.MorphTracks != null ? cm.Motion.MorphTracks.Count : -1)
                    + " lastMorphs=" + (cm.LastMorphs != null ? cm.LastMorphs.Count : -1)
                    + " directFace=" + (cm.DirectFace != null ? cm.DirectFace.Count : -1)
                    + " mapBindings=" + MmdFaceMap.Targets.Count);
                sb.AppendLine("[APE-FRAME] baseline ready=" + cm.BaselineReady
                    + " hipsStart=" + FmtV3(cm.HipsStartPos)
                    + " footRestL=" + FmtV3(cm.FootRestL)
                    + " footRestR=" + FmtV3(cm.FootRestR)
                    + " rootStart=" + FmtV3(cm.RootStartPos)
                    + " ikRestL=" + FmtV3(cm.IkRestL)
                    + " ikRestR=" + FmtV3(cm.IkRestR));
                if (cm.Motion != null)
                {
                    VmdMotion m = cm.Motion;
                    float frameRaw = cm.Time * 30f;
                    sb.AppendLine("[APE-FRAME] vmd=" + cm.MotionName + " totalFrames=" + m.LastFrame
                        + " frameRaw=" + frameRaw.ToString("F4")
                        + " frame=" + Mathf.RoundToInt(frameRaw)
                        + " boneFrames=" + m.BoneFrames.Count
                        + " tracks=" + m.BoneTracks.Count);
                    sb.AppendLine("[APE-FRAME] centerRaw=" + FmtV3(VmdParser.SampleCenterPos(m, frameRaw))
                        + " grooveRaw=" + FmtV3(VmdParser.SampleBonePos(m, "グルーブ", frameRaw))
                        + " allParentRaw=" + FmtV3(VmdParser.SampleBonePos(m, "全ての親", frameRaw))
                        + " rootRaw=" + FmtV3(VmdParser.SampleRootPos(m, frameRaw))
                        + " root0Raw=" + FmtV3(VmdParser.SampleRootPos(m, 0f)));
                    sb.AppendLine("[APE-FRAME] leftFootIk=" + VmdParser.IsIkEnabled(m, "左足ＩＫ", frameRaw)
                        + " rightFootIk=" + VmdParser.IsIkEnabled(m, "右足ＩＫ", frameRaw)
                        + " leftToeIk=" + VmdParser.IsIkEnabled(m, "左つま先ＩＫ", frameRaw)
                        + " rightToeIk=" + VmdParser.IsIkEnabled(m, "右つま先ＩＫ", frameRaw)
                        + " leftFootIkRaw=" + FmtV3(VmdParser.SampleBonePos(m, "左足ＩＫ", frameRaw))
                        + " rightFootIkRaw=" + FmtV3(VmdParser.SampleBonePos(m, "右足ＩＫ", frameRaw))
                        + " leftToeIkRaw=" + FmtV3(VmdParser.SampleBonePos(m, "左つま先ＩＫ", frameRaw))
                        + " rightToeIkRaw=" + FmtV3(VmdParser.SampleBonePos(m, "右つま先ＩＫ", frameRaw)));
                    Dictionary<string, Quaternion> mmd = VmdParser.SampleMmdLocal(m, frameRaw);
                    List<string> mmdKeys = new List<string>(mmd.Keys);
                    mmdKeys.Sort(StringComparer.Ordinal);
                    for (int i = 0; i < mmdKeys.Count; i++)
                    {
                        sb.AppendLine("[APE-FRAME] mmdRot[" + mmdKeys[i] + "]=" + FmtQ(mmd[mmdKeys[i]]));
                    }
                    Dictionary<HumanBodyBones, Quaternion> gogh = VmdParser.SampleAtInterp(m, frameRaw);
                    List<HumanBodyBones> goghKeys = new List<HumanBodyBones>(gogh.Keys);
                    goghKeys.Sort();
                    for (int i = 0; i < goghKeys.Count; i++)
                    {
                        sb.AppendLine("[APE-FRAME] goghRot[" + goghKeys[i] + "]=" + FmtQ(gogh[goghKeys[i]]));
                    }
                }
                else
                {
                    sb.AppendLine("[APE-FRAME] no VMD motion data (static pose or none)");
                }
                if (cm.BoneMap != null && cm.BoneMap.Count > 0)
                {
                    List<KeyValuePair<HumanBodyBones, Transform>> bones = new List<KeyValuePair<HumanBodyBones, Transform>>(cm.BoneMap);
                    bones.Sort((a, b) => a.Key.CompareTo(b.Key));
                    for (int i = 0; i < bones.Count; i++)
                    {
                        HumanBodyBones b = bones[i].Key;
                        Transform t = bones[i].Value;
                        if (AvatarLocator.IsNull(t))
                        {
                            sb.AppendLine("[APE-FRAME] bone[" + b + "]=<destroyed>");
                            continue;
                        }
                        sb.AppendLine("[APE-FRAME] bone[" + b + "] name=" + t.name
                            + " localRot=" + FmtQ(t.localRotation)
                            + " localPos=" + FmtV3(t.localPosition)
                            + " worldRot=" + FmtQ(t.rotation)
                            + " worldPos=" + FmtV3(t.position));
                    }
                }
                try
                {
                    if (!AvatarLocator.IsNull(ViewCam) && _boneMap != null)
                    {
                        HumanBodyBones[] sample = new HumanBodyBones[]
                        {
                            HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
                        };
                        System.Text.StringBuilder screenLine = new System.Text.StringBuilder("[APE-FRAME] screenSamples");
                        for (int i = 0; i < sample.Length; i++)
                        {
                            Transform t;
                            if (!_boneMap.TryGetValue(sample[i], out t) || AvatarLocator.IsNull(t)) continue;
                            Vector3 sp = ViewCam.WorldToScreenPoint(t.position);
                            screenLine.Append(" ").Append(sample[i]).Append("=")
                                .Append(sp.x.ToString("F0")).Append(",").Append(sp.y.ToString("F0")).Append(",").Append(sp.z.ToString("F2"));
                        }
                        sb.AppendLine(screenLine.ToString());
                    }
                    HumanBodyBones[] armBones = new HumanBodyBones[]
                    {
                        HumanBodyBones.Chest, HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                        HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                        HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightFoot, HumanBodyBones.RightToes
                    };
                    for (int i = 0; i < armBones.Length; i++)
                    {
                        HumanBodyBones b = armBones[i];
                        Transform t = (cm.BoneMap != null && cm.BoneMap.TryGetValue(b, out Transform bt)) ? bt : null;
                        if (AvatarLocator.IsNull(t))
                        {
                            sb.AppendLine("[APE-FRAME] boneInfo[" + b + "]=<missing>");
                            continue;
                        }
                        Transform p = t.parent;
                        string pName = AvatarLocator.IsNull(p) ? "(null)" : p.name;
                        bool pHuman = !AvatarLocator.IsNull(p) && _humanByBone != null && _humanByBone.ContainsKey(p);
                        string ppName = (!AvatarLocator.IsNull(p) && !AvatarLocator.IsNull(p.parent)) ? p.parent.name : "(null)";
                        string gparent = BoneMapper.GoghParent.TryGetValue(b, out HumanBodyBones gp) ? gp.ToString() : "(none)";
                        string gw = BoneMapper.GoghWorld.TryGetValue(b, out Quaternion wb) ? FmtQ(wb) : "(none)";
                        string bl = _bindPoseLocal != null && _bindPoseLocal.TryGetValue(b, out Quaternion lb) ? FmtQ(lb) : "(none)";
                        sb.AppendLine("[APE-FRAME] boneInfo[" + b + "] name=" + t.name + " parent=" + pName + " parentHuman=" + pHuman + " parentParent=" + ppName
                            + " goghParent=" + gparent + " bindWorld=" + gw + " bindLocal=" + bl
                            + " localScale=" + FmtV3(t.localScale) + " lossyScale=" + FmtV3(t.lossyScale));
                    }

                    var smrs = AvatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    sb.AppendLine("[APE-FRAME] smrCount=" + (smrs != null ? smrs.Length : 0));
                    if (smrs != null)
                    {
                        for (int si = 0; si < smrs.Length; si++)
                        {
                            SkinnedMeshRenderer smr = smrs[si];
                            if (AvatarLocator.IsNull(smr)) continue;
                            Mesh mesh = smr.sharedMesh;
                            int matched = 0;
                            System.Text.StringBuilder detail = new System.Text.StringBuilder();
                            if (!AvatarLocator.IsNull(mesh))
                            {
                                var bindposes = mesh.bindposes;
                                var bones = smr.bones;
                                if (bindposes != null && bones != null)
                                {
                                    for (int j = 0; j < bones.Length && j < bindposes.Length; j++)
                                    {
                                        Transform bone = bones[j];
                                        if (AvatarLocator.IsNull(bone)) continue;
                                        if (!_humanByBone.TryGetValue(bone, out HumanBodyBones hb)) continue;
                                        matched++;
                                        if (hb == HumanBodyBones.Chest || hb == HumanBodyBones.LeftShoulder || hb == HumanBodyBones.RightShoulder
                                            || hb == HumanBodyBones.LeftUpperArm || hb == HumanBodyBones.RightUpperArm)
                                        {
                                            Matrix4x4 bind = bindposes[j];
                                            Quaternion bindRot = Quaternion.LookRotation(new Vector3(bind.m02, bind.m12, bind.m22), new Vector3(bind.m01, bind.m11, bind.m21));
                                            Quaternion bWorld = Quaternion.Inverse(bindRot);
                                            float det = bind.m00 * (bind.m11 * bind.m22 - bind.m12 * bind.m21)
                                                - bind.m01 * (bind.m10 * bind.m22 - bind.m12 * bind.m20)
                                                + bind.m02 * (bind.m10 * bind.m21 - bind.m11 * bind.m20);
                                            detail.Append(" ").Append(hb).Append("=").Append(FmtQ(bWorld)).Append(" det=").Append(det.ToString("F3"));
                                        }
                                    }
                                }
                            }
                            sb.AppendLine("[APE-FRAME] smr[" + si + "] name=" + smr.name + " humanoid=" + matched
                                + " rot=" + FmtQ(smr.transform.rotation) + " scale=" + FmtV3(smr.transform.lossyScale) + detail.ToString());
                        }
                    }
                }
                catch (Exception ex)
                {
                    sb.AppendLine("[APE-FRAME] retarget diagnostics failed: " + ex.Message);
                }

                sb.AppendLine("[APE-FRAME] ===== FRAME DUMP END =====");
                Log.Msg(sb.ToString());
                SetStatus("已打印当前帧日志 (F11)");
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-FRAME] dump failed: " + ex);
                SetStatus("打印日志失败: " + ex.Message);
            }
        }

        private static string FmtQ(Quaternion q)
        {
            return "(" + q.x.ToString("F6") + "," + q.y.ToString("F6") + "," + q.z.ToString("F6") + "," + q.w.ToString("F6") + ")";
        }

        private static string FmtV3(Vector3 v)
        {
            return "(" + v.x.ToString("F5") + "," + v.y.ToString("F5") + "," + v.z.ToString("F5") + ")";
        }
#endif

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
            UpdateMusicControls();
        }
    }
}
