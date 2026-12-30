using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Il2CppCinemachine;
using Il2CppProject.HomeScene.RoomScene;
using Il2CppTMPro;
using AvatarPoseEditor.MMDLoader;
using UnityEngine;
using UnityEngine.UI;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
        /// <summary>MMD 镜头 VMD 的播放/接管状态（全局一份，跟随当前选中模型的播放时钟）。</summary>
        private class StageCameraState
        {
            public VmdMotion Motion;
            public string Name = "";
            // 是否已接管主相机（缓存了相机状态并禁用了游戏的相机驱动组件）
            public bool Engaged;
            // 是否希望在相机失效（切场景）后自动重新接管
            public bool Wanted;
            // 没有模型动作时的独立镜头播放
            public bool OwnPlaying;
            public bool OwnPaused;
            // 当前采样时间（秒，30fps 时间轴）
            public float Time;
            // 接管前缓存的相机参数
            public Camera SavedCam;
            public Vector3 SavedPos;
            public Quaternion SavedRot;
            public float SavedFov;
            public bool SavedOrthographic;
            public float SavedOrthoSize;
            // 接管前缓存的房间相机组件状态
            public RoomCameraController SavedController;
            public RoomCameraData SavedRoomCameraData;
            // 被临时禁用的组件（恢复时重新启用）
            public readonly List<Behaviour> Disabled = new List<Behaviour>();
        }

        private StageCameraState _stageCam;
        private float _camScale = 0.065f;
        private bool _camBindCenter = true;
        private Vector3 _camOffset = Vector3.zero;
        private TextMeshProUGUI _btnLoadCameraLabel;
        private TextMeshProUGUI _btnCamBindLabel;
        private InputField _camScaleInput;
        private InputField _camOffsetYInput;
        // 角色根局部空间的静态注视点（标定时由静止 Hips/Head 算出，之后只跟角色根的 TRS 走，不采样任何动画骨骼）
        private bool _hasCamStaticTarget;
        private Vector3 _camStaticTargetLocal;

        private void CaptureCameraBindPose(Dictionary<HumanBodyBones, Vector3> restPos)
        {
            _hasCamStaticTarget = false;
            if (restPos == null)
            {
                return;
            }
            bool hasHips = restPos.TryGetValue(HumanBodyBones.Hips, out Vector3 hips);
            bool hasHead = restPos.TryGetValue(HumanBodyBones.Head, out Vector3 head);
            // 用静止头部位置标定注视高度（头部比躯干中点更稳定地代表角色整体高度）
            if (hasHead)
            {
                _camStaticTargetLocal = head;
                _hasCamStaticTarget = true;
            }
            else if (hasHips)
            {
                _camStaticTargetLocal = hips + Vector3.up * 0.35f;
                _hasCamStaticTarget = true;
            }
        }

        private bool HasCameraData
        {
            get
            {
                return _stageCam != null && _stageCam.Motion != null
                    && _stageCam.Motion.CameraFrames != null && _stageCam.Motion.CameraFrames.Count > 0;
            }
        }

        private StageCameraState EnsureStageCam()
        {
            if (_stageCam == null)
            {
                _stageCam = new StageCameraState();
            }
            return _stageCam;
        }

        // ---------------- 导入 / 清除 ----------------

        /// <summary>有镜头数据时清除，没有时打开文件对话框导入。</summary>
        private void ToggleCameraData()
        {
            if (HasCameraData)
            {
                ClearCamera();
                return;
            }
            ImportCamera();
        }

        private void ImportCamera()
        {
            EnsurePoseDir();
            string path = NativeFileDialogs.OpenCameraFile(_poseDir);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            if (Path.GetExtension(path).ToLowerInvariant() != ".vmd")
            {
                SetStatus("镜头数据只支持 .vmd 文件");
                return;
            }
            try
            {
                VmdMotion m = VmdParser.Load(path);
                if (m == null || m.CameraFrames == null || m.CameraFrames.Count == 0)
                {
                    SetStatus("该 VMD 不含镜头数据");
                    return;
                }
                EnsureRetargetLoaded();
                // 先解除上一次接管，再换新镜头
                StopCameraPlaybackAndRestore();
                StageCameraState st = EnsureStageCam();
                st.Motion = m;
                st.Name = Path.GetFileName(path);
                st.Time = 0f;
                st.OwnPlaying = false;
                st.OwnPaused = false;
                st.Wanted = true;
                if (AvatarLocator.IsNull(AvatarRoot))
                {
                    Locate();
                }
                EnsureCameraTakeover();
                Log.Msg("[APE-CAMERA] 导入镜头: " + st.Name + " 关键帧=" + m.CameraFrames.Count + " 末帧=" + m.CameraLastFrame + " 接管=" + st.Engaged);
                SetStatus("导入镜头: " + st.Name + " (关键帧 " + m.CameraFrames.Count + ", 末帧 " + m.CameraLastFrame + ")");
                SyncCameraUI();
                RefreshTexts();
            }
            catch (Exception ex)
            {
                Log.Error("[APE-CAMERA] 导入镜头失败: " + ex);
                SetStatus("镜头解析失败: " + ex.Message);
            }
        }

        private void ClearCamera()
        {
            StopCameraPlaybackAndRestore();
            StageCameraState st = EnsureStageCam();
            st.Motion = null;
            st.Name = "";
            st.Time = 0f;
            SyncCameraUI();
            SetStatus("已清除镜头数据");
            RefreshTexts();
        }

        /// <summary>停止镜头独立播放并解除接管，把相机组件与缓存参数写回。</summary>
        private void StopCameraPlaybackAndRestore()
        {
            StageCameraState st = EnsureStageCam();
            st.OwnPlaying = false;
            st.OwnPaused = false;
            st.Wanted = false;
            RestoreCameraTakeover();
        }

        // ---------------- 接管 / 恢复 ----------------

        private void DisableBehaviour(Behaviour b)
        {
            if (AvatarLocator.IsNull(b) || !b.enabled)
            {
                return;
            }
            _stageCam.Disabled.Add(b);
            try
            {
                b.enabled = false;
            }
            catch
            {
            }
        }

        private static RoomCameraController FindRoomCameraController()
        {
            try
            {
                GameObject camObj = GameObject.Find("SceneContext/P_RoomCameraObject/VirtualCameras/DefaultVirtualCamera");
                if (!AvatarLocator.IsNull(camObj))
                {
                    RoomCameraController c = camObj.GetComponentInParent<RoomCameraController>();
                    if (!AvatarLocator.IsNull(c))
                    {
                        return c;
                    }
                }
            }
            catch
            {
            }
            try
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<RoomCameraController> all =
                    Resources.FindObjectsOfTypeAll<RoomCameraController>();
                if (all != null)
                {
                    for (int i = 0; i < all.Length; i++)
                    {
                        RoomCameraController c = all[i];
                        if (!AvatarLocator.IsNull(c) && c.gameObject.activeInHierarchy)
                        {
                            return c;
                        }
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>缓存主相机与驱动组件状态并断开游戏操控，改由模组每帧写相机。</summary>
        private void EnsureCameraTakeover()
        {
            StageCameraState st = EnsureStageCam();
            if (!HasCameraData || st.Engaged)
            {
                return;
            }
            if (AvatarLocator.IsNull(AvatarRoot))
            {
                Locate();
            }
            ViewCam = AvatarLocator.GetViewCamera();
            if (AvatarLocator.IsNull(ViewCam))
            {
                SetStatus("未找到主相机，无法接管镜头");
                return;
            }
            Camera cam = ViewCam;
            st.SavedCam = cam;
            st.SavedPos = cam.transform.position;
            st.SavedRot = cam.transform.rotation;
            st.SavedFov = cam.fieldOfView;
            st.SavedOrthographic = cam.orthographic;
            st.SavedOrthoSize = cam.orthographicSize;
            st.Disabled.Clear();

            st.SavedController = FindRoomCameraController();
            if (!AvatarLocator.IsNull(st.SavedController))
            {
                try
                {
                    st.SavedRoomCameraData = st.SavedController._roomCameraData;
                }
                catch
                {
                    st.SavedRoomCameraData = null;
                }
                DisableBehaviour(st.SavedController);
            }

            try
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppArrayBase<CinemachineBrain> brains =
                    Resources.FindObjectsOfTypeAll<CinemachineBrain>();
                if (brains != null)
                {
                    for (int i = 0; i < brains.Length; i++)
                    {
                        CinemachineBrain b = brains[i];
                        if (!AvatarLocator.IsNull(b) && b.enabled && b.gameObject.activeInHierarchy)
                        {
                            DisableBehaviour(b);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-CAMERA] 查找 CinemachineBrain 失败: " + ex.Message);
            }

            st.Engaged = true;
            Log.Msg("[APE-CAMERA] 已接管主相机 " + cam.name + "，禁用组件 " + st.Disabled.Count + " 个，缓存 pos=" + st.SavedPos + " rot=" + st.SavedRot.eulerAngles + " fov=" + st.SavedFov);
        }

        /// <summary>解除接管：写回缓存的相机位置/FOV 和房间相机数据，重新启用被禁用的相机组件。</summary>
        private void RestoreCameraTakeover()
        {
            StageCameraState st = _stageCam;
            if (st == null || !st.Engaged)
            {
                return;
            }
            st.Engaged = false;

            Camera cam = st.SavedCam;
            if (!AvatarLocator.IsNull(cam))
            {
                try
                {
                    cam.transform.SetPositionAndRotation(st.SavedPos, st.SavedRot);
                    cam.fieldOfView = st.SavedFov;
                    cam.orthographic = st.SavedOrthographic;
                    cam.orthographicSize = st.SavedOrthoSize;
                }
                catch (Exception ex)
                {
                    Log.Warning("[APE-CAMERA] 写回相机参数失败: " + ex.Message);
                }
            }

            RoomCameraController ctrl = st.SavedController;
            if (!AvatarLocator.IsNull(ctrl) && st.SavedRoomCameraData != null)
            {
                try
                {
                    ctrl.SetRoomCameraData(st.SavedRoomCameraData);
                }
                catch (Exception ex)
                {
                    Log.Warning("[APE-CAMERA] 写回 RoomCameraData 失败: " + ex.Message);
                }
            }

            for (int i = st.Disabled.Count - 1; i >= 0; i--)
            {
                Behaviour b = st.Disabled[i];
                if (!AvatarLocator.IsNull(b))
                {
                    try
                    {
                        b.enabled = true;
                    }
                    catch
                    {
                    }
                }
            }
            Log.Msg("[APE-CAMERA] 已恢复相机并重新启用组件 " + st.Disabled.Count + " 个");
            st.Disabled.Clear();
            st.SavedController = null;
            st.SavedRoomCameraData = null;
            st.SavedCam = null;
        }

        // ---------------- 每帧驱动 ----------------

        /// <summary>Update 末尾调用：决定镜头当前时间（跟随模型时钟，或独立时钟）。</summary>
        private void TickCameraPlayback()
        {
            StageCameraState st = _stageCam;
            if (st == null || !HasCameraData || !st.Engaged)
            {
                return;
            }

            // 有模型在播放时，以模型时间为准（音乐同步也走模型时钟）
            ModelMotion master = null;
            ModelMotion cm = CurrentMotion();
            if (cm != null && cm.Playing && cm.Motion != null)
            {
                master = cm;
            }
            if (master == null)
            {
                foreach (KeyValuePair<Transform, ModelMotion> kv in _modelMotions)
                {
                    ModelMotion m = kv.Value;
                    if (m != null && m.Playing && m.Motion != null)
                    {
                        master = m;
                        break;
                    }
                }
            }
            if (master != null)
            {
                st.OwnPlaying = false;
                st.Time = master.Time;
                return;
            }
            if (!st.OwnPlaying)
            {
                return;
            }
            if (!st.OwnPaused)
            {
                st.Time += Time.unscaledDeltaTime;
            }
            float last = st.Motion.CameraLastFrame;
            if (last <= 0f)
            {
                st.OwnPlaying = false;
                return;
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
                st.Time = last / 30f;
                st.OwnPlaying = false;
                st.OwnPaused = false;
            }
        }

        /// <summary>LateUpdate 调用：把当前镜头帧写到主相机（此时游戏相机驱动组件已被禁用）。</summary>
        private void LateUpdateCamera()
        {
            StageCameraState st = _stageCam;
            if (st == null || !st.Engaged || st.Motion == null)
            {
                return;
            }
            if (AvatarLocator.IsNull(st.SavedCam))
            {
                // 相机已销毁（切场景）：解除旧状态；若仍希望接管则对新场景主相机重新接管
                RestoreCameraTakeover();
                if (st.Wanted && HasCameraData)
                {
                    EnsureCameraTakeover();
                }
                if (!st.Engaged)
                {
                    return;
                }
            }
            ApplyCameraFrame(st.Motion, st.Time);
        }

        /// <summary>MMD 相机帧 → Unity 世界坐标，直接写主相机位置/旋转/FOV。时间单位为秒（30fps 时间轴）。</summary>
        private void ApplyCameraFrame(VmdMotion m, float timeSec)
        {
            if (m == null || AvatarLocator.IsNull(ViewCam))
            {
                return;
            }
            // VMD 关键帧号是 30fps 帧号，st.Time 是秒，必须换算成帧号再采样
            float frame = timeSec * 30f;
            if (!VmdParser.SampleCamera(m, frame, out VmdCameraFrame cf))
            {
                return;
            }
            Vector3 anchorPos = Vector3.zero;
            Quaternion anchorRot = Quaternion.identity;
            if (!AvatarLocator.IsNull(AvatarRoot))
            {
                anchorPos = AvatarRoot.position;
                anchorRot = AvatarRoot.rotation;
            }
            float scale = Mathf.Clamp(_camScale, 0.005f, 2f);
            // MMD 相机约定（mmd-cli fk.py 实测）：
            //   MMD 仰角 X 正 = 相机抬高俯视，但 VMD 里 X 存的是负值；Y 正 = 相机绕到角色 +X 侧
            //   forward_mmd = Ry(-ry) * Rx(-rx) * Rz(rz) * (0,0,1)
            // 再套 MMD→Unity 的 180° 绕 Y（翻转 X/Z）映射：R_unity = Ry(180-ry) * Rx(-rx) * Rz(rz)
            // Unity Quaternion.Euler(x,y,z) 的旋转次序正好等价 Ry(y) Rx(x) Rz(z)
            float rxDeg = cf.Rotation.x * Mathf.Rad2Deg;
            float ryDeg = cf.Rotation.y * Mathf.Rad2Deg;
            float rzDeg = cf.Rotation.z * Mathf.Rad2Deg;
            Quaternion localRot = Quaternion.Euler(-rxDeg, 180f - ryDeg, rzDeg);
            Quaternion worldRot = anchorRot * localRot;
            Vector3 worldPos;
            if (_camBindCenter && !AvatarLocator.IsNull(AvatarRoot))
            {
                // 中心绑定：注视点固定为角色躯干中心（Hips↔Head 中点 + 手动偏移），
                // 只沿用相机 VMD 的旋转/距离/FOV（机位环绕方式），不再相信第三方中心轨迹。
                Vector3 targetLocal = BindTargetLocal() + _camOffset;
                Vector3 targetWorld = anchorPos + anchorRot * targetLocal;
                float signedDist = cf.Distance * scale;
                worldPos = targetWorld + worldRot * new Vector3(0f, 0f, signedDist);
                Vector3 toTarget = targetWorld - worldPos;
                if (toTarget.sqrMagnitude > 1e-8f)
                {
                    worldRot = Quaternion.LookRotation(toTarget.normalized, worldRot * Vector3.up);
                }
            }
            else
            {
                // VMD 相机距离为带符号量（正常配布多为负值）：位于中心点 -forward*|distance| 处
                Vector3 localCenter = new Vector3(-cf.Position.x, cf.Position.y, -cf.Position.z) * scale + _camOffset;
                Vector3 localPos = localCenter + localRot * new Vector3(0f, 0f, cf.Distance * scale);
                worldPos = anchorPos + anchorRot * localPos;
            }
            ViewCam.transform.SetPositionAndRotation(worldPos, worldRot);
            if (cf.Orthographic)
            {
                ViewCam.orthographic = true;
                ViewCam.orthographicSize = Mathf.Max(0.05f, Mathf.Abs(cf.Distance) * scale * Mathf.Tan(cf.Fov * 0.5f * Mathf.Deg2Rad));
            }
            else
            {
                ViewCam.orthographic = false;
                ViewCam.fieldOfView = Mathf.Clamp(cf.Fov > 0.01f ? cf.Fov : 30f, 1f, 179f);
            }
        }

        /// <summary>导入的动作 VMD 自带相机段时，自动把它作为镜头数据（与动作共用同一份时钟播放）。</summary>
        private void AdoptCameraFromMotion(VmdMotion m, string name)
        {
            if (m == null || m.CameraFrames == null || m.CameraFrames.Count == 0 || HasCameraData)
            {
                return;
            }
            EnsureRetargetLoaded();
            StageCameraState st = EnsureStageCam();
            st.Motion = m;
            st.Name = name;
            st.Time = 0f;
            st.OwnPlaying = false;
            st.OwnPaused = false;
            st.Wanted = true;
            if (AvatarLocator.IsNull(AvatarRoot))
            {
                Locate();
            }
            EnsureCameraTakeover();
            Log.Msg("[APE-CAMERA] 从动作 VMD 中加载镜头: " + name + " 关键帧=" + m.CameraFrames.Count + " 末帧=" + m.CameraLastFrame + " 接管=" + st.Engaged);
            SyncCameraUI();
        }

        /// <summary>
        /// 角色根局部空间的静态注视点：高度在标定时用静止 Head 骨骼位置定死（兜底 Hips + 0.35m），
        /// 运行时只随角色根的位置/朝向移动，不跟随头部、腰部或任何动画骨骼，避免镜头抖动。
        /// 未标定时兜底脚底上方 0.9m。
        /// </summary>
        private Vector3 BindTargetLocal()
        {
            if (_hasCamStaticTarget)
            {
                return _camStaticTargetLocal;
            }
            return new Vector3(0f, 0.9f, 0f);
        }

        // ---------------- 独立镜头播放（无模型动作时） ----------------

        private void StartCameraOwnPlay()
        {
            StageCameraState st = EnsureStageCam();
            if (!HasCameraData)
            {
                return;
            }
            st.Wanted = true;
            EnsureCameraTakeover();
            st.OwnPlaying = true;
            st.OwnPaused = false;
            st.Time = 0f;
            SetStatus("已开始播放镜头: " + st.Name);
        }

        // ---------------- UI ----------------

        private void SyncCameraUI()
        {
            EnsureRetargetLoaded();
            SafeSetInputText(_camScaleInput, _camScale.ToString("0.####", CultureInfo.InvariantCulture));
            SafeSetInputText(_camOffsetYInput, _camOffset.y.ToString("0.###", CultureInfo.InvariantCulture));
            if (_btnLoadCameraLabel != null)
            {
                _btnLoadCameraLabel.text = HasCameraData ? "清空镜头" : "导入镜头";
            }
            if (_btnCamBindLabel != null)
            {
                _btnCamBindLabel.text = _camBindCenter ? "绑定:开" : "绑定:关";
            }
        }

        private void ToggleCameraBind()
        {
            EnsureRetargetLoaded();
            _camBindCenter = !_camBindCenter;
            SaveRetargetConfig();
            SyncCameraUI();
            SetStatus(_camBindCenter ? "镜头中心绑定角色: 开" : "镜头中心绑定角色: 关 (使用 VMD 中心轨迹)");
        }

        private void OnCameraScaleInputEnd(string text)
        {
            if (MmdFaceMap.TryParseScale(text, out float v))
            {
                EnsureRetargetLoaded();
                _camScale = Mathf.Clamp(v, 0.005f, 2f);
                SaveRetargetConfig();
                SyncCameraUI();
                SetStatus("镜头比例: " + _camScale.ToString("0.####", CultureInfo.InvariantCulture));
            }
            else
            {
                SyncCameraUI();
            }
        }

        private void OnCameraOffsetYInputEnd(string text)
        {
            if (MmdFaceMap.TryParseScale(text, out float v))
            {
                EnsureRetargetLoaded();
                _camOffset.y = Mathf.Clamp(v, -10f, 10f);
                SaveRetargetConfig();
                SyncCameraUI();
                SetStatus("镜头 Y 偏移: " + _camOffset.y.ToString("0.###", CultureInfo.InvariantCulture) + " m");
            }
            else
            {
                SyncCameraUI();
            }
        }
    }
}
