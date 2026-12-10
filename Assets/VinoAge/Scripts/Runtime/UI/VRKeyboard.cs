using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace VinoAge.UI
{
    /// <summary>
    /// World-space keyboard driven by XR ray/poke. It types into whichever registered
    /// TMP_InputField was selected last, so it never depends on the system keyboard.
    /// </summary>
    public class VRKeyboard : MonoBehaviour
    {
        [SerializeField] Sprite keySprite;
        [SerializeField] Sprite backgroundSprite;
        [SerializeField] TMP_Text targetLabel;

        /// <summary>Enter key pressed while a field is targeted.</summary>
        public event Action<TMP_InputField> Submitted;
        /// <summary>Next/Tab key pressed.</summary>
        public event Action<TMP_InputField> NextRequested;

        public TMP_InputField Target { get; private set; }

        readonly List<KeyboardKey> keys = new List<KeyboardKey>();
        readonly Dictionary<TMP_InputField, string> fieldNames = new Dictionary<TMP_InputField, string>();
        bool shift;

        const float KeySize = 72f, Gap = 8f, Pitch = KeySize + Gap, TopMargin = 78f;

        // Tokens in braces are special keys; ":n" sets the width in key units.
        static readonly string[][] Layout =
        {
            new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "{BKSP}:1.5" },
            new[] { "q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "-" },
            new[] { "a", "s", "d", "f", "g", "h", "j", "k", "l", "@", "_" },
            new[] { "{SHIFT}:1.5", "z", "x", "c", "v", "b", "n", "m", ".", "!", "{CLEAR}:1.5" },
            new[] { "{NEXT}:2.5", "{SPACE}:5.5", "{ENTER}:3" },
        };

        public static Vector2 PreferredSize => new Vector2(11.5f * Pitch + 60f, Layout.Length * Pitch + TopMargin + 30f);

        void Awake()
        {
            GetComponentsInChildren(true, keys);
            if (keys.Count == 0)
            {
                Build();
                GetComponentsInChildren(true, keys);
            }

            foreach (var k in keys)
            {
                var key = k;
                key.button.onClick.AddListener(() => Press(key));
            }
            RefreshLabels();
            SetTarget(null);
        }

        public void Register(TMP_InputField field, string displayName)
        {
            fieldNames[field] = displayName;
            field.shouldHideSoftKeyboard = true;
            field.shouldHideMobileInput = true;
            field.onSelect.AddListener(_ => SetTarget(field));
        }

        public void SetTarget(TMP_InputField field)
        {
            if (Target != null && Target.targetGraphic != null)
                Target.targetGraphic.color = Color.white;

            Target = field;

            if (Target != null && Target.targetGraphic != null)
                Target.targetGraphic.color = UITheme.ActiveField;

            if (targetLabel != null)
            {
                targetLabel.text = Target == null
                    ? "Point at a field to start typing"
                    : "Typing: " + (fieldNames.TryGetValue(Target, out var n) ? n : Target.name);
            }
        }

        void Press(KeyboardKey key)
        {
            switch (key.type)
            {
                case KeyboardKey.KeyType.Shift:
                    shift = !shift;
                    RefreshLabels();
                    return;
                case KeyboardKey.KeyType.Next:
                    if (Target != null) NextRequested?.Invoke(Target);
                    return;
                case KeyboardKey.KeyType.Enter:
                    if (Target != null) Submitted?.Invoke(Target);
                    return;
            }

            if (Target == null || !Target.interactable)
                return;

            var text = Target.text ?? "";
            switch (key.type)
            {
                case KeyboardKey.KeyType.Backspace:
                    if (text.Length > 0) Target.text = text.Substring(0, text.Length - 1);
                    break;
                case KeyboardKey.KeyType.Clear:
                    Target.text = "";
                    break;
                case KeyboardKey.KeyType.Space:
                    Append(" ");
                    break;
                case KeyboardKey.KeyType.Character:
                    Append(shift ? key.value.ToUpperInvariant() : key.value);
                    if (shift && char.IsLetter(key.value[0]))
                    {
                        shift = false; // one-shot shift
                        RefreshLabels();
                    }
                    break;
            }
        }

        void Append(string s)
        {
            if (Target.characterLimit > 0 && Target.text.Length >= Target.characterLimit)
                return;
            Target.text += s;
        }

        void RefreshLabels()
        {
            foreach (var k in keys)
            {
                if (k.type == KeyboardKey.KeyType.Character && k.label != null)
                    k.label.text = shift ? k.value.ToUpperInvariant() : k.value;
                if (k.type == KeyboardKey.KeyType.Shift && k.label != null)
                    k.label.color = shift ? Color.white : UITheme.Gold;
            }
        }

        /// <summary>Creates the key objects. Called by the editor scene builder (or at runtime if empty).</summary>
        public void Build()
        {
            var root = (RectTransform)transform;
            root.sizeDelta = PreferredSize;

            if (backgroundSprite != null && GetComponent<Image>() == null)
            {
                var bg = gameObject.AddComponent<Image>();
                bg.sprite = backgroundSprite;
                bg.type = Image.Type.Sliced;
                bg.raycastTarget = true; // blocks rays from passing through to the world
            }

            if (targetLabel == null)
            {
                targetLabel = UIFactory.Text("Target Label", root, new Vector2(0, 22), new Vector2(800, 44),
                    "Point at a field to start typing", 30, UITheme.GoldDim);
            }

            for (int r = 0; r < Layout.Length; r++)
            {
                var row = Layout[r];
                float units = 0;
                foreach (var token in row) units += Parse(token, out _, out _).width;
                float x = -(units * Pitch - Gap) / 2f;
                float y = TopMargin + r * Pitch;

                foreach (var token in row)
                {
                    var def = Parse(token, out var type, out var value);
                    float w = def.width * Pitch - Gap;
                    var btn = UIFactory.Button("Key " + (string.IsNullOrEmpty(value) ? type.ToString() : value),
                        root, new Vector2(x + w / 2f, y), new Vector2(w, KeySize), keySprite, def.label, 34);
                    var key = btn.gameObject.AddComponent<KeyboardKey>();
                    key.type = type;
                    key.value = value;
                    key.button = btn;
                    key.label = btn.GetComponentInChildren<TMP_Text>();
                    x += def.width * Pitch;
                }
            }
        }

        struct KeyDef { public float width; public string label; }

        static KeyDef Parse(string token, out KeyboardKey.KeyType type, out string value)
        {
            float width = 1f;
            var parts = token.Split(':');
            if (parts.Length > 1) float.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out width);
            var t = parts[0];
            value = "";
            switch (t)
            {
                case "{BKSP}": type = KeyboardKey.KeyType.Backspace; return new KeyDef { width = width, label = "Back" };
                case "{SHIFT}": type = KeyboardKey.KeyType.Shift; return new KeyDef { width = width, label = "Shift" };
                case "{CLEAR}": type = KeyboardKey.KeyType.Clear; return new KeyDef { width = width, label = "Clear" };
                case "{SPACE}": type = KeyboardKey.KeyType.Space; return new KeyDef { width = width, label = "Space" };
                case "{NEXT}": type = KeyboardKey.KeyType.Next; return new KeyDef { width = width, label = "Next" };
                case "{ENTER}": type = KeyboardKey.KeyType.Enter; return new KeyDef { width = width, label = "Enter" };
                default:
                    type = KeyboardKey.KeyType.Character;
                    value = t;
                    return new KeyDef { width = width, label = t };
            }
        }
    }
}
