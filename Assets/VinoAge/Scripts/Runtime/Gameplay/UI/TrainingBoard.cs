using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VinoAge.UI;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// World-space board in the training grounds: shows level/XP, lets the player pick a
    /// profession and a dev XP rate, and lists the profession's motion skills.
    /// Built by code (Build) — in the editor by the scene builder, or at runtime if empty.
    /// </summary>
    public class TrainingBoard : MonoBehaviour
    {
        [SerializeField] Sprite panelSprite, buttonSprite, button2Sprite, dividerSprite;
        [SerializeField] bool built;
        [SerializeField] TMP_Text levelText, xpText, descText;
        [SerializeField] RectTransform xpFill;
        [SerializeField] Button[] professionButtons = new Button[3];
        [SerializeField] Button[] rateButtons = new Button[3];
        [SerializeField] TMP_Text[] skillNames = new TMP_Text[3];
        [SerializeField] TMP_Text[] skillGestures = new TMP_Text[3];
        [SerializeField] Button resetButton;

        static readonly float[] Rates = { 1f, 10f, 100f };
        PlayerProgress progress;
        int cachedLevel = -1;
        long cachedXp = -1;
        ProfessionId cachedProf;
        float cachedRate = -1;

        public static Vector2 Size => new Vector2(900, 1100);

        void Awake()
        {
            if (!built) Build();
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                professionButtons[i].onClick.AddListener(() => progress?.SetProfession((ProfessionId)idx));
                rateButtons[i].onClick.AddListener(() => progress?.SetXpRate(Rates[idx]));
            }
            resetButton.onClick.AddListener(() => progress?.ResetProgress());
        }

        void Start()
        {
            progress = PlayerProgress.Instance;
            if (Camera.main != null) GetComponent<Canvas>().worldCamera = Camera.main;
        }

        void Update()
        {
            if (progress == null) return;
            if (progress.Level == cachedLevel && progress.Xp == cachedXp && progress.Profession == cachedProf &&
                Mathf.Approximately(progress.xpRate, cachedRate)) return;
            cachedLevel = progress.Level;
            cachedXp = progress.Xp;
            cachedProf = progress.Profession;
            cachedRate = progress.xpRate;
            Refresh();
        }

        void Refresh()
        {
            var def = ProfessionDatabase.Get(progress.Profession);
            levelText.text = $"Level {progress.Level}  <color=#B8946A>/ {LevelTable.MaxLevel}</color>   <size=80%>{def.name}</size>";
            xpFill.anchorMax = new Vector2(progress.XpFraction, 1f);
            xpText.text = progress.IsMaxLevel
                ? "MAX LEVEL"
                : $"{progress.Xp:N0} / {progress.XpToNext:N0} XP  ({progress.XpFraction * 100f:0.0}%)";
            descText.text = $"<color=#F5CC7A>{def.role}.</color> {def.description}";

            for (int i = 0; i < 3; i++)
            {
                bool sel = (int)progress.Profession == i;
                professionButtons[i].image.color = sel ? new Color(1f, 0.85f, 0.5f) : new Color(0.6f, 0.55f, 0.55f);
                bool rateSel = Mathf.Approximately(progress.xpRate, Rates[i]);
                rateButtons[i].image.color = rateSel ? new Color(1f, 0.85f, 0.5f) : new Color(0.6f, 0.55f, 0.55f);

                var s = def.skills[i];
                bool unlocked = progress.Level >= s.unlockLevel;
                string cost = s.mpCost > 0 ? $" · {s.mpCost:0} MP" : "";
                skillNames[i].text = unlocked
                    ? $"{s.name}  <size=70%><color=#B8946A>Lv {s.unlockLevel}{cost}</color></size>"
                    : $"<color=#6E6660>{s.name}  <size=70%>LOCKED until Lv {s.unlockLevel}</size></color>";
                skillGestures[i].text = unlocked ? s.gesture : $"<color=#6E6660>{s.gesture}</color>";
            }
        }

        // ------------------------------------------------------------------ construction
        public void Build()
        {
            var root = (RectTransform)transform;
            root.sizeDelta = Size;
            if (panelSprite != null && GetComponent<Image>() == null)
            {
                var bg = gameObject.AddComponent<Image>();
                bg.sprite = panelSprite;
                bg.type = Image.Type.Sliced;
            }

            UIFactory.Text("Title", root, new Vector2(0, 34), new Vector2(760, 60), "TRAINING GROUNDS", 50,
                UITheme.Gold, TextAlignmentOptions.Center, FontStyles.Bold);
            UIFactory.Image("Divider", root, new Vector2(0, 98), new Vector2(520, 24), dividerSprite);

            levelText = UIFactory.Text("Level", root, new Vector2(0, 128), new Vector2(780, 56), "Level 1", 44,
                UITheme.Text, TextAlignmentOptions.Center, FontStyles.Bold);

            var xpBg = UIFactory.Rect("XP Bar", root, new Vector2(0, 192), new Vector2(760, 38)).gameObject.AddComponent<Image>();
            xpBg.color = new Color(0, 0, 0, 0.7f);
            var fill = UIFactory.Stretch("Fill", xpBg.transform, 3).gameObject.AddComponent<Image>();
            fill.color = new Color(0.85f, 0.65f, 0.25f);
            xpFill = fill.rectTransform;
            xpFill.anchorMin = Vector2.zero;
            xpFill.anchorMax = new Vector2(0, 1);
            xpText = UIFactory.Text("XP Text", xpBg.transform, Vector2.zero, new Vector2(760, 38), "", 24, Color.white);

            Header(root, "PROFESSION", 250);
            for (int i = 0; i < 3; i++)
            {
                var def = ProfessionDatabase.All[i];
                professionButtons[i] = UIFactory.Button(def.name + " Button", root, new Vector2(-265 + i * 265, 288),
                    new Vector2(250, 72), buttonSprite, def.name, 28);
            }
            descText = UIFactory.Text("Description", root, new Vector2(0, 370), new Vector2(780, 72), "", 26, UITheme.Text);
            descText.textWrappingMode = TextWrappingModes.Normal;

            Header(root, "SKILLS  –  move your controllers", 456);
            for (int i = 0; i < 3; i++)
            {
                float y = 494 + i * 118;
                skillNames[i] = UIFactory.Text("Skill Name " + i, root, new Vector2(0, y), new Vector2(780, 40), "", 32,
                    UITheme.Gold, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                skillGestures[i] = UIFactory.Text("Skill Gesture " + i, root, new Vector2(0, y + 42), new Vector2(780, 64), "",
                    25, UITheme.Text, TextAlignmentOptions.TopLeft);
                skillGestures[i].textWrappingMode = TextWrappingModes.Normal;
            }

            UIFactory.Text("Rate Label", root, new Vector2(-280, 868), new Vector2(220, 60), "XP rate (dev)", 26,
                UITheme.GoldDim, TextAlignmentOptions.MidlineLeft);
            string[] rateLabels = { "x1", "x10", "x100" };
            for (int i = 0; i < 3; i++)
                rateButtons[i] = UIFactory.Button("Rate " + rateLabels[i], root, new Vector2(-60 + i * 160, 864),
                    new Vector2(140, 64), button2Sprite, rateLabels[i], 28);

            resetButton = UIFactory.Button("Reset Button", root, new Vector2(0, 950), new Vector2(320, 60), button2Sprite,
                "Reset to Level 1", 26);
            UIFactory.Text("Hint", root, new Vector2(0, 1030), new Vector2(800, 34),
                "Hit the cube monsters to gain XP  •  Desktop test: keys 1 / 2 / 3", 22, UITheme.GoldDim);
            built = true;
        }

        static void Header(Transform parent, string text, float y) =>
            UIFactory.Text(text, parent, new Vector2(0, y), new Vector2(780, 34), text, 24, UITheme.GoldDim,
                TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
    }
}
