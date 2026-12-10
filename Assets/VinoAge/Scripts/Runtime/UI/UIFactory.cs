using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VinoAge.UI
{
    public static class UITheme
    {
        public static readonly Color Gold = new Color(0.96f, 0.80f, 0.48f);
        public static readonly Color GoldDim = new Color(0.72f, 0.58f, 0.38f);
        public static readonly Color Text = new Color(0.93f, 0.89f, 0.82f);
        public static readonly Color Placeholder = new Color(0.55f, 0.50f, 0.48f, 0.8f);
        public static readonly Color Error = new Color(1f, 0.42f, 0.40f);
        public static readonly Color Success = new Color(0.55f, 0.92f, 0.55f);
        public static readonly Color ActiveField = new Color(1f, 0.86f, 0.55f);
    }

    /// <summary>
    /// Builds uGUI/TMP widgets in code. Positions use a top-center anchor:
    /// pos.x = offset from center, pos.y = distance down from the parent's top edge (pixels).
    /// </summary>
    public static class UIFactory
    {
        public static RectTransform Rect(string name, Transform parent, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(pos.x, -pos.y);
            rt.sizeDelta = size;
            return rt;
        }

        public static RectTransform Stretch(string name, Transform parent, float padding = 0)
        {
            var rt = Rect(name, parent, Vector2.zero, Vector2.zero);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(padding, padding);
            rt.offsetMax = new Vector2(-padding, -padding);
            return rt;
        }

        public static Image Image(string name, Transform parent, Vector2 pos, Vector2 size, Sprite sprite,
            bool sliced = false, bool raycast = false)
        {
            var img = Rect(name, parent, pos, size).gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.preserveAspect = !sliced;
            img.raycastTarget = raycast;
            return img;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, Vector2 pos, Vector2 size, string text,
            float fontSize, Color color, TextAlignmentOptions align = TextAlignmentOptions.Center,
            FontStyles style = FontStyles.Normal)
        {
            var t = Rect(name, parent, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureText(t, text, fontSize, color, align, style);
            return t;
        }

        static void ConfigureText(TextMeshProUGUI t, string text, float fontSize, Color color,
            TextAlignmentOptions align, FontStyles style)
        {
            t.text = text;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.raycastTarget = false;
        }

        public static Button Button(string name, Transform parent, Vector2 pos, Vector2 size, Sprite sprite,
            string label, float fontSize = 34)
        {
            var img = Image(name, parent, pos, size, sprite, sliced: true, raycast: true);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.25f, 1.15f, 1f),
                pressedColor = new Color(0.75f, 0.7f, 0.7f),
                selectedColor = Color.white,
                disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.6f),
                colorMultiplier = 1.2f,
                fadeDuration = 0.08f
            };
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var t = Text("Label", btn.transform, Vector2.zero, Vector2.zero, label, fontSize, UITheme.Gold,
                TextAlignmentOptions.Center, FontStyles.Bold);
            var rt = t.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return btn;
        }

        public static TMP_InputField InputField(string name, Transform parent, Vector2 pos, Vector2 size,
            Sprite sprite, string placeholder, bool password = false, int characterLimit = 32)
        {
            var img = Image(name, parent, pos, size, sprite, sliced: true, raycast: true);
            var go = img.gameObject;
            go.SetActive(false); // configure fully before TMP_InputField.OnEnable runs

            var area = Stretch("Text Area", go.transform);
            area.offsetMin = new Vector2(20, 6);
            area.offsetMax = new Vector2(-20, -6);
            area.gameObject.AddComponent<RectMask2D>();

            var ph = Stretch("Placeholder", area).gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureText(ph, placeholder, 30, UITheme.Placeholder, TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
            var txt = Stretch("Text", area).gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureText(txt, "", 32, UITheme.Text, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            var field = go.AddComponent<TMP_InputField>();
            field.targetGraphic = img;
            field.textViewport = area;
            field.textComponent = txt;
            field.placeholder = ph;
            field.pointSize = 32;
            field.characterLimit = characterLimit;
            field.contentType = password ? TMP_InputField.ContentType.Password : TMP_InputField.ContentType.Standard;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.onFocusSelectAll = false;
            field.shouldHideSoftKeyboard = true; // we use our own in-world keyboard
            field.shouldHideMobileInput = true;
            field.customCaretColor = true;
            field.caretColor = UITheme.Gold;
            field.caretWidth = 3;
            field.selectionColor = new Color(0.6f, 0.15f, 0.25f, 0.6f);
            field.navigation = new Navigation { mode = Navigation.Mode.None };

            go.SetActive(true);
            return field;
        }

        public static Toggle Toggle(string name, Transform parent, Vector2 pos, Sprite bg, Sprite check, string label)
        {
            var root = Rect(name, parent, pos, new Vector2(360, 56));
            var box = Image("Box", root, new Vector2(-152, 0), new Vector2(56, 56), bg, sliced: true, raycast: true);
            var mark = Image("Check", box.transform, new Vector2(0, 4), new Vector2(48, 48), check);
            var toggle = root.gameObject.AddComponent<Toggle>();
            toggle.targetGraphic = box;
            toggle.graphic = mark;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            Text("Label", root, new Vector2(40, 0), new Vector2(280, 56), label, 30, UITheme.Text,
                TextAlignmentOptions.MidlineLeft);
            return toggle;
        }
    }
}
