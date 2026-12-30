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
// 编辑时被禁用的头像指针碰撞行为
        private readonly List<Behaviour> _disabledPointerBehaviours = new List<Behaviour>();
private Vector3 _handleBendLocal = Vector3.right;
private static readonly HashSet<HumanBodyBones> HandleBones = new HashSet<HumanBodyBones>
        {
            HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
        };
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
    }
}
