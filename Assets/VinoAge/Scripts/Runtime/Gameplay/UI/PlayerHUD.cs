using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VinoAge.UI;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Small status panel (level, HP, MP, XP, skill cooldowns) that lazily follows the
    /// player's view, sitting low-left so it never blocks the action.
    /// </summary>
    public class PlayerHUD : MonoBehaviour
    {
        public float distance = 0.85f;
        public float yawOffset = -28f;
        public float heightOffset = -0.38f;
        public float followSpeed = 4f;

        PlayerRig rig;
        PlayerProgress progress;
        Transform panel;
        TMP_Text levelText, hpText, mpText, xpText;
        RectTransform hpFill, mpFill, xpFill;
        readonly TMP_Text[] skillTexts = new TMP_Text[3];

        void Start()
        {
            rig = PlayerRig.Instance;
            progress = PlayerProgress.Instance;
            Build();
            SnapToView();
        }

        void Build()
        {
            var go = new GameObject("Player HUD", typeof(RectTransform));
            go.layer = 5;
            panel = go.transform;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)panel;
            rt.sizeDelta = new Vector2(560, 300);
            rt.localScale = Vector3.one * 0.0008f;

            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.03f, 0.05f, 0.82f);
            bg.raycastTarget = false;

            levelText = UIFactory.Text("Level", rt, new Vector2(0, 12), new Vector2(520, 50), "", 38, UITheme.Gold,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            (hpFill, hpText) = Bar(rt, 70, new Color(0.8f, 0.15f, 0.2f));
            (mpFill, mpText) = Bar(rt, 112, new Color(0.2f, 0.4f, 0.9f));
            (xpFill, xpText) = Bar(rt, 154, new Color(0.85f, 0.65f, 0.25f));
            for (int i = 0; i < 3; i++)
                skillTexts[i] = UIFactory.Text("Skill " + i, rt, new Vector2(0, 200 + i * 30), new Vector2(520, 30), "",
                    24, UITheme.Text, TextAlignmentOptions.MidlineLeft);
        }

        static (RectTransform, TMP_Text) Bar(RectTransform parent, float y, Color color)
        {
            var bg = UIFactory.Rect("Bar", parent, new Vector2(0, y), new Vector2(520, 34)).gameObject.AddComponent<Image>();
            bg.color = new Color(0, 0, 0, 0.7f);
            bg.raycastTarget = false;
            var fill = UIFactory.Stretch("Fill", bg.transform, 3).gameObject.AddComponent<Image>();
            fill.color = color;
            fill.raycastTarget = false;
            var text = UIFactory.Text("Text", bg.transform, new Vector2(0, 0), new Vector2(520, 34), "", 22, Color.white);
            return (fill.rectTransform, text);
        }

        static void SetFill(RectTransform fill, float k)
        {
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Mathf.Clamp01(k), 1f);
        }

        Vector3 TargetPosition(out Quaternion rot)
        {
            var dir = Quaternion.Euler(0, yawOffset, 0) * rig.HeadForwardFlat;
            var pos = rig.Head.position + dir * distance + Vector3.up * heightOffset;
            rot = Quaternion.LookRotation(pos - rig.Head.position);
            return pos;
        }

        void SnapToView()
        {
            if (rig == null) return;
            panel.position = TargetPosition(out var rot);
            panel.rotation = rot;
        }

        void LateUpdate()
        {
            if (rig == null || progress == null || panel == null) return;

            var target = TargetPosition(out _);
            float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
            panel.position = Vector3.Lerp(panel.position, target, k);
            panel.rotation = Quaternion.LookRotation(panel.position - rig.Head.position);

            var def = ProfessionDatabase.Get(progress.Profession);
            levelText.text = $"Lv {progress.Level}  <size=70%><color=#EDE3D1>{def.name}</color></size>";
            SetFill(hpFill, progress.Hp / progress.MaxHp);
            hpText.text = $"HP {progress.Hp:0} / {progress.MaxHp:0}";
            SetFill(mpFill, progress.Mp / progress.MaxMp);
            mpText.text = $"MP {progress.Mp:0} / {progress.MaxMp:0}";
            SetFill(xpFill, progress.XpFraction);
            xpText.text = progress.IsMaxLevel ? "MAX LEVEL" : $"XP {progress.XpFraction * 100f:0.0}%";

            for (int i = 0; i < 3; i++)
            {
                var s = def.skills[i];
                if (!rig.IsUnlocked(s))
                    skillTexts[i].text = $"<color=#6E6660>{s.name}  (Lv {s.unlockLevel})</color>";
                else
                {
                    float cd = rig.CooldownRemaining(s);
                    skillTexts[i].text = cd > 0
                        ? $"<color=#9A918A>{s.name}  {cd:0.0}s</color>"
                        : $"<color=#8CEB8C>•</color> {s.name}";
                }
            }
        }
    }
}
