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
private int _lastShownFrame = -1;
// VMD 循环（面板设置）
        private bool _vmdLoop = true;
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
                    EnsureRetargetLoaded();
                    if (_rtAllBonePositionMapEnabled)
                    {
                        ApplyAllBonePositionMap(m, cm.BoneMap, cm, 0f);
                        ApplyFaceFrame(m, cm, 0f);
                        imported = true;
                        AdoptCameraFromMotion(m, cm.MotionName);
                        SetStatus("导入VMD(全骨骼位置映射): " + cm.MotionName + " (骨骼帧 " + m.BoneFrames.Count + ", 表情形变 " + ((cm.DirectFace != null) ? cm.DirectFace.Count : 0) + ")");
                    }
                    else
                    {
                        Dictionary<HumanBodyBones, Quaternion> goghWorld0;
                        Dictionary<HumanBodyBones, Quaternion> rot = VmdParser.SampleAtInterp(m, 0f, out goghWorld0);
                        ApplyPoseTo(cm, rot);
                        ApplyFootWorldFix(cm.BoneMap, cm, goghWorld0);
                        ApplyFloorCollisionFix(cm.BoneMap, cm, goghWorld0);
                        if (ApplyBodyAvoidancePost(cm.BoneMap, cm, goghWorld0))
                        {
                            ApplyFootWorldFix(cm.BoneMap, cm, goghWorld0);
                            ApplyFloorCollisionFix(cm.BoneMap, cm, goghWorld0);
                        }
                        ApplyFaceFrame(m, cm, 0f);
                        imported = true;
                        AdoptCameraFromMotion(m, cm.MotionName);
                        SetStatus("导入VMD: " + cm.MotionName + " (骨骼帧 " + m.BoneFrames.Count + ", 映射 " + rot.Count + ", 表情形变 " + ((cm.DirectFace != null) ? cm.DirectFace.Count : 0) + ")");
                    }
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
            CaptureLegIkRest(st.BoneMap, st);
            st.BaselineReady = true;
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
                SafeSetInputText(_frameInput, "0");
                if (_frameTotalText != null)
                {
                    _frameTotalText.text = "/ 0";
                }
                return;
            }
            int cur = (int)Mathf.Round(cm.Time * 30f);
            SafeSetInputText(_frameInput, cur.ToString());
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
                    ResetFace(kv.Value);
                    if (stale == null) stale = new List<Transform>();
                    stale.Add(kv.Key);
                }
            }
            if (stale != null)
            {
                for (int i = 0; i < stale.Count; i++)
                {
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
            ResetFace(cm);
            ResetInertiaState(cm);
            cm.Motion = null;
            cm.MmdBasePos = null;
            cm.HasAllMapLegPoleL = false;
            cm.HasAllMapLegPoleR = false;
            cm.HasAllMapFootRotL = false;
            cm.HasAllMapFootRotR = false;
            cm.AllMapFootStableCountL = 0;
            cm.AllMapFootStableCountR = 0;
            cm.MotionName = "";
            cm.HasMotionData = false;
            cm.Playing = false;
            cm.Paused = false;
            cm.BaselineReady = false;
            cm.Time = 0f;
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
                    t.localRotation = ApplyBoneRotation(kv.Key, kv.Value);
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
            EnsureRetargetLoaded();
            if (_rtAllBonePositionMapEnabled)
            {
                // 实验分支：所有骨骼纯位置映射，直接跳过所有骨骼后处理
                ApplyAllBonePositionMap(m, boneMap, st, frame);
                ApplyFaceFrame(m, st, frame);
                return;
            }
            Dictionary<HumanBodyBones, Quaternion> goghWorld;
            Dictionary<HumanBodyBones, Quaternion> rot = VmdParser.SampleAtInterp(m, frame, out goghWorld);
            foreach (KeyValuePair<HumanBodyBones, Quaternion> kv in rot)
            {
                if (boneMap.TryGetValue(kv.Key, out Transform t) && !AvatarLocator.IsNull(t))
                {
                    t.localRotation = ApplyBoneRotation(kv.Key, kv.Value);
                }
            }
            // センター：位置（全身位移）。旋转已由世界空间重定向的层级累加覆盖。
            Vector3 hipsTargetLocal = st.HipsStartPos;
            if (m.CenterFrames.Count > 0 && boneMap.TryGetValue(HumanBodyBones.Hips, out Transform hipsT) && !AvatarLocator.IsNull(hipsT))
            {
                Vector3 c0 = VmdParser.SampleCenterPos(m, 0f);
                Vector3 c = VmdParser.SampleCenterPos(m, frame);
                hipsTargetLocal = st.HipsStartPos + MmdVec(c - c0) * EffectiveRootScale();
                hipsT.localPosition = hipsTargetLocal;
            }
            // 足ＩＫ / 四肢 IK 重定向（IK 权重为 0 时走原足IK逻辑）
            ApplyLimbIkRetarget(m, boneMap, st, frame, goghWorld);
            // 脚踝/脚趾最后锁回 MMD 的目标世界朝向：否则腿部 IK 因 gogh 腿比例不同
            // 改变小腿朝向时会把脚一起带歪（脚尖翘起）。
            ApplyFootWorldFix(boneMap, st, goghWorld);
            if (_rtLegIkWeight < 0.999f)
            {
                // 只有完全体重腿部 IK（≈1）时目标夹紧才等价于最终姿态；
                // 部分/零权重会被 Slerp 混合削弱，必须在最终姿态上再兜底一次
                ApplyFloorCollisionFix(boneMap, st, goghWorld);
            }
            // 惯性：在所有重定向/IK/地板修正之后，只给上身在 Spine 上叠一层小角度摆动
            Transform rootT = (st != null && !AvatarLocator.IsNull(st.Root)) ? st.Root : AvatarRoot;
            Quaternion rootRot = AvatarLocator.IsNull(rootT) ? Quaternion.identity : rootT.rotation;
            ApplyInertiaBodyPost(st, boneMap, frame, hipsTargetLocal, rootRot);
            // 全身避让：手臂/腿与头、躯干、另一条腿的胶囊软避让（穿透越深权重越大）
            if (ApplyBodyAvoidancePost(boneMap, st, goghWorld))
            {
                // 腿部被避让旋转后锁回脚部朝向并重新套地板约束，脚仍保持原位不浮空
                ApplyFootWorldFix(boneMap, st, goghWorld);
                if (_rtLegIkWeight < 0.999f)
                {
                    ApplyFloorCollisionFix(boneMap, st, goghWorld);
                }
            }
            // 表情（VMD morph → Gogh 形变直控）
            ApplyFaceFrame(m, st, frame);
        }
    }
}
