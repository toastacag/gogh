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
private GameObject _overlayRoot;
// overlay
        private List<Image> _boneDots;
private List<Image> _boneInnerDots;
private List<Image> _boneLines;
private List<Image> _boneLinesB;
private List<Image> _ringLines;
// 调试：虚拟 MMD 骨架显示
private bool _showVirtualSkeleton;
private List<Image> _vskelDots;
private List<Image> _vskelLines;
private List<KeyValuePair<string, string>> _vskelHierarchy;
// 非蒙皮腿部辅助骨显示（紫色）
private List<Image> _helperDots;
private List<Image> _helperLines;
private const int RingSegments = 32;
private const float RingWorldRadius = 0.16f;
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
            int n = (Bones != null) ? Bones.Count : 0;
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
                if (BoneParents != null && i < BoneParents.Count && BoneParents[i] >= 0)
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
            // 虚拟 MMD 骨架（放在角色旁边做对比）
            _vskelHierarchy = MmdSkeleton.GetDebugHierarchy();
            int vn = _vskelHierarchy != null ? _vskelHierarchy.Count : 0;
            _vskelDots = new List<Image>(vn);
            _vskelLines = new List<Image>(vn);
            for (int i = 0; i < vn; i++)
            {
                Image vl = CreateOverlayImage("VSkelLine", _overlayRoot.transform, Ui.White(), new Vector2(2f, 2f));
                vl.gameObject.SetActive(false);
                _vskelLines.Add(vl);
                Image vd = CreateOverlayImage("VSkelDot", _overlayRoot.transform, Ui.Ring(), new Vector2(10f, 10f));
                vd.gameObject.SetActive(false);
                _vskelDots.Add(vd);
            }
            EnsureLegHelperBones();
            int upperHelperCount = UpperHelperMmdNames.Length;
            int upperLineCount = 0;
            for (int i = 0; i < UpperHelperParentIndices.Length; i++)
            {
                if (UpperHelperParentIndices[i] >= 0) upperLineCount++;
            }
            _helperDots = new List<Image>(8 + upperHelperCount);
            for (int i = 0; i < 8 + upperHelperCount; i++)
            {
                Image hd = CreateOverlayImage("HelperDot", _overlayRoot.transform, Ui.Square(), new Vector2(12f, 12f));
                hd.gameObject.SetActive(false);
                _helperDots.Add(hd);
            }
            _helperLines = new List<Image>(6 + upperLineCount);
            for (int i = 0; i < 6 + upperLineCount; i++)
            {
                Image hl = CreateOverlayImage("HelperLine", _overlayRoot.transform, Ui.White(), new Vector2(2f, 2f));
                hl.gameObject.SetActive(false);
                _helperLines.Add(hl);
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
            if (_vskelDots != null)
            {
                foreach (Image d in _vskelDots)
                {
                    if (!Ui.IsNull(d)) UnityEngine.Object.Destroy(d.gameObject);
                }
            }
            if (_vskelLines != null)
            {
                foreach (Image l in _vskelLines)
                {
                    if (!Ui.IsNull(l)) UnityEngine.Object.Destroy(l.gameObject);
                }
            }
            _boneDots = null;
            _boneInnerDots = null;
            _boneLines = null;
            _boneLinesB = null;
            _ringLines = null;
            if (_helperDots != null)
            {
                foreach (Image d in _helperDots)
                {
                    if (!Ui.IsNull(d)) UnityEngine.Object.Destroy(d.gameObject);
                }
            }
            if (_helperLines != null)
            {
                foreach (Image l in _helperLines)
                {
                    if (!Ui.IsNull(l)) UnityEngine.Object.Destroy(l.gameObject);
                }
            }
            _helperDots = null;
            _helperLines = null;
            _vskelDots = null;
            _vskelLines = null;
            _vskelHierarchy = null;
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
            if (AvatarLocator.IsNull(ViewCam) || AvatarLocator.IsNull(AvatarRoot))
            {
                HideVirtualSkeleton();
                return;
            }
            if (!_showBones)
            {
                HideAllBones();
                DrawVirtualSkeleton();
                return;
            }
            if (Bones == null)
            {
                DrawHelperBones();
                DrawVirtualSkeleton();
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
            DrawHelperBones();
            DrawVirtualSkeleton();
        }
private void HideHelperBones()
        {
            if (_helperDots != null)
            {
                foreach (Image d in _helperDots)
                {
                    if (!Ui.IsNull(d))
                    {
                        d.enabled = false;
                        d.gameObject.SetActive(false);
                    }
                }
            }
            if (_helperLines != null)
            {
                foreach (Image l in _helperLines)
                {
                    if (!Ui.IsNull(l))
                    {
                        l.enabled = false;
                        l.gameObject.SetActive(false);
                    }
                }
            }
        }
private void DrawHelperBones()
        {
            if (_helperDots == null || _helperLines == null)
            {
                return;
            }
            if (AvatarLocator.IsNull(ViewCam) || AvatarLocator.IsNull(AvatarRoot))
            {
                HideHelperBones();
                return;
            }
            int hn = UpperHelperMmdNames.Length;
            int total = 8 + hn;
            Transform[] hs = new Transform[total];
            hs[0] = _hFootL;
            hs[1] = _hFootR;
            hs[2] = _hToeL;
            hs[3] = _hToeR;
            hs[4] = _hKneeL;
            hs[5] = _hKneeR;
            hs[6] = _hShinL;
            hs[7] = _hShinR;
            for (int i = 0; i < hn; i++)
            {
                hs[8 + i] = (_upperHelperTransforms != null && i < _upperHelperTransforms.Length) ? _upperHelperTransforms[i] : null;
            }
            Vector2[] an = new Vector2[total];
            bool[] ok = new bool[total];
            Color dotCol = new Color(0.85f, 0.25f, 1f, 1f);
            for (int i = 0; i < total; i++)
            {
                Image dot = i < _helperDots.Count ? _helperDots[i] : null;
                Transform h = hs[i];
                bool vis = false;
                if (!Ui.IsNull(dot) && !AvatarLocator.IsNull(h))
                {
                    Vector3 sp = ViewCam.WorldToScreenPoint(h.position);
                    vis = sp.z > 0.05f && sp.x >= 0f && sp.x <= (float)Screen.width && sp.y >= 0f && sp.y <= (float)Screen.height;
                    if (vis)
                    {
                        an[i] = WorldToAnchored(new Vector2(sp.x, sp.y));
                        dot.rectTransform.anchoredPosition = an[i];
                        dot.color = i < 8 ? dotCol : new Color(0.72f, 0.35f, 1f, 0.95f);
                    }
                }
                ok[i] = vis;
                if (!Ui.IsNull(dot))
                {
                    dot.gameObject.SetActive(vis);
                    dot.enabled = vis;
                }
            }
            int[,] legPairs = new int[,] { { 0, 2 }, { 1, 3 }, { 4, 0 }, { 5, 1 }, { 6, 0 }, { 7, 1 } };
            Color lineCol = new Color(0.78f, 0.2f, 1f, 0.9f);
            int lineIdx = 0;
            for (int i = 0; i < 6; i++)
            {
                DrawHelperLine(lineIdx++, ok, an, legPairs[i, 0], legPairs[i, 1], lineCol);
            }
            for (int i = 0; i < hn; i++)
            {
                int parent = UpperHelperParentIndices[i];
                if (parent >= 0)
                {
                    DrawHelperLine(lineIdx++, ok, an, 8 + parent, 8 + i, new Color(0.7f, 0.35f, 1f, 0.85f));
                }
            }
        }
private void DrawHelperLine(int lineIdx, bool[] ok, Vector2[] an, int a, int b, Color color)
        {
            if (lineIdx < 0 || lineIdx >= _helperLines.Count)
            {
                return;
            }
            Image line = _helperLines[lineIdx];
            if (Ui.IsNull(line))
            {
                return;
            }
            bool show = ok[a] && ok[b];
            line.gameObject.SetActive(show);
            line.enabled = show;
            if (show)
            {
                line.color = color;
                SetLine(line, an[a], an[b], 2.0f);
            }
        }
private void HideVirtualSkeleton()
        {
            if (_vskelDots != null)
            {
                foreach (Image d in _vskelDots)
                {
                    if (!Ui.IsNull(d))
                    {
                        d.enabled = false;
                        d.gameObject.SetActive(false);
                    }
                }
            }
            if (_vskelLines != null)
            {
                foreach (Image l in _vskelLines)
                {
                    if (!Ui.IsNull(l))
                    {
                        l.enabled = false;
                        l.gameObject.SetActive(false);
                    }
                }
            }
        }
private void DrawVirtualSkeleton()
        {
            if (!_showVirtualSkeleton || _vskelDots == null || _vskelLines == null || _vskelHierarchy == null)
            {
                HideVirtualSkeleton();
                return;
            }
            if (AvatarLocator.IsNull(ViewCam) || AvatarLocator.IsNull(AvatarRoot))
            {
                HideVirtualSkeleton();
                return;
            }
            ModelMotion cm = CurrentMotion();
            MmdPose pose = (cm != null && cm.Motion != null) ? MmdSkeleton.EvaluateWithLegIk(cm.Motion, cm.Time * 30f) : MmdSkeleton.Evaluate(null, 0f);
            Transform root = (cm != null && !AvatarLocator.IsNull(cm.Root)) ? cm.Root : AvatarRoot;
            if (AvatarLocator.IsNull(root))
            {
                HideVirtualSkeleton();
                return;
            }
            float scale = EffectiveRetargetScale();
            if (scale < 0.02f || scale > 0.2f) scale = 0.0725f;
            // 直接锚定到 Avatar 的 Hips，避免 AvatarRoot 位置/缩放异常导致骨架跑出屏幕
            Vector3 anchorWorld = root.position;
            Transform hipsT = null;
            if (_boneMap != null && _boneMap.TryGetValue(HumanBodyBones.Hips, out hipsT) && !AvatarLocator.IsNull(hipsT))
            {
                anchorWorld = hipsT.position;
            }
            pose.Pos.TryGetValue("下半身", out var poseHips);
            Vector3 camRight = ViewCam.transform.right;
            camRight -= Vector3.up * Vector3.Dot(camRight, Vector3.up);
            if (camRight.sqrMagnitude < 1e-6f)
            {
                camRight = root.right;
            }
            camRight.Normalize();
            float bodyHeight = 18.0f * scale;
            Vector3 origin = anchorWorld + camRight * (bodyHeight * 0.34f);
            Quaternion rot = root.rotation;
            Dictionary<string, Vector2> scr = new Dictionary<string, Vector2>();
            Dictionary<string, bool> ok = new Dictionary<string, bool>();
            for (int i = 0; i < _vskelHierarchy.Count; i++)
            {
                KeyValuePair<string, string> link = _vskelHierarchy[i];
                ProjectVirtualBone(pose, link.Value, poseHips, origin, rot, scale, scr, ok, out var pScr, out bool pOk);
                ProjectVirtualBone(pose, link.Key, poseHips, origin, rot, scale, scr, ok, out var cScr, out bool cOk);
                Image line = _vskelLines[i];
                Image dot = _vskelDots[i];
                if (!Ui.IsNull(dot))
                {
                    dot.gameObject.SetActive(cOk);
                    dot.enabled = cOk;
                    if (cOk)
                    {
                        dot.rectTransform.anchoredPosition = cScr;
                        dot.color = new Color(0.25f, 1f, 0.65f, 1f);
                    }
                }
                if (!Ui.IsNull(line))
                {
                    bool showLine = pOk && cOk;
                    line.gameObject.SetActive(showLine);
                    line.enabled = showLine;
                    if (showLine)
                    {
                        line.color = new Color(0.2f, 0.95f, 0.6f, 0.85f);
                        SetLine(line, pScr, cScr, 1.8f);
                    }
                }
            }
        }
private void ProjectVirtualBone(MmdPose pose, string name, Vector3 bodyAnchor, Vector3 origin, Quaternion rot, float scale, Dictionary<string, Vector2> scr, Dictionary<string, bool> ok, out Vector2 screen, out bool visible)
        {
            if (scr.TryGetValue(name, out screen) && ok.TryGetValue(name, out visible))
            {
                return;
            }
            visible = false;
            screen = Vector2.zero;
            if (!pose.Pos.TryGetValue(name, out var local))
            {
                scr[name] = screen;
                ok[name] = false;
                return;
            }
            Vector3 world = origin + rot * ((local - bodyAnchor) * scale);
            Vector3 sp = ViewCam.WorldToScreenPoint(world);
            visible = sp.z > 0.05f && sp.x >= 0f && sp.x <= (float)Screen.width && sp.y >= 0f && sp.y <= (float)Screen.height;
            if (visible)
            {
                screen = WorldToAnchored(new Vector2(sp.x, sp.y));
            }
            scr[name] = screen;
            ok[name] = visible;
        }
private void ToggleVirtualSkeleton()
        {
            _showVirtualSkeleton = !_showVirtualSkeleton;
            if (_showVirtualSkeleton && _overlayRoot != null)
            {
                if (AvatarLocator.IsNull(AvatarRoot))
                {
                    Locate();
                }
                if (!AvatarLocator.IsNull(AvatarRoot))
                {
                    if (!_overlayRoot.activeSelf || _boneDots == null || _vskelDots == null)
                    {
                        _overlayRoot.SetActive(true);
                        BuildOverlay();
                    }
                }
                else
                {
                    _showVirtualSkeleton = false;
                    SetStatus("未找到角色，无法显示虚拟骨架");
                    return;
                }
            }
            if (_rtPanel != null)
            {
                SyncRetargetUI();
            }
            SetStatus(_showVirtualSkeleton ? "虚拟骨架: 显示（角色右侧，按 F8 切换）" : "虚拟骨架: 隐藏");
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
                if (OverAnyPanel(mouse))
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
private void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                ToggleVirtualSkeleton();
            }
            if (!EditMode || AvatarLocator.IsNull(SelectedBone))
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
private void HideAllBones()
        {
            if (_boneDots != null) foreach (Image d in _boneDots) if (!Ui.IsNull(d)) d.enabled = false;
            if (_boneInnerDots != null) foreach (Image d in _boneInnerDots) if (!Ui.IsNull(d)) d.enabled = false;
            if (_boneLines != null) foreach (Image l in _boneLines) if (!Ui.IsNull(l)) l.enabled = false;
            if (_boneLinesB != null) foreach (Image l in _boneLinesB) if (!Ui.IsNull(l)) l.enabled = false;
            HideHelperBones();
            HideRings();
        }
    }
}
