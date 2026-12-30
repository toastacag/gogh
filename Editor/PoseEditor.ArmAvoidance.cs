using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarPoseEditor.Editor
{
    public partial class PoseEditor
    {
        /// <summary>
        /// 手臂避让（A 软压缩 + B 胶囊兜底）：
        /// A：在“上臂方向 → 头部中心”的夹角进入 [最小角, 安全角] 区间时，按指数曲线把夹角平滑推大，
        ///    区域外完全不改动作（1:1 保持）。
        /// B：对 A 处理后仍与头球/躯干胶囊穿透的手臂段，做最小旋转推开，只处理残余穿透。
        /// 只旋转上臂，前臂/手掌/手指保持原有相对姿态；放在重定向/IK/地板/惯性之后执行。
        /// </summary>
        private bool ApplyBodyAvoidancePost(Dictionary<HumanBodyBones, Transform> boneMap, ModelMotion st, Dictionary<HumanBodyBones, Quaternion> goghWorld)
        {
            if (!_rtArmAvoidEnabled || boneMap == null)
            {
                return false;
            }
            if (!boneMap.TryGetValue(HumanBodyBones.Head, out Transform head) || AvatarLocator.IsNull(head))
            {
                return false;
            }
            boneMap.TryGetValue(HumanBodyBones.Spine, out Transform spine);
            boneMap.TryGetValue(HumanBodyBones.Chest, out Transform chest);
            boneMap.TryGetValue(HumanBodyBones.Neck, out Transform neck);
            Transform root = (st != null && !AvatarLocator.IsNull(st.Root)) ? st.Root : AvatarRoot;
            float scale = 1f;
            if (!AvatarLocator.IsNull(root))
            {
                scale = Mathf.Abs(root.lossyScale.y);
                if (scale < 0.0001f) scale = 1f;
            }
            Vector3 headCenter = head.position + head.up * (_rtArmAvoidHeadOffset * scale);
            float headRadius = _rtArmAvoidHeadRadius * scale;
            float torsoRadius = _rtArmAvoidTorsoRadius * scale;
            float armRadius = _rtArmAvoidArmRadius * scale;
            float legRadius = _rtArmAvoidLegRadius * scale;
            Vector3 torsoA = !AvatarLocator.IsNull(spine) ? spine.position : head.position;
            Vector3 torsoB = !AvatarLocator.IsNull(neck) ? neck.position : (!AvatarLocator.IsNull(chest) ? chest.position : head.position);
            ApplyArmAvoidanceOne(boneMap, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, headCenter, headRadius, torsoA, torsoB, torsoRadius, armRadius);
            ApplyArmAvoidanceOne(boneMap, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, headCenter, headRadius, torsoA, torsoB, torsoRadius, armRadius);
            bool legsChanged = false;
            if (ApplyLegAvoidanceOne(boneMap, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, torsoA, torsoB, torsoRadius, legRadius))
            {
                legsChanged = true;
            }
            if (ApplyLegAvoidanceOne(boneMap, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, torsoA, torsoB, torsoRadius, legRadius))
            {
                legsChanged = true;
            }
            return legsChanged;
        }

        private void ApplyArmAvoidanceOne(Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone, Vector3 headCenter, float headRadius, Vector3 torsoA, Vector3 torsoB, float torsoRadius, float armRadius)
        {
            if (!boneMap.TryGetValue(upperBone, out Transform upper) || !boneMap.TryGetValue(lowerBone, out Transform lower) || !boneMap.TryGetValue(handBone, out Transform hand))
            {
                return;
            }
            if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(hand))
            {
                return;
            }
            // ---------- A：朝头方向的软压缩 ----------
            Vector3 shoulder = upper.position;
            Vector3 elbow = lower.position;
            Vector3 d = elbow - shoulder;
            float dLen = d.magnitude;
            Vector3 toHead = headCenter - shoulder;
            float toHeadLen = toHead.magnitude;
            if (dLen > 0.0001f && toHeadLen > 0.0001f)
            {
                d /= dLen;
                Vector3 hDir = toHead / toHeadLen;
                float alpha = Vector3.Angle(d, hDir);
                float soft = Mathf.Max(1f, _rtArmAvoidSoftAngleDeg);
                float min = Mathf.Clamp(_rtArmAvoidMinAngleDeg, 0f, soft - 0.5f);
                if (alpha < soft && alpha > 0.001f)
                {
                    float cap = soft - min;
                    float excess = soft - alpha;
                    // 指数软压缩：在安全角边界导数连续，越靠近头越趋近最小角
                    float excessOut = cap * (1f - Mathf.Exp(-excess / Mathf.Max(0.01f, cap)));
                    float alphaOut = soft - excessOut;
                    float delta = alphaOut - alpha;
                    if (delta > 0.01f)
                    {
                        Vector3 axis = Vector3.Cross(hDir, d);
                        if (axis.sqrMagnitude < 1e-10f)
                        {
                            axis = Vector3.Cross(d, Vector3.up);
                            if (axis.sqrMagnitude < 1e-10f)
                            {
                                axis = Vector3.Cross(d, Vector3.right);
                            }
                        }
                        if (axis.sqrMagnitude > 1e-10f)
                        {
                            axis.Normalize();
                            upper.rotation = Quaternion.AngleAxis(delta, axis) * upper.rotation;
                        }
                    }
                }
            }

            // ---------- B：头球 / 躯干胶囊残余穿透推开 ----------
            for (int iter = 0; iter < 2; iter++)
            {
                Vector3 a = upper.position;
                Vector3 b = lower.position;
                Vector3 c = hand.position;
                float bestPen = 0.0001f;
                Vector3 bestPoint = Vector3.zero;
                Vector3 bestDir = Vector3.zero;
                // 头球
                CheckSegmentSphere(a, b, headCenter, headRadius + armRadius, ref bestPen, ref bestPoint, ref bestDir);
                CheckSegmentSphere(b, c, headCenter, headRadius + armRadius, ref bestPen, ref bestPoint, ref bestDir);
                // 躯干胶囊：上臂段跳过靠近肩关节的前 20%，避免手臂自然贴肩就被判定为穿模
                Vector3 torsoArmA = Vector3.Lerp(a, b, 0.2f);
                CheckSegmentCapsule(torsoArmA, b, torsoA, torsoB, torsoRadius + armRadius, ref bestPen, ref bestPoint, ref bestDir);
                CheckSegmentCapsule(b, c, torsoA, torsoB, torsoRadius + armRadius, ref bestPen, ref bestPoint, ref bestDir);
                if (bestPen <= 0.0001f)
                {
                    break;
                }
                Vector3 r = bestPoint - a;
                float rLen = r.magnitude;
                if (rLen < 0.01f)
                {
                    break;
                }
                Vector3 rHat = r / rLen;
                Vector3 push = bestDir * bestPen;
                Vector3 pushPerp = push - rHat * Vector3.Dot(push, rHat);
                if (pushPerp.sqrMagnitude < 1e-10f)
                {
                    break;
                }
                float ratio = Mathf.Clamp(pushPerp.magnitude / rLen, 0f, 0.9f);
                float angleRad = Mathf.Asin(ratio);
                Vector3 axis = Vector3.Cross(r, pushPerp);
                if (axis.sqrMagnitude < 1e-10f)
                {
                    break;
                }
                axis.Normalize();
                // 穿透越深权重越大：刚接触时修正很小（无突变），达到深度刻度后接近完整推开
                float depthScale = Mathf.Max(0.005f, _rtArmAvoidDepthScale);
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bestPen / depthScale));
                float angleDeg = Mathf.Min(30f, angleRad * 57.29578f * weight);
                if (angleDeg < 0.02f)
                {
                    break;
                }
                upper.rotation = Quaternion.AngleAxis(angleDeg, axis) * upper.rotation;
            }
        }

        private bool ApplyLegAvoidanceOne(Dictionary<HumanBodyBones, Transform> boneMap, HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones footBone, HumanBodyBones otherUpperBone, HumanBodyBones otherLowerBone, HumanBodyBones otherFootBone, Vector3 torsoA, Vector3 torsoB, float torsoRadius, float legRadius)
        {
            if (!boneMap.TryGetValue(upperBone, out Transform upper) || !boneMap.TryGetValue(lowerBone, out Transform lower) || !boneMap.TryGetValue(footBone, out Transform foot))
            {
                return false;
            }
            if (AvatarLocator.IsNull(upper) || AvatarLocator.IsNull(lower) || AvatarLocator.IsNull(foot))
            {
                return false;
            }
            Vector3 footTarget = foot.position;
            bool changed = false;
            for (int iter = 0; iter < 2; iter++)
            {
                Vector3 a = upper.position;
                Vector3 b = lower.position;
                Vector3 c = foot.position;
                float bestPen = 0.0001f;
                Vector3 bestPoint = Vector3.zero;
                Vector3 bestDir = Vector3.zero;
                // 躯干胶囊：大腿段跳过靠近髋关节的前 25%
                Vector3 torsoLegA = Vector3.Lerp(a, b, 0.25f);
                CheckSegmentCapsule(torsoLegA, b, torsoA, torsoB, torsoRadius + legRadius, ref bestPen, ref bestPoint, ref bestDir);
                CheckSegmentCapsule(b, c, torsoA, torsoB, torsoRadius + legRadius, ref bestPen, ref bestPoint, ref bestDir);
                // 另一条腿
                if (boneMap.TryGetValue(otherUpperBone, out Transform ou) && boneMap.TryGetValue(otherLowerBone, out Transform ol) && boneMap.TryGetValue(otherFootBone, out Transform of) && !AvatarLocator.IsNull(ou) && !AvatarLocator.IsNull(ol) && !AvatarLocator.IsNull(of))
                {
                    Vector3 oa = ou.position;
                    Vector3 ob = ol.position;
                    Vector3 oc = of.position;
                    float r2 = legRadius * 2f;
                    CheckSegmentCapsule(a, b, oa, ob, r2, ref bestPen, ref bestPoint, ref bestDir);
                    CheckSegmentCapsule(a, b, ob, oc, r2, ref bestPen, ref bestPoint, ref bestDir);
                    CheckSegmentCapsule(b, c, oa, ob, r2, ref bestPen, ref bestPoint, ref bestDir);
                    CheckSegmentCapsule(b, c, ob, oc, r2, ref bestPen, ref bestPoint, ref bestDir);
                }
                if (bestPen <= 0.0001f)
                {
                    break;
                }
                Vector3 r = bestPoint - a;
                float rLen = r.magnitude;
                if (rLen < 0.01f)
                {
                    break;
                }
                Vector3 rHat = r / rLen;
                Vector3 push = bestDir * bestPen;
                Vector3 pushPerp = push - rHat * Vector3.Dot(push, rHat);
                if (pushPerp.sqrMagnitude < 1e-10f)
                {
                    break;
                }
                float ratio = Mathf.Clamp(pushPerp.magnitude / rLen, 0f, 0.9f);
                float angleRad = Mathf.Asin(ratio);
                Vector3 axis = Vector3.Cross(r, pushPerp);
                if (axis.sqrMagnitude < 1e-10f)
                {
                    break;
                }
                axis.Normalize();
                float depthScale = Mathf.Max(0.005f, _rtArmAvoidDepthScale);
                float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(bestPen / depthScale));
                float angleDeg = Mathf.Min(30f, angleRad * 57.29578f * weight);
                if (angleDeg < 0.02f)
                {
                    break;
                }
                upper.rotation = Quaternion.AngleAxis(angleDeg, axis) * upper.rotation;
                changed = true;
            }
            if (changed)
            {
                // 腿部避让后把脚拉回原来的落脚点，只改变膝盖/腿的摆动平面，避免脚部浮空
                Vector3 pole = lower.position - upper.position;
                Vector3 legDir = (footTarget - upper.position).normalized;
                if ((pole - legDir * Vector3.Dot(pole, legDir)).sqrMagnitude < 1e-5f)
                {
                    pole = Vector3.forward;
                }
                SolveTwoBoneIK(upper, lower, foot, footTarget, pole);
            }
            return changed;
        }

        private static Vector3 ClosestOnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 ab = b - a;
            float denom = Vector3.Dot(ab, ab);
            if (denom < 1e-10f)
            {
                return a;
            }
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom);
            return a + ab * t;
        }

        private static void CheckSegmentSphere(Vector3 a, Vector3 b, Vector3 center, float radius, ref float bestPen, ref Vector3 bestPoint, ref Vector3 bestDir)
        {
            Vector3 p = ClosestOnSegment(center, a, b);
            Vector3 diff = p - center;
            float dist = diff.magnitude;
            float pen = radius - dist;
            if (pen > bestPen)
            {
                Vector3 dir = (dist > 1e-5f) ? (diff / dist) : Vector3.up;
                bestPen = pen;
                bestPoint = p;
                bestDir = dir;
            }
        }

        // 线段-线段最近点
        private static void ClosestSegments(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float s;
            float t;
            if (a <= 1e-10f && e <= 1e-10f)
            {
                c1 = p1;
                c2 = p2;
                return;
            }
            if (a <= 1e-10f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-10f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    if (denom != 0f)
                    {
                        s = Mathf.Clamp01((b * f - c * e) / denom);
                    }
                    else
                    {
                        s = 0f;
                    }
                    t = (b * s + f) / e;
                    if (t < 0f)
                    {
                        t = 0f;
                        s = Mathf.Clamp01(-c / a);
                    }
                    else if (t > 1f)
                    {
                        t = 1f;
                        s = Mathf.Clamp01((b - c) / a);
                    }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        private static void CheckSegmentCapsule(Vector3 a, Vector3 b, Vector3 capA, Vector3 capB, float radius, ref float bestPen, ref Vector3 bestPoint, ref Vector3 bestDir)
        {
            ClosestSegments(a, b, capA, capB, out Vector3 p1, out Vector3 p2);
            Vector3 diff = p1 - p2;
            float dist = diff.magnitude;
            float pen = radius - dist;
            if (pen > bestPen)
            {
                Vector3 dir = (dist > 1e-5f) ? (diff / dist) : (p1 - a + Vector3.up).normalized;
                if (dir.sqrMagnitude < 1e-6f)
                {
                    dir = Vector3.up;
                }
                bestPen = pen;
                bestPoint = p1;
                bestDir = dir;
            }
        }
    }
}
