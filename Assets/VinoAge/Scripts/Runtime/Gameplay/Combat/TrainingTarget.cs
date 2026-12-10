using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VinoAge.UI;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// A farmable target (dummy / golem / ...). Takes damage, gives XP on death, respawns.
    /// Expects its geometry + colliders under a child named "Visual".
    /// </summary>
    public class TrainingTarget : MonoBehaviour
    {
        public static readonly List<TrainingTarget> All = new List<TrainingTarget>();

        public string displayName = "Training Dummy";
        [Range(1, 95)] public int level = 1;
        public float hpMultiplier = 1f;
        public float xpMultiplier = 1f;
        public float respawnSeconds = 4f;
        [Tooltip("Height of the name/HP label above the root.")]
        public float labelHeight = 2.2f;
        public Color hitColor = new Color(1f, 0.85f, 0.5f);

        /// <summary>Hit for this much (after rounding).</summary>
        public event Action<float> Damaged;
        public event Action Died;
        /// <summary>Raised right before the target reappears (move it home here).</summary>
        public event Action Respawning;

        public bool IsAlive => !dead;
        public float MaxHp { get; private set; }
        public float Hp { get; private set; }
        public Vector3 AimPoint => transform.position + Vector3.up * (labelHeight * 0.55f);

        Transform visual;
        RectTransform hpFill;
        Transform label;
        TMP_Text nameText;
        bool dead;
        Vector3 visualBaseScale;
        Coroutine punch;

        void Awake()
        {
            visual = transform.Find("Visual");
            if (visual == null) visual = transform;
            visualBaseScale = visual.localScale;
            MaxHp = LevelTable.MonsterHp(level) * hpMultiplier;
            Hp = MaxHp;
            BuildLabel();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void LateUpdate()
        {
            if (label != null && label.gameObject.activeSelf) CombatFx.FaceCamera(label, yawOnly: true);
        }

        public void TakeDamage(float amount, Vector3 point, bool crit = false)
        {
            if (dead || amount <= 0) return;
            amount = Mathf.Round(amount);
            Hp = Mathf.Max(0, Hp - amount);
            UpdateBar();

            CombatFx.Text(crit ? amount + "!" : amount.ToString(), point + Vector3.up * 0.1f,
                crit ? new Color(1f, 0.55f, 0.2f) : Color.white, crit ? 80 : 56, 0.9f, 0.45f);
            CombatFx.Burst(point, hitColor, crit ? 26 : 12, crit ? 4f : 2.5f, 0.08f, 0.4f);
            CombatFx.Sound(crit ? "crit" : "hit", point, 0.8f);

            if (punch != null) StopCoroutine(punch);
            punch = StartCoroutine(Punch());

            Damaged?.Invoke(amount);
            if (Hp <= 0) Die();
        }

        /// <summary>Set up a spawned monster (call right after AddComponent).</summary>
        public void Configure(string name, int lvl, float hpMult, float xpMult, float labelAt, Color hit, bool hostile)
        {
            displayName = name;
            level = Mathf.Clamp(lvl, LevelTable.MinLevel, LevelTable.MaxLevel);
            hpMultiplier = hpMult;
            xpMultiplier = xpMult;
            labelHeight = labelAt;
            hitColor = hit;
            MaxHp = LevelTable.MonsterHp(level) * hpMultiplier;
            Hp = MaxHp;
            if (label != null) Destroy(label.gameObject);
            BuildLabel();
            // aggressive monsters wear a red name, like in classic MMOs
            if (hostile) nameText.text = $"<color=#F5CC7A>Lv {level}</color>  <color=#FF7A6A>{displayName}</color>";
        }

        public void HealFull()
        {
            if (dead) return;
            Hp = MaxHp;
            UpdateBar();
        }

        void Die()
        {
            dead = true;
            Died?.Invoke();
            var progress = PlayerProgress.Instance;
            if (progress != null)
            {
                long xp = (long)(LevelTable.MonsterXp(level) * xpMultiplier *
                                 LevelTable.LevelDifferenceModifier(progress.Level, level));
                if (!progress.IsMaxLevel)
                    CombatFx.Text($"+{(long)(xp * progress.xpRate):N0} XP", AimPoint + Vector3.up * 0.4f,
                        UITheme.Gold, 64, 1.6f, 0.8f);
                progress.AddXp(xp);
            }
            CombatFx.Burst(AimPoint, hitColor, 45, 5f, 0.16f, 0.9f, 1f);
            CombatFx.Ring(transform.position + Vector3.up * 0.05f, hitColor, 1.5f, 0.5f);
            CombatFx.Sound("death", AimPoint);
            visual.gameObject.SetActive(false);
            label.gameObject.SetActive(false);
            StartCoroutine(Respawn());
        }

        IEnumerator Respawn()
        {
            yield return new WaitForSeconds(respawnSeconds);
            Respawning?.Invoke();
            Hp = MaxHp;
            UpdateBar();
            dead = false;
            visual.gameObject.SetActive(true);
            label.gameObject.SetActive(true);
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                visual.localScale = visualBaseScale * Mathf.SmoothStep(0.1f, 1f, t / 0.35f);
                yield return null;
            }
            visual.localScale = visualBaseScale;
        }

        IEnumerator Punch()
        {
            var basePos = Vector3.zero;
            for (float t = 0; t < 0.18f; t += Time.deltaTime)
            {
                float k = 1f - t / 0.18f;
                visual.localScale = Vector3.Scale(visualBaseScale, new Vector3(1 + 0.08f * k, 1 - 0.06f * k, 1 + 0.08f * k));
                visual.localPosition = basePos + UnityEngine.Random.insideUnitSphere * 0.03f * k;
                yield return null;
            }
            visual.localScale = visualBaseScale;
            visual.localPosition = basePos;
            punch = null;
        }

        // ------------------------------------------------------------------ label
        void BuildLabel()
        {
            var go = new GameObject("Label", typeof(RectTransform));
            go.layer = 5;
            label = go.transform;
            label.SetParent(transform, false);
            label.localPosition = Vector3.up * labelHeight;
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)label;
            rt.sizeDelta = new Vector2(420, 90);
            rt.localScale = Vector3.one * 0.003f / Mathf.Max(0.01f, transform.lossyScale.x);

            nameText = UIFactory.Text("Name", rt, new Vector2(0, 0), new Vector2(420, 46),
                $"<color=#F5CC7A>Lv {level}</color>  {displayName}", 34, UITheme.Text, TextAlignmentOptions.Center,
                FontStyles.Bold);
            nameText.outlineWidth = 0.2f;
            nameText.outlineColor = new Color32(0, 0, 0, 255);

            var bg = UIFactory.Rect("HP Bg", rt, new Vector2(0, 52), new Vector2(360, 22)).gameObject
                .AddComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.05f, 0.02f, 0.03f, 0.85f);
            var fill = UIFactory.Stretch("HP Fill", bg.transform, 3).gameObject.AddComponent<UnityEngine.UI.Image>();
            fill.color = new Color(0.85f, 0.15f, 0.2f);
            hpFill = fill.rectTransform;
            hpFill.anchorMin = Vector2.zero;
            UpdateBar();
        }

        void UpdateBar()
        {
            if (hpFill == null) return;
            hpFill.anchorMax = new Vector2(Mathf.Clamp01(Hp / MaxHp), 1f);
        }
    }
}
