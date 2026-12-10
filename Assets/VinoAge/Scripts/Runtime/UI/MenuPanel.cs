using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace VinoAge.UI
{
    /// <summary>
    /// A floating world-space menu (point with a controller ray and pull the trigger, or poke;
    /// mouse in the editor). Content is rebuilt from scratch by a callback whenever something
    /// changes, which keeps every menu simple: tabs + paged rows + buttons.
    /// Coordinates: x from the centre, y downward from the top, in canvas pixels.
    /// </summary>
    public class MenuPanel : MonoBehaviour
    {
        public static Sprite DefaultPanel, DefaultButton, DefaultButtonAlt;

        public float Width { get; private set; }
        public float Height { get; private set; }
        public RectTransform Root { get; private set; }
        public int Page;
        public int Tab;

        Action<MenuPanel> build;
        RectTransform content;
        Image background;
        bool rebuildQueued;

        public static MenuPanel Create(string name, Vector2 size, float metersPerPixel = 0.001f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = Camera.main;
            go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<TrackedDeviceGraphicRaycaster>();
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * metersPerPixel;
            var p = go.AddComponent<MenuPanel>();
            p.Root = rt;
            p.Width = size.x;
            p.Height = size.y;
            p.background = go.AddComponent<Image>();
            p.background.sprite = DefaultPanel;
            p.background.type = Image.Type.Sliced;
            if (DefaultPanel == null) p.background.color = new Color(0.08f, 0.06f, 0.06f, 0.94f);
            return p;
        }

        /// <summary>Place in front of a viewer, facing them.</summary>
        public void PlaceBefore(Transform head, float distance, float down, float yaw = 0f)
        {
            var f = head.forward;
            f.y = 0;
            f = f.sqrMagnitude < 0.001f ? Vector3.forward : f.normalized;
            f = Quaternion.Euler(0, yaw, 0) * f;
            var pos = head.position + f * distance + Vector3.down * down;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position));
        }

        public void SetBuilder(Action<MenuPanel> builder)
        {
            build = builder;
            Rebuild();
        }

        /// <summary>Rebuild at the end of the frame (safe to call from a button handler).</summary>
        public void Refresh() => rebuildQueued = true;

        void LateUpdate()
        {
            if (!rebuildQueued) return;
            rebuildQueued = false;
            Rebuild();
        }

        public void Rebuild()
        {
            if (content != null) Destroy(content.gameObject);
            content = UIFactory.Stretch("Content", Root);
            build?.Invoke(this);
        }

        public void Resize(float height)
        {
            Height = height;
            Root.sizeDelta = new Vector2(Width, height);
        }

        // ------------------------------------------------------------------ widgets
        public TextMeshProUGUI Label(float x, float y, float w, float h, string text, float size = 28f,
            TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, Color? color = null, FontStyles style = FontStyles.Normal)
        {
            var t = UIFactory.Text("Text", content, new Vector2(x, y), new Vector2(w, h), text, size, color ?? UITheme.Text, align, style);
            t.richText = true;
            return t;
        }

        public void Title(string title, string subtitle = null)
        {
            Label(0, 26, Width - 80, 56, title, 42, TextAlignmentOptions.Center, UITheme.Gold, FontStyles.Bold);
            if (!string.IsNullOrEmpty(subtitle)) Label(0, 84, Width - 80, 36, subtitle, 24, TextAlignmentOptions.Center);
        }

        public Button Button(float x, float y, float w, float h, string label, Action onClick, bool enabled = true,
            float fontSize = 26, bool alt = false)
        {
            var sprite = alt && DefaultButtonAlt != null ? DefaultButtonAlt : DefaultButton;
            var b = UIFactory.Button("Button", content, new Vector2(x, y), new Vector2(w, h), sprite, label, fontSize);
            if (sprite == null) b.GetComponent<Image>().color = new Color(0.3f, 0.12f, 0.15f, 0.95f);
            var t = b.GetComponentInChildren<TextMeshProUGUI>();
            t.richText = true;
            b.interactable = enabled;
            if (onClick != null) b.onClick.AddListener(() => { onClick(); Refresh(); });
            return b;
        }

        /// <summary>A row of tab buttons; returns the y below them.</summary>
        public float Tabs(float y, IList<string> names)
        {
            float w = (Width - 80) / names.Count;
            for (int i = 0; i < names.Count; i++)
            {
                int idx = i;
                string label = i == Tab ? $"<color=#FFFFFF><u>{names[i]}</u></color>" : names[i];
                Button(-Width / 2 + 40 + w * (i + 0.5f), y, w - 8, 54, label, () => { Tab = idx; Page = 0; }, true, 24, alt: i == Tab);
            }
            return y + 66;
        }

        /// <summary>Paged list. <paramref name="row"/> draws item i at y. Returns the y below the pager.</summary>
        public float List<T>(float y, IList<T> items, int perPage, float rowH, Action<T, int, float> row, string empty = "Nothing here.")
        {
            int pages = Mathf.Max(1, Mathf.CeilToInt(items.Count / (float)perPage));
            Page = Mathf.Clamp(Page, 0, pages - 1);
            if (items.Count == 0) Label(0, y, Width - 100, 50, $"<i>{empty}</i>", 26, TextAlignmentOptions.Center, UITheme.GoldDim);
            for (int i = Page * perPage, k = 0; i < items.Count && k < perPage; i++, k++) row(items[i], i, y + k * rowH);
            float bottom = y + perPage * rowH + 6;
            if (pages > 1)
            {
                Button(-150, bottom, 120, 50, "Prev", () => Page--, Page > 0, 26, alt: true);
                Label(0, bottom, 160, 50, $"{Page + 1} / {pages}", 24, TextAlignmentOptions.Center);
                Button(150, bottom, 120, 50, "Next", () => Page++, Page < pages - 1, 26, alt: true);
            }
            return bottom + 60;
        }
    }
}
