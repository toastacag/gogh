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
public Transform AvatarRoot;
public Animator Animator;
public Camera ViewCam;
public List<Transform> Bones = new List<Transform>();
public List<int> BoneParents = new List<int>();
public Transform SelectedBone;
public bool EditMode { get; private set; }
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
private const int MaxUndo = 200;
private float _nextLocate;
private float _nextMotionPrune;
private float _nextProbe;
private bool _showRings = true;
// 骨骼点层显隐开关
        private bool _showBones = true;
private Dictionary<HumanBodyBones, Transform> _boneMap;
private string _poseDir;
// 每个模型一份动作状态（多模型各自加载/播放）
        private readonly Dictionary<Transform, ModelMotion> _modelMotions = new Dictionary<Transform, ModelMotion>();
// 方形手柄（手肘/脚踝直接拖拽弯曲）
        private Dictionary<Transform, HumanBodyBones> _humanByBone;
// ---------------- 每帧入口 ----------------

        public void Update()
        {
            // 入口按钮探测：每 3 秒打印一次菜单/按钮真实状态
            if (Time.unscaledTime >= _nextProbe)
            {
                _nextProbe = Time.unscaledTime + 3f;
                NativeUi.DumpEntryButtonState("t=" + ((int)Time.unscaledTime));
            }

            // 联机同步：收包/定位/远程渲染不依赖 UI，尽早启动（装 mod 即可看到同步者动作）
            if (AvatarLocator.IsNull(AvatarRoot) && Time.unscaledTime >= _nextLocate)
            {
                _nextLocate = Time.unscaledTime + 2f;
                Locate();
            }
            SyncTick();   // 联机同步（见 PoseEditor.Sync.cs）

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
            HandleDockDrag();
            HandleAllPanelDrag();
            HandleMusicHold();
            HandleExprSliderDrag();
            HandleOverlayInput();
            HandleKeys();
            TickMusicLoad();
            TickVmdPlayback();
            TickCameraPlayback();
        }
public void LateUpdate()
        {
            LateUpdateCamera();
            UpdateOverlay();
            UpdateJointPanelLive();
            PushAllFaceInputs();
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

            // 若 Humanoid 没登记脚趾骨，直接取脚骨的第一个子骨作为脚趾
            if (!_boneMap.ContainsKey(HumanBodyBones.LeftToes) && _boneMap.TryGetValue(HumanBodyBones.LeftFoot, out Transform leftFootBone) && !AvatarLocator.IsNull(leftFootBone) && leftFootBone.childCount > 0)
            {
                _boneMap[HumanBodyBones.LeftToes] = leftFootBone.GetChild(0);
            }
            if (!_boneMap.ContainsKey(HumanBodyBones.RightToes) && _boneMap.TryGetValue(HumanBodyBones.RightFoot, out Transform rightFootBone) && !AvatarLocator.IsNull(rightFootBone) && rightFootBone.childCount > 0)
            {
                _boneMap[HumanBodyBones.RightToes] = rightFootBone.GetChild(0);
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
            Dictionary<HumanBodyBones, Vector3> worldPos = new Dictionary<HumanBodyBones, Vector3>();
            Dictionary<HumanBodyBones, bool> fromBase = new Dictionary<HumanBodyBones, bool>();
            try
            {
                var smrs = AvatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Quaternion rootInvRot = Quaternion.Inverse(AvatarRoot.rotation);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    if (AvatarLocator.IsNull(smr)) continue;
                    Mesh mesh = smr.sharedMesh;
                    if (AvatarLocator.IsNull(mesh)) continue;
                    var bindposes = mesh.bindposes;
                    var bones = smr.bones;
                    if (bindposes == null || bones == null) continue;
                    bool isBase = smr.gameObject.name == "MD_Body";
                    // bindpose 是在该 Renderer 的网格空间里；换算到 AvatarRoot 局部空间要乘上 Renderer 相对根的朝向
                    Quaternion meshRot = rootInvRot * smr.transform.rotation;
                    for (int j = 0; j < bones.Length && j < bindposes.Length; j++)
                    {
                        Transform bone = bones[j];
                        if (AvatarLocator.IsNull(bone)) continue;
                        if (!_humanByBone.TryGetValue(bone, out HumanBodyBones hb)) continue;
                        if (world.ContainsKey(hb))
                        {
                            if (!isBase) continue;
                            if (fromBase.TryGetValue(hb, out bool wasBase) && wasBase) continue;
                        }
                        Matrix4x4 bind = bindposes[j];
                        Quaternion bindRot = Quaternion.LookRotation(new Vector3(bind.m02, bind.m12, bind.m22), new Vector3(bind.m01, bind.m11, bind.m21));
                        world[hb] = meshRot * Quaternion.Inverse(bindRot);
                        // 骨骼静止位置：bindpose 原点逆变换到网格空间，再转到 AvatarRoot 本地空间
                        Vector3 bindT = new Vector3(bind.m03, bind.m13, bind.m23);
                        Vector3 posMesh = -(Quaternion.Inverse(bindRot) * bindT);
                        worldPos[hb] = AvatarRoot.InverseTransformPoint(smr.transform.TransformPoint(posMesh));
                        fromBase[hb] = isBase;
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
                Transform p = t.parent;
                if (!AvatarLocator.IsNull(p) && _humanByBone.TryGetValue(p, out HumanBodyBones pb) && world.TryGetValue(pb, out Quaternion pw))
                {
                    local[bone] = Quaternion.Inverse(pw) * kv.Value;
                    parentMap[bone] = pb;
                }
                else
                {
                    local[bone] = kv.Value;
                }
            }
            _bindPoseLocal = local;
            BoneMapper.SetupRetarget(world, parentMap);
            BoneMapper.SetupRestPositions(worldPos);
            CaptureCameraBindPose(worldPos);
            BoneMapper.SetupFingerHinges(_boneMap);
            SampleGroundPlane();
            UpdateAutoRetargetScale();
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
            StopCameraPlaybackAndRestore();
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
            RelayoutDock();
            ClearFacePreview(true);
            SetStatus("已选中模型: " + name + (wasEditing ? "（编辑态保持）" : ""));
            SyncFaceInputsFromModel();
            RefreshTexts();
            RefreshFrameDisplay();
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
            public Vector3 FootRestL;
            public Vector3 FootRestR;
            public Vector3 IkRestL;
            public Vector3 IkRestR;
            public Transform Root;
            public FaceProxy FaceProxy;
            public Dictionary<string, float> DirectFace;
            public Dictionary<string, float> LastMorphs;
            public bool HasFaceInput;
            public Dictionary<string, Vector3> MmdBasePos;
            // 全骨骼位置映射腿部 IK 的膝盖弯曲平面状态（AvatarRoot 局部空间，用于接近伸直时防抖/防翻转）
            public Vector3 AllMapLegPoleL;
            public Vector3 AllMapLegPoleR;
            public bool HasAllMapLegPoleL;
            public bool HasAllMapLegPoleR;
            // 全骨骼实验脚部世界朝向稳定状态（AvatarRoot 局部空间）
            public Quaternion AllMapFootRotL;
            public Quaternion AllMapFootRotR;
            public bool HasAllMapFootRotL;
            public bool HasAllMapFootRotR;
            // 脚朝向锁存的目标与防抖计数
            public Quaternion AllMapFootTargetL;
            public Quaternion AllMapFootTargetR;
            public Quaternion AllMapFootLastRawL;
            public Quaternion AllMapFootLastRawR;
            public int AllMapFootStableCountL;
            public int AllMapFootStableCountR;
            public Dictionary<string, float> ManualDirect;
            public bool HasFaceManual;
            public bool DirectMode;
            public FaceProxy DirectProxy;
            public List<FaceBinding> FaceBindings;
            public List<string> FaceBindingNames;
            public Dictionary<string, List<int>> FaceBindingIndex;
            public float[] FaceBaseWeights;
            public float[] FaceWrittenWeights;
            public bool HasFacePreview;
            public Dictionary<string, float> FacePreview;
            // 惯性（仅上身姿态摆动）
            public bool InertiaReady;
            public float InertiaLastFrame;
            public Vector3 InertiaPos;
            public Vector3 InertiaPosVel;
        }
    }
}
