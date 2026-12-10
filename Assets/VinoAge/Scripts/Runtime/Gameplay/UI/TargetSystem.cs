using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VinoAge.UI;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Targeting: whatever monster your right controller (or, on desktop, your view) points at
    /// becomes the target and sticks until it dies or you point at another. A small panel at the
    /// top of your view shows its name, level, difficulty colour and HP.
    /// </summary>
    public class TargetSystem : MonoBehaviour
    {
        public float range = 40f;
        public float pickAngle = 7f;

        public static TrainingTarget Current { get; private set; }

        Transform panel;
        TMP_Text title, info;
        RectTransform hpFill;
        float nextPick;

        void Start() => Build();

        void Build()
        {
            var go = new GameObject("Target Panel", typeof(RectTransform));
            go.layer = 5;
            panel = go.transform;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)panel;
            rt.sizeDelta = new Vector2(520, 120);
            rt.localScale = Vector3.one * 0.0008f;
            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.03f, 0.05f, 0.78f);
            bg.raycastTarget = false;
            title = UIFactory.Text("Name", rt, new Vector2(0, 6), new Vector2(500, 44), "", 32, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
            title.richText = true;
            var barBg = UIFactory.Rect("HP", rt, new Vector2(0, 54), new Vector2(480, 22)).gameObject.AddComponent<Image>();
            barBg.color = new Color(0, 0, 0, 0.7f);
            barBg.raycastTarget = false;
            var fill = UIFactory.Stretch("Fill", barBg.transform, 2).gameObject.AddComponent<Image>();
            fill.color = new Color(0.85f, 0.15f, 0.2f);
            fill.raycastTarget = false;
            hpFill = fill.rectTransform;
            info = UIFactory.Text("Info", rt, new Vector2(0, 80), new Vector2(500, 32), "", 22, UITheme.Text);
            info.richText = true;
            go.SetActive(false);
        }

        void Update()
        {
            var rig = PlayerRig.Instance;
            if (rig == null) return;
            if (Current != null && (!Current || !Current.IsAlive || (Current.AimPoint - rig.Head.position).magnitude > range * 1.2f))
                Current = null;
            if (Time.time >= nextPick)
            {
                nextPick = Time.time + 0.1f;
                Pick(rig);
            }
        }

        void Pick(PlayerRig rig)
        {
            // point with the right controller when it is tracked, else use the view
            var hand = rig.Right.transform;
            bool handTracked = hand != null && hand.parent != rig.Head;
            var from = handTracked ? hand.position : rig.Head.position;
            var dir = handTracked ? hand.forward : rig.Head.forward;
            TrainingTarget best = null;
            float bestAngle = pickAngle;
            foreach (var t in TrainingTarget.All)
            {
                if (!t.IsAlive) continue;
                var to = t.AimPoint - from;
                if (to.magnitude > range) continue;
                // bigger monsters are easier to point at
                float a = Vector3.Angle(dir, to) - Mathf.Atan2(t.labelHeight * 0.35f, to.magnitude) * Mathf.Rad2Deg;
                if (a < bestAngle) { bestAngle = a; best = t; }
            }
            if (best != null) Current = best;
        }

        void LateUpdate()
        {
            var rig = PlayerRig.Instance;
            if (panel == null || rig == null) return;
            bool show = Current != null;
            if (panel.gameObject.activeSelf != show) panel.gameObject.SetActive(show);
            if (!show) return;

            var f = rig.HeadForwardFlat;
            var want = rig.Head.position + f * 1.1f + Vector3.up * 0.32f;
            panel.position = Vector3.Lerp(panel.position, want, 1f - Mathf.Exp(-5f * Time.deltaTime));
            if ((panel.position - want).sqrMagnitude > 4f) panel.position = want;
            panel.rotation = Quaternion.LookRotation(panel.position - rig.Head.position);

            var t = Current;
            var p = PlayerProgress.Instance;
            int pl = p != null ? p.Level : t.level;
            var con = TrainingTarget.ConColor(t.level, pl);
            string rank = t.rank == 2 ? " <color=#FF5A3C>[Raid Boss]</color>" : t.rank == 1 ? " <color=#FFC84B>[Champion]</color>" : "";
            title.text = $"<color=#{ColorUtility.ToHtmlStringRGB(con)}>Lv {t.level}</color> {t.displayName}{rank}";
            hpFill.anchorMin = Vector2.zero;
            hpFill.anchorMax = new Vector2(Mathf.Clamp01(t.Hp / t.MaxHp), 1f);
            float dist = (t.transform.position - rig.FeetPosition).magnitude;
            info.text = $"<color=#{ColorUtility.ToHtmlStringRGB(con)}>{TrainingTarget.ConWord(t.level, pl)}</color> · {t.Hp:0}/{t.MaxHp:0} HP · {dist:0} m";
        }
    }
}
