using System;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AvatarPoseEditor
{
    /// <summary>
    /// 游戏原生 UI 资源：找编辑界面根节点、九宫格窗口背景、原生按钮模板、TMP 字体，
    /// 并在顶部栏克隆一个原生入口按钮。做法照搬 RoomPreviewV2。
    /// </summary>
    public static class NativeUi
    {
        private static Sprite _bgSprite;
        private static TMP_FontAsset _font;
        private static bool _resolved;
        private static float _nextEntryLogAt;
        private static string _lastEntryFailReason;
        private static Sprite _btnPrimarySprite;
        private static Sprite _btnSecondarySprite;
        private static bool _btnSpritesTried;
        private static Sprite _entrySprite;

        public static bool IsNull(UnityEngine.Object o) => (UnityEngine.Object)(object)o == (UnityEngine.Object)null;

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>房间视图左侧菜单 Body（「拍摄」按钮所在容器）。参照 RoomPreviewV2 用 GameObject.Find 完整路径。</summary>
        private static Transform FindMenuBody()
        {
            try
            {
                // 完整路径（RoomPreviewV2 验证过 SceneContext/CommonCanvas/UIPartsGroup/Body 前缀有效）
                GameObject g = GameObject.Find("SceneContext/CommonCanvas/UIPartsGroup/Body/P_RoomCenterLeftMenuObject/Body");
                if (g != null && g.activeInHierarchy) return g.transform;
            }
            catch { }
            try
            {
                GameObject g = GameObject.Find("SceneContext/CommonCanvas/UIPartsGroup/Body/P_RoomCenterLeftMenuObject");
                if (g != null && g.activeInHierarchy)
                {
                    Transform body = FindDeep(g.transform, "Body");
                    if (body != null && body.gameObject.activeInHierarchy) return body;
                }
            }
            catch { }
            try
            {
                // 全局扫描兜底（含未激活对象，过滤 activeInHierarchy + 已加载场景）
                GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    GameObject go = all[i];
                    if (go == null || go.name != "P_RoomCenterLeftMenuObject") continue;
                    if (!go.activeInHierarchy) continue;
                    try { var sc = go.scene; if (!sc.IsValid() || !sc.isLoaded) continue; } catch { }
                    Transform body = FindDeep(go.transform, "Body");
                    if (body != null && body.gameObject.activeInHierarchy) return body;
                }
            }
            catch { }
            return null;
        }

        /// <summary>「拍摄」按钮模板。</summary>
        private static Transform FindMenuSnapButton()
        {
            Transform body = FindMenuBody();
            if (body != null)
            {
                Transform snap = FindDeep(body, "RoomSnapButtonObject");
                if (snap == null) snap = FindDeep(body, "P_RoomSnapButtonObject");
                if (snap != null) return snap;
            }
            // 全局扫描兜底
            try
            {
                GameObject[] all = Resources.FindObjectsOfTypeAll<GameObject>();
                for (int i = 0; all != null && i < all.Length; i++)
                {
                    GameObject go = all[i];
                    if (go == null) continue;
                    if (go.name != "RoomSnapButtonObject" && go.name != "P_RoomSnapButtonObject") continue;
                    if (!go.activeInHierarchy) continue;
                    try { var sc = go.scene; if (!sc.IsValid() || !sc.isLoaded) continue; } catch { }
                    return go.transform;
                }
            }
            catch { }
            return null;
        }

        /// <summary>轻量查询：只走完整路径，不做任何全局扫描（UI 构建前安全使用）。</summary>
        public static bool MenuReadyLight()
        {
            return FindMenuBodyLight() != null;
        }

        /// <summary>按名字检查入口按钮是否还在（不用 Unity 对象判空，避免 IL2CPP 组件引用失效）。</summary>
        public static bool EntryButtonExistsLight()
        {
            Transform body = FindMenuBodyLight();
            if (body == null) return false;
            for (int i = 0; i < body.childCount; i++)
            {
                Transform c = body.GetChild(i);
                if (c != null && c.name == "APE_PoseButton") return true;
            }
            return false;
        }

        /// <summary>入口按钮状态探测：打印菜单 Body 与「姿态mod」按钮的真实状态（用于定位按钮不显示）。</summary>
        [System.Diagnostics.Conditional("APE_DEBUG")]
        public static void DumpEntryButtonState(string when)
        {
            try
            {
                Transform body = FindMenuBody();
                string bodyInfo = "无";
                if (body != null)
                {
                    CanvasGroup cg = body.GetComponentInParent<CanvasGroup>();
                    bodyInfo = "activeInHierarchy=" + body.gameObject.activeInHierarchy
                             + " cgAlpha=" + (cg != null ? cg.alpha.ToString("0.00") : "无")
                             + " children=" + body.childCount;
                }
                string btnInfo = "无";
                if (body != null)
                {
                    for (int i = 0; i < body.childCount; i++)
                    {
                        Transform c = body.GetChild(i);
                        if (c != null && c.name == "APE_PoseButton")
                        {
                            btnInfo = "activeInHierarchy=" + c.gameObject.activeInHierarchy
                                    + " selfActive=" + c.gameObject.activeSelf;
                            break;
                        }
                    }
                }
                Log.Msg("[APE-PROBE] " + when + " | 菜单Body=" + bodyInfo + " | 姿态按钮=" + btnInfo);
            }
            catch (Exception ex) { Log.Warning("[APE-PROBE] 异常: " + ex.Message); }
        }

        private static Transform FindMenuBodyLight()
        {
            try
            {
                GameObject g = GameObject.Find("SceneContext/CommonCanvas/UIPartsGroup/Body/P_RoomCenterLeftMenuObject/Body");
                if (g != null && g.activeInHierarchy) return g.transform;
            }
            catch { }
            try
            {
                GameObject g = GameObject.Find("SceneContext/CommonCanvas/UIPartsGroup/Body/P_RoomCenterLeftMenuObject");
                if (g != null && g.activeInHierarchy)
                {
                    Transform body = g.transform.Find("Body");
                    if (body != null && body.gameObject.activeInHierarchy) return body;
                }
            }
            catch { }
            return null;
        }

        private static Transform FindMenuSnapButtonLight()
        {
            Transform body = FindMenuBodyLight();
            if (body == null) return null;
            Transform snap = FindDeep(body, "RoomSnapButtonObject");
            if (snap == null) snap = FindDeep(body, "P_RoomSnapButtonObject");
            return snap;
        }

        /// <summary>从 DLL 内嵌资源加载原生按钮贴图（T_Button_Primary / T_Button_Secondary）。</summary>
        private static Sprite EmbeddedButtonSprite(bool primary)
        {
            try
            {
                string file = primary ? "T_Button_Primary.png" : "T_Button_Secondary.png";
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream("AvatarPoseEditor.Assets." + file))
                {
                    if (st == null) return null;
                    byte[] bytes = new byte[st.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = st.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (!ImageConversion.LoadImage(tex, bytes)) return null;
                    tex.name = file;
                    tex.hideFlags = HideFlags.HideAndDontSave;
                    // 与 RoomPreviewV2 一致：左右各 80px 为装饰端帽，只有中段拉伸
                    Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(80f, 0f, 80f, 0f));
                    if (sp != null) sp.hideFlags = HideFlags.HideAndDontSave;
                    return sp;
                }
            }
            catch { }
            return null;
        }

        private static Sprite ResolveButtonSprite(bool primary)
        {
            if (_btnSpritesTried)
            {
                return primary ? _btnPrimarySprite : _btnSecondarySprite;
            }
            _btnSpritesTried = true;
            // 优先用游戏运行时加载的原生按钮贴图
            _btnPrimarySprite = FindSprite("T_Button_Primary");
            _btnSecondarySprite = FindSprite("T_Button_Secondary");
            if (_btnPrimarySprite == null) _btnPrimarySprite = EmbeddedButtonSprite(true);
            if (_btnSecondarySprite == null) _btnSecondarySprite = EmbeddedButtonSprite(false);
            return primary ? _btnPrimarySprite : _btnSecondarySprite;
        }

        /// <summary>To-Do 窗口的 Border 节点（窗口背景九宫格）。</summary>
        private static Transform FindTodoBorder()
        {
            try
            {
                GameObject sc = GameObject.Find("SceneContext");
                if (sc == null) return null;
                Transform common = sc.transform.Find("CommonCanvas");
                if (common == null) common = FindDeep(sc.transform, "CommonCanvas");
                if (common == null) return null;
                Transform todo = FindDeep(common, "P_TodoListObject");
                if (todo == null) return null;
                Transform body = FindDeep(todo, "ToDoBody");
                if (body == null) return null;
                return FindDeep(body, "Border");
            }
            catch { }
            return null;
        }

        private static Sprite FindSprite(string name)
        {
            try
            {
                Il2CppArrayBase<Sprite> arr = Resources.FindObjectsOfTypeAll<Sprite>();
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i] != null && arr[i].name == name) return arr[i];
                }
            }
            catch { }
            return null;
        }

        public static void Resolve()
        {
            if (_resolved) return;
            try
            {
                _bgSprite = FindSprite("ShapeEditorBG");
                if (_bgSprite == null) _bgSprite = FindSprite("T_RoutineBG");
                // 房间视图：优先用 To-Do 窗口的 Border 九宫格背景
                Transform todoBorder = FindTodoBorder();
                if (todoBorder != null)
                {
                    Image bi = todoBorder.GetComponentInChildren<Image>(true);
                    if (bi != null && bi.sprite != null) _bgSprite = bi.sprite;
                }
                // 按钮贴图统一用原生 T_Button_Primary / T_Button_Secondary
                ResolveButtonSprite(true);
                ResolveButtonSprite(false);
                TextMeshProUGUI[] tmps = Resources.FindObjectsOfTypeAll<TextMeshProUGUI>();
                for (int i = 0; i < tmps.Length; i++)
                {
                    if (tmps[i] != null && tmps[i].font != null) { _font = tmps[i].font; break; }
                }
                _resolved = true;
            }
            catch { }
        }

        public static Sprite BgSprite() { Resolve(); return _bgSprite; }

        private static GameObject CloneInactive(Transform tpl, Transform parent, string name)
        {
            if (tpl == null || parent == null) return null;
            bool active = tpl.gameObject.activeSelf;
            if (active) tpl.gameObject.SetActive(false);
            GameObject go = null;
            try { go = UnityEngine.Object.Instantiate(tpl.gameObject, parent, false); }
            catch { }
            if (active) tpl.gameObject.SetActive(true);
            if (go != null) go.name = name;
            return go;
        }

        private static bool IsUiBehaviour(MonoBehaviour mb)
        {
            if (mb == null) return true;
            try
            {
                if (mb is Image || mb is RawImage || mb is Button || mb is Mask || mb is LayoutElement
                    || mb is HorizontalLayoutGroup || mb is VerticalLayoutGroup || mb is ContentSizeFitter
                    || mb is AspectRatioFitter || mb is Text || mb is InputField || mb is TextMeshProUGUI) return true;
            }
            catch { }
            // IL2CPP 枚举的 MonoBehaviour 有时只暴露基类型，用 TryCast 二次确认，避免误删布局组件
            try
            {
                if (mb.TryCast<Image>() != null || mb.TryCast<RawImage>() != null || mb.TryCast<Button>() != null
                    || mb.TryCast<Mask>() != null || mb.TryCast<LayoutElement>() != null
                    || mb.TryCast<HorizontalLayoutGroup>() != null || mb.TryCast<VerticalLayoutGroup>() != null
                    || mb.TryCast<ContentSizeFitter>() != null || mb.TryCast<AspectRatioFitter>() != null
                    || mb.TryCast<Text>() != null || mb.TryCast<InputField>() != null
                    || mb.TryCast<TextMeshProUGUI>() != null) return true;
            }
            catch { }
            return false;
        }

        private static void StripLogic(GameObject go)
        {
            MonoBehaviour[] mbs = go.GetComponentsInChildren<MonoBehaviour>(true);
            if (mbs == null) return;
            for (int i = 0; i < mbs.Length; i++)
            {
                MonoBehaviour mb = mbs[i];
                if (mb == null) continue;
                if (IsUiBehaviour(mb)) continue;
                try { UnityEngine.Object.Destroy(mb); } catch { }
            }
        }

        /// <summary>在「拍摄」按钮下方加一个原生入口按钮（克隆拍摄按钮），点击回调 onClick。
        /// light=true 时只用完整路径查找、不做全局扫描（UI 构建前安全使用）。</summary>
        public static Button AddEntryButton(string label, Action onClick, bool light = false)
        {
            if (!light) Resolve();
            Transform menuBody = light ? FindMenuBodyLight() : FindMenuBody();
            if (menuBody == null)
            {
                EntryFailLog("找不到左侧菜单 Body（P_RoomCenterLeftMenuObject/Body）");
                return null;
            }
            Transform snapTpl = light ? FindMenuSnapButtonLight() : FindMenuSnapButton();
            if (snapTpl == null)
            {
                EntryFailLog("找不到拍摄按钮模板（RoomSnapButtonObject）");
                return null;
            }

            GameObject go = CloneInactive(snapTpl, menuBody, "APE_PoseButton");
            if (go == null)
            {
                EntryFailLog("克隆拍摄按钮失败");
                return null;
            }
            StripLogic(go);
            try { go.transform.SetAsLastSibling(); } catch { }

            // 用自定义图标替换克隆自「拍摄」按钮的图片
            try
            {
                Image entryImg = go.GetComponentInChildren<Image>(true);
                if (entryImg != null)
                {
                    Sprite entry = EntrySprite();
                    if (entry != null)
                    {
                        entryImg.sprite = entry;
                        entryImg.type = Image.Type.Simple;
                        entryImg.color = Color.white;
                        entryImg.preserveAspect = true;
                    }
                }
            }
            catch { }

            TextMeshProUGUI tmp = go.GetComponentInChildren<TextMeshProUGUI>(true);
            if (tmp != null)
            {
                if (tmp.font == null && _font != null) tmp.font = _font;
                tmp.text = label ?? "";
                tmp.color = Color.white;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.raycastTarget = false;
            }
            Button btn = go.GetComponentInChildren<Button>(true);
            if (btn != null)
            {
                Image img = go.GetComponentInChildren<Image>(true);
                if (img != null) { btn.targetGraphic = img; img.raycastTarget = true; }
                btn.onClick.RemoveAllListeners();
                if (onClick != null)
                {
                    btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>((Delegate)onClick));
                }
            }
            try { go.SetActive(true); } catch { }
            EnsureEntryVisible(menuBody, snapTpl, go);
            Log.Msg("[AvatarPoseEditor] 已添加原生入口按钮（挂到 " + (menuBody != null ? menuBody.name : "?") + " 末尾）");
            return btn;
        }

        /// <summary>入口按钮自定义图标（Assets/pose_button.png 内嵌资源）。</summary>
        private static Sprite EntrySprite()
        {
            if (_entrySprite != null) return _entrySprite;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream("AvatarPoseEditor.Assets.pose_button.png"))
                {
                    if (st == null) return null;
                    byte[] bytes = new byte[st.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = st.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                    if (!ImageConversion.LoadImage(tex, bytes)) return null;
                    tex.name = "pose_button.png";
                    tex.hideFlags = HideFlags.HideAndDontSave;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.Apply(false, true);
                    Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
                        new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.zero);
                    if (sp != null) sp.hideFlags = HideFlags.HideAndDontSave;
                    _entrySprite = sp;
                    return sp;
                }
            }
            catch { }
            return null;
        }

        /// <summary>把左侧菜单容器加高一行，避免新增的第 6 个按钮被固定高度/遮罩裁掉。</summary>
        private static void EnsureEntryVisible(Transform menuBody, Transform snapTpl, GameObject clone)
        {
            try
            {
                RectTransform bodyRt = menuBody.GetComponent<RectTransform>();
                RectTransform cloneRt = clone.GetComponent<RectTransform>();
                RectTransform snapRt = snapTpl != null ? snapTpl.GetComponent<RectTransform>() : null;

                // 克隆按钮本身的首选高度为 0，VerticalLayoutGroup+CSF 会把第 6 个按钮压成 0 高。
                // 用拍摄按钮的实际高度给克隆按钮补一个 LayoutElement。
                float btnH = 56f;
                float snapRectH = snapRt != null ? snapRt.rect.height : -1f;
                float snapPrefH = -1f;
                try { if (snapRt != null) snapPrefH = LayoutUtility.GetPreferredHeight(snapRt); } catch { }
                if (snapRectH > 1f) btnH = snapRectH;
                else if (snapPrefH > 1f) btnH = snapPrefH;
                else if (cloneRt != null && cloneRt.rect.height > 1f) btnH = cloneRt.rect.height;

                LayoutElement le = clone.GetComponent<LayoutElement>();
                if (le == null) le = clone.AddComponent<LayoutElement>();
                le.ignoreLayout = false;
                le.preferredHeight = btnH;
                le.minHeight = btnH;
                le.flexibleHeight = 0f;
                if (cloneRt != null)
                {
                    Vector2 csz = cloneRt.sizeDelta;
                    csz.y = btnH;
                    cloneRt.sizeDelta = csz;
                }

                VerticalLayoutGroup vlg = menuBody.GetComponent<VerticalLayoutGroup>();
                float spacing = 4f;
                if (vlg != null && vlg.spacing > 0f) spacing = vlg.spacing;
                ContentSizeFitter csf = menuBody.GetComponent<ContentSizeFitter>();
                bool csfPreferred = csf != null && (int)csf.verticalFit == 2; // FitMode.PreferredSize
                float addH = btnH + spacing;

                // 诊断：记录容器结构与克隆状态（下次仍看不到按钮时看这条）
                string comps = "";
                try
                {
                    if (bodyRt != null)
                    {
                        comps += " bodySize=" + bodyRt.sizeDelta.x.ToString("0") + "x" + bodyRt.sizeDelta.y.ToString("0");
                        comps += " bodyPos=" + bodyRt.anchoredPosition.x.ToString("0") + "," + bodyRt.anchoredPosition.y.ToString("0");
                    }
                    Image bi = menuBody.GetComponent<Image>();
                    if (bi != null) comps += " img=" + (bi.sprite != null ? bi.sprite.name : "null") + "(" + bi.type + ")";
                    if (menuBody.GetComponent<Mask>() != null) comps += " Mask";
                    if (menuBody.GetComponent<RectMask2D>() != null) comps += " RectMask2D";
                    CanvasGroup cg0 = menuBody.GetComponent<CanvasGroup>();
                    if (cg0 != null) comps += " CanvasGroup=" + cg0.alpha.ToString("0.00");
                    if (vlg != null)
                        comps += " VLG(spacing=" + vlg.spacing.ToString("0.#") + ",ctrlH=" + vlg.childControlHeight +
                                 ",forceH=" + vlg.childForceExpandHeight + ")";
                    if (csf != null) comps += " CSF(v=" + csf.verticalFit + ",h=" + csf.horizontalFit + ")";
                    comps += " cloneActive=" + clone.activeInHierarchy + " cloneH=" + btnH.ToString("0.#");
                    comps += " snapRectH=" + snapRectH.ToString("0.#") + " snapPrefH=" + snapPrefH.ToString("0.#");
                    if (cloneRt != null)
                        comps += " clonePos=" + cloneRt.anchoredPosition.x.ToString("0") + "," + cloneRt.anchoredPosition.y.ToString("0");
                }
                catch { }
                Log.Msg("[APE-ENTRY] body=" + menuBody.name + " children=" + menuBody.childCount + comps);

                if (vlg != null && bodyRt != null)
                {
                    // CSF 会按子节点首选高度自动撑开；没有 CSF 时才手动加高
                    if (!csfPreferred)
                    {
                        Vector2 sz = bodyRt.sizeDelta;
                        sz.y += addH;
                        bodyRt.sizeDelta = sz;
                        Log.Msg("[APE-ENTRY] grew body height by " + addH.ToString("0.#") + " -> " + sz.y.ToString("0.#"));
                    }
                    else
                    {
                        Log.Msg("[APE-ENTRY] CSF PreferredSize will auto-grow body by " + addH.ToString("0.#"));
                    }
                    try { LayoutRebuilder.MarkLayoutForRebuild(bodyRt); } catch { }
                    if (bodyRt.parent != null)
                    {
                        try
                        {
                            RectTransform prt = bodyRt.parent.GetComponent<RectTransform>();
                            if (prt != null) LayoutRebuilder.MarkLayoutForRebuild(prt);
                        }
                        catch { }
                    }
                }
                else if (cloneRt != null && snapRt != null)
                {
                    // 没有布局组时：按拍摄按钮位置手动放到它下面
                    cloneRt.anchorMin = snapRt.anchorMin;
                    cloneRt.anchorMax = snapRt.anchorMax;
                    cloneRt.pivot = snapRt.pivot;
                    cloneRt.sizeDelta = snapRt.sizeDelta;
                    cloneRt.anchoredPosition = snapRt.anchoredPosition + new Vector2(0f, -(snapRt.sizeDelta.y + spacing));
                    Log.Msg("[APE-ENTRY] no VLG, placed clone manually below snap");
                }

                // 如果父级有遮罩，也把遮罩容器放大，否则第 6 个按钮会被裁掉
                Transform cur = menuBody.parent;
                for (int i = 0; i < 4 && cur != null; i++)
                {
                    bool mask = cur.GetComponent<Mask>() != null || cur.GetComponent<RectMask2D>() != null;
                    if (mask)
                    {
                        RectTransform rrt = cur.GetComponent<RectTransform>();
                        if (rrt != null)
                        {
                            Vector2 sz = rrt.sizeDelta;
                            sz.y += addH;
                            rrt.sizeDelta = sz;
                            try { LayoutRebuilder.MarkLayoutForRebuild(rrt); } catch { }
                            Log.Msg("[APE-ENTRY] grew mask ancestor " + cur.name + " -> " + sz.y.ToString("0.#"));
                        }
                    }
                    cur = cur.parent;
                }
            }
            catch (Exception ex)
            {
                Log.Warning("[APE-ENTRY] 布局处理失败: " + ex.Message);
            }
        }

        private static void EntryFailLog(string reason)
        {
            if (reason == _lastEntryFailReason && Time.unscaledTime < _nextEntryLogAt) return;
            _lastEntryFailReason = reason;
            _nextEntryLogAt = Time.unscaledTime + 8f;
            Log.Warning("[AvatarPoseEditor] 入口按钮未添加：" + reason);
        }

        /// <summary>取原生按钮贴图（T_Button_Primary / T_Button_Secondary）。</summary>
        public static Sprite ButtonSprite(bool primary)
        {
            Resolve();
            return ResolveButtonSprite(primary);
        }

        /// <summary>创建 TMP 文本（原生字体）。</summary>
        public static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float fontSize, Vector2 pos, Vector2 sizeDelta, Color color, TextAlignmentOptions align)
        {
            Resolve();
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            go.transform.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            go.layer = parent.gameObject.layer;
            TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text ?? "";
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>加粗 TMP 文字笔画（FaceDilate，0=默认，0.5 约 2 倍线条）。</summary>
        public static void ThickenLabel(TextMeshProUGUI tmp, float faceDilate)
        {
            if (tmp == null) return;
            try
            {
                Material mat = tmp.fontMaterial; // 取得该文本自己的材质实例
                if (mat == null) return;
                mat.SetFloat("_FaceDilate", faceDilate);
                try { tmp.SetMaterialDirty(); } catch { }
            }
            catch { }
        }

        /// <summary>创建原生风格按钮（原生按钮贴图 + TMP 标签）。</summary>
        public static Button CreateButton(Transform parent, bool primary, string name, string label, float fontSize, Vector2 pos, Vector2 sizeDelta, Action onClick, out TextMeshProUGUI labelTmp)
        {
            labelTmp = null;
            GameObject go = new GameObject(name);
            RectTransform rt = go.AddComponent<RectTransform>();
            go.transform.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            go.layer = parent.gameObject.layer;

            Image img = go.AddComponent<Image>();
            Sprite spr = ButtonSprite(primary);
            if (spr != null)
            {
                img.sprite = spr;
                img.type = Image.Type.Sliced;
                // 端帽按原始高度比例显示，只有中段拉伸（与原生按钮一致）
                float mult = 1f;
                try { float sh = spr.rect.height; if (sh > 1f && sizeDelta.y > 1f) mult = sh / sizeDelta.y; } catch { }
                img.pixelsPerUnitMultiplier = mult;
                img.color = Color.white;
            }
            else
            {
                img.sprite = Ui.White();
                img.color = primary ? new Color(0.16f, 0.55f, 0.9f, 0.95f) : new Color(0.12f, 0.16f, 0.24f, 0.95f);
            }
            img.raycastTarget = true;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            try
            {
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(0.95f, 0.97f, 1f, 1f);
                cb.pressedColor = new Color(0.82f, 0.86f, 0.9f, 1f);
                cb.selectedColor = Color.white;
                cb.disabledColor = new Color(1f, 1f, 1f, 0.5f);
                cb.colorMultiplier = 1f;
                cb.fadeDuration = 0.08f;
                btn.colors = cb;
            }
            catch { }

            TextMeshProUGUI tmp = CreateLabel(go.transform, "Text", label, fontSize, Vector2.zero, sizeDelta, primary ? new Color32(12, 12, 12, 255) : Color.white, TextAlignmentOptions.Center);
            if (tmp != null)
            {
                RectTransform trt = tmp.GetComponent<RectTransform>();
                trt.anchorMin = Vector2.zero;
                trt.anchorMax = Vector2.one;
                trt.offsetMin = new Vector2(4f, 2f);
                trt.offsetMax = new Vector2(-4f, -2f);
                labelTmp = tmp;
            }
            if (onClick != null)
            {
                btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>((Delegate)onClick));
            }
            return btn;
        }
    }
}
