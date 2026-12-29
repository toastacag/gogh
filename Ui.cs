using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AvatarPoseEditor
{
    /// <summary>
    /// uGUI 构建辅助。全部照搬 FreeAccessory 已验证的模式（IMGUI/GUILayout/GL 在本游戏里被 IL2CPP 裁剪，不能用）。
    /// </summary>
    public static class Ui
    {
        private static Font _font;
        private static Sprite _white;
        private static Sprite _ring;
        private static Sprite _square;

        public static bool IsNull(UnityEngine.Object o)
        {
            return (UnityEngine.Object)(object)o == (UnityEngine.Object)null;
        }

        public static Font Font()
        {
            if (Ui.IsNull(_font))
            {
                Il2CppStringArray names = new string[3] { "Microsoft YaHei", "SimHei", "Arial" };
                _font = UnityEngine.Font.CreateDynamicFontFromOSFont(names, 16);
                if (Ui.IsNull(_font))
                {
                    _font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                }
            }
            return _font;
        }

        public static Sprite White()
        {
            if (Ui.IsNull(_white))
            {
                Texture2D t = Texture2D.whiteTexture;
                _white = Sprite.Create(t, new Rect(0f, 0f, (float)t.width, (float)t.height), new Vector2(0.5f, 0.5f));
            }
            return _white;
        }

        /// <summary>空心圆环（64x64，环带约 23..30px），用于骨骼点与旋转手柄。</summary>
        public static Sprite Ring()
        {
            if (Ui.IsNull(_ring))
            {
                Texture2D t = new Texture2D(64, 64, (TextureFormat)4, false);
                Vector2 c = new Vector2(32f, 32f);
                for (int i = 0; i < 64; i++)
                {
                    for (int j = 0; j < 64; j++)
                    {
                        float d = Vector2.Distance(new Vector2((float)j, (float)i), c);
                        bool on = d > 23f && d < 30f;
                        t.SetPixel(j, i, on ? Color.white : Color.clear);
                    }
                }
                t.Apply();
                _ring = Sprite.Create(t, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f));
            }
            return _ring;
        }

        /// <summary>实心方块（64x64，带边距），用于手肘/脚踝等可拖拽手柄骨骼。</summary>
        public static Sprite Square()
        {
            if (Ui.IsNull(_square))
            {
                Texture2D t = new Texture2D(64, 64, (TextureFormat)4, false);
                for (int i = 0; i < 64; i++)
                {
                    for (int j = 0; j < 64; j++)
                    {
                        bool on = i >= 8 && i <= 55 && j >= 8 && j <= 55;
                        t.SetPixel(j, i, on ? Color.white : Color.clear);
                    }
                }
                t.Apply();
                _square = Sprite.Create(t, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f));
            }
            return _square;
        }

        public static GameObject CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name)
            {
                layer = LayerMask.NameToLayer("UI")
            };
            ((Transform)go.AddComponent<RectTransform>()).SetParent(parent, false);
            return go;
        }

        public static GameObject CreateButton(string name, Transform parent, string label, int fontSize, Vector2 pos, Vector2 sizeDelta, Action onClick)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            Image img = go.AddComponent<Image>();
            img.sprite = White();
            img.color = new Color(0.12f, 0.2f, 0.3f, 0.95f);
            Button b = go.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>((Delegate)onClick));
            GameObject txtGo = CreateUIObject("Text", go.transform);
            RectTransform trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f);
            trt.offsetMax = new Vector2(-8f, -2f);
            Text txt = txtGo.AddComponent<Text>();
            txt.text = label;
            txt.font = Font();
            txt.fontSize = fontSize;
            txt.alignment = (TextAnchor)4;
            txt.color = Color.white;
            return go;
        }

        public static InputField CreateInputField(string name, Transform parent, string initialText, int fontSize, Vector2 pos, Vector2 sizeDelta, Action<string> onEnd)
        {
            GameObject go = CreateUIObject(name, parent);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            Image bg = go.AddComponent<Image>();
            bg.sprite = White();
            bg.color = new Color(0.1f, 0.16f, 0.24f, 0.95f);
            InputField input = go.AddComponent<InputField>();

            GameObject textGo = CreateUIObject("Text", go.transform);
            RectTransform trt = textGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(6f, 2f);
            trt.offsetMax = new Vector2(-6f, -2f);
            Text txt = textGo.AddComponent<Text>();
            txt.font = Font();
            txt.fontSize = fontSize;
            txt.color = Color.white;
            txt.alignment = (TextAnchor)3;
            txt.supportRichText = false;

            GameObject phGo = CreateUIObject("Placeholder", go.transform);
            RectTransform prt = phGo.GetComponent<RectTransform>();
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.offsetMin = new Vector2(6f, 2f);
            prt.offsetMax = new Vector2(-6f, -2f);
            Text ph = phGo.AddComponent<Text>();
            ph.font = Font();
            ph.fontSize = fontSize;
            ph.color = new Color(1f, 1f, 1f, 0.5f);
            ph.alignment = (TextAnchor)3;
            ph.supportRichText = false;
            ph.text = "帧号";

            input.textComponent = txt;
            input.placeholder = ph;
            input.text = initialText;
            input.lineType = (InputField.LineType)0;
            if (onEnd != null)
            {
                input.onEndEdit.AddListener(DelegateSupport.ConvertDelegate<UnityAction<string>>((Delegate)(System.Action<string>)onEnd));
            }
            return input;
        }
    }
}
