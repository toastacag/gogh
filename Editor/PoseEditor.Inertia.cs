using System;
using System.Collections.Generic;
using AvatarPoseEditor.MMDLoader;
using UnityEngine;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
        /// <summary>
        /// 改进版惯性（只做上身整体惯性摆动，避免逐骨骼弹簧叠加导致的抖动/穿模/干扰 IK）：
        /// - 弹簧只跟踪骨盆（センター）位移目标，用其滞后量算出身体重心的惯性偏移；
        /// - 偏移转换为绕骨盆/脊柱根节点的一个小角度倾斜，只作用在 Spine 上（上身、头、手臂、衣物随之摆动）；
        /// - 不移动骨盆、不碰腿/脚/手/手指的局部旋转，因此不会影响脚部 IK、地板约束和手指重定向；
        /// - 在所有重定向/IK/脚部修正之后、表情之前应用。
        /// </summary>
        private void ApplyInertiaBodyPost(ModelMotion st, Dictionary<HumanBodyBones, Transform> boneMap, float frame, Vector3 hipsTargetLocal, Quaternion rootRot)
        {
#if APE_NO_INERTIA
            return;
#else
            if (st == null)
            {
                return;
            }
            EnsureRetargetLoaded();
            if (!_rtInertiaEnabled)
            {
                st.InertiaReady = false;
                return;
            }
            float deltaFrames = frame - st.InertiaLastFrame;
            if (!st.InertiaReady || deltaFrames < -0.01f || deltaFrames > 30f)
            {
                st.InertiaReady = true;
                st.InertiaLastFrame = frame;
                st.InertiaPos = hipsTargetLocal;
                st.InertiaPosVel = Vector3.zero;
                return;
            }
            st.InertiaLastFrame = frame;
            float dt = Mathf.Clamp(deltaFrames / 30f, 0f, 0.1f);
            if (dt > 0.0001f)
            {
                Vector3 error = hipsTargetLocal - st.InertiaPos;
                Vector3 acc = _rtInertiaStiffness * error - _rtInertiaDamping * st.InertiaPosVel;
                st.InertiaPosVel += acc * dt;
                float maxVel = 10f;
                float mag = st.InertiaPosVel.magnitude;
                if (mag > maxVel)
                {
                    st.InertiaPosVel *= maxVel / mag;
                }
                st.InertiaPos += st.InertiaPosVel * dt;
                if ((hipsTargetLocal - st.InertiaPos).sqrMagnitude > 1.5f)
                {
                    st.InertiaPos = hipsTargetLocal;
                    st.InertiaPosVel = Vector3.zero;
                }
            }
            float amount = Mathf.Clamp01(_rtInertiaAmount);
            Vector3 lag = st.InertiaPos - hipsTargetLocal;
            lag.y = 0f; // 只用水平方向的滞后做身体倾斜
            float lagLen = lag.magnitude;
            if (amount <= 0.0001f || lagLen < 0.0005f)
            {
                return;
            }
            // 滞后量（米）换算成上身倾斜角，限制最大约 14 度
            float angleDeg = Mathf.Min(14f, lagLen * 150f * amount);
            if (angleDeg < 0.02f)
            {
                return;
            }
            Vector3 axisLocal = Vector3.Cross(Vector3.up, lag / lagLen);
            if (axisLocal.sqrMagnitude < 1e-8f)
            {
                return;
            }
            axisLocal.Normalize();
            Transform spine = null;
            if (boneMap == null || !boneMap.TryGetValue(HumanBodyBones.Spine, out spine) || AvatarLocator.IsNull(spine))
            {
                if (boneMap == null || !boneMap.TryGetValue(HumanBodyBones.Chest, out spine) || AvatarLocator.IsNull(spine))
                {
                    return;
                }
            }
            spine.rotation = Quaternion.AngleAxis(angleDeg, rootRot * axisLocal) * spine.rotation;
#endif
        }

        private void ResetInertiaState(ModelMotion st)
        {
            if (st == null)
            {
                return;
            }
            st.InertiaReady = false;
            st.InertiaLastFrame = 0f;
            st.InertiaPos = Vector3.zero;
            st.InertiaPosVel = Vector3.zero;
        }
    }
}
