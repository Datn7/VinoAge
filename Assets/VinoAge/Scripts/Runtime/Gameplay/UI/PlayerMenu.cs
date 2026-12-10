using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VinoAge.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VinoAge.Gameplay
{
    /// <summary>
    /// The character menu (bag, gear, stats, skills, quests, log) plus quick buttons:
    ///   Y / left menu button / Tab / I  → open/close the menu
    ///   X / H → Healing Draught      A / J → Mana Draught      B / Z → sit / stand
    /// The menu opens in front of you and stays in the world; walk away and it closes.
    /// </summary>
    public class PlayerMenu : MonoBehaviour
    {
        public Sprite panelSprite, buttonSprite, altButtonSprite;
        public float distance = 0.8f;

        public static PlayerMenu Instance { get; private set; }

        static readonly string[] TabNames = { "Bag", "Gear", "Stats", "Skills", "Quests", "Log" };
        MenuPanel panel;
        Vector3 openedAt;
        ItemStack enchantScroll;

        PlayerInventory Inv => PlayerInventory.Instance;
        PlayerProgress Progress => PlayerProgress.Instance;
        PlayerRig Rig => PlayerRig.Instance;
        public bool IsOpen => panel != null;

        void Awake()
        {
            Instance = this;
            if (panelSprite != null) MenuPanel.DefaultPanel = panelSprite;
            if (buttonSprite != null) MenuPanel.DefaultButton = buttonSprite;
            if (altButtonSprite != null) MenuPanel.DefaultButtonAlt = altButtonSprite;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Update()
        {
            var rig = Rig;
            if (rig == null || rig.Left == null || Inv == null) return;
            bool toggle = rig.Left.SecondaryDown || rig.Left.MenuDown;
            bool hp = rig.Left.PrimaryDown, mp = rig.Right.PrimaryDown, sit = rig.Right.SecondaryDown;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                toggle |= kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame;
                hp |= kb.hKey.wasPressedThisFrame;
                mp |= kb.jKey.wasPressedThisFrame;
                sit |= kb.zKey.wasPressedThisFrame;
            }
#endif
            if (toggle) { if (IsOpen) Close(); else Open(); }
            if (hp) Inv.UseById(ItemDatabase.HealingDraught);
            if (mp) Inv.UseById(ItemDatabase.ManaDraught);
            if (sit && Progress != null) Progress.SetSitting(!Progress.IsSitting);

            if (IsOpen)
            {
                var d = rig.FeetPosition - openedAt;
                d.y = 0;
                if (d.magnitude > 2.5f) Close();
            }
        }

        public void Open(int tab = -1)
        {
            if (Rig == null) return;
            if (panel == null)
            {
                panel = MenuPanel.Create("Character Menu", new Vector2(900, 1020), 0.0008f);
                panel.PlaceBefore(Rig.Head, distance, 0.12f);
                openedAt = Rig.FeetPosition;
                if (Inv != null) Inv.Changed += panel.Refresh;
            }
            if (tab >= 0) { panel.Tab = tab; panel.Page = 0; }
            enchantScroll = null;
            panel.SetBuilder(Build);
        }

        public void Close()
        {
            if (panel == null) return;
            if (Inv != null) Inv.Changed -= panel.Refresh;
            Destroy(panel.gameObject);
            panel = null;
        }

        // ------------------------------------------------------------------ content
        void Build(MenuPanel p)
        {
            var prog = Progress;
            var def = ProfessionDatabase.Get(prog.Profession);
            p.Title($"Lv {prog.Level} {def.name}",
                $"<color=#F5CC7A>{Inv.Crowns:N0} Crowns</color>   ·   <color=#8CB8FF>{Inv.Sp:N0} SP</color>   ·   XP {prog.XpFraction * 100f:0.0}%");
            float y = p.Tabs(128, TabNames);
            switch (p.Tab)
            {
                case 0: if (enchantScroll != null) BuildEnchant(p, y); else BuildBag(p, y); break;
                case 1: BuildGear(p, y); break;
                case 2: BuildStats(p, y); break;
                case 3: BuildSkills(p, y); break;
                case 4: BuildQuests(p, y); break;
                default: BuildLog(p, y); break;
            }
            p.Button(0, p.Height - 82, 260, 56, "Close", Close, true, 26);
        }

        const float L = -450 + 40; // left edge of content

        void BuildBag(MenuPanel p, float y)
        {
            var items = new List<ItemStack>(Inv.Items);
            items.Sort((a, b) => a.Def.type != b.Def.type ? a.Def.type.CompareTo(b.Def.type) : b.Def.grade.CompareTo(a.Def.grade));
            p.List(y, items, 9, 74, (s, i, ry) =>
            {
                var d = s.Def;
                p.Label(L + 290, ry, 580, 40, s.Label, 26);
                p.Label(L + 290, ry + 34, 580, 30, $"<size=85%><color=#B8946A>{ItemDatabase.Stats(d, s.enchant)}</color></size>", 22);
                if (d.Equippable)
                {
                    bool ok = Inv.CanEquip(d, out var why);
                    p.Button(330, ry + 6, 160, 56, ok ? "Equip" : $"<size=70%>{why}</size>", () => Inv.Equip(s), ok);
                }
                else if (d.type == ItemType.Potion || d.id == ItemDatabase.ReturnScroll)
                    p.Button(330, ry + 6, 160, 56, "Use", () => { Inv.Use(s); if (d.id == ItemDatabase.ReturnScroll) Close(); });
                else if (d.type == ItemType.Scroll)
                    p.Button(330, ry + 6, 160, 56, "Read", () => { enchantScroll = s; p.Page = 0; });
                else if (d.type == ItemType.Shot)
                    p.Label(330, ry + 6, 160, 56, Inv.WeaponGrade == d.grade ? "<color=#8CEB8C>in use</color>" : "<color=#9A918A>other grade</color>",
                        22, TextAlignmentOptions.Center);
            }, "Your bag is empty.");
        }

        void BuildEnchant(MenuPanel p, float y)
        {
            var scroll = enchantScroll;
            if (scroll == null || scroll.count <= 0 || !new List<ItemStack>(Inv.Items).Contains(scroll)) { enchantScroll = null; BuildBag(p, y); return; }
            p.Label(0, y, 820, 40, $"Read {ItemDatabase.Colored(scroll.Def)} <color=#B8946A>×{scroll.count}</color> on:", 28,
                TextAlignmentOptions.Center);
            p.Label(0, y + 40, 820, 32, $"<size=85%>Safe up to +{PlayerInventory.SafeEnchant}. Beyond that a failure shatters the item.</size>",
                22, TextAlignmentOptions.Center, new Color(1f, 0.6f, 0.5f));
            var targets = Inv.EnchantTargets(scroll.Def);
            p.List(y + 84, targets, 7, 74, (s, i, ry) =>
            {
                float chance = PlayerInventory.EnchantChance(s.enchant);
                p.Label(L + 290, ry, 580, 40, s.Label, 26);
                p.Label(L + 290, ry + 34, 580, 30,
                    $"<size=85%><color=#B8946A>{ItemDatabase.Stats(s.Def, s.enchant)} → +{s.enchant + 1}  ·  {chance * 100f:0}% success</color></size>", 22);
                p.Button(330, ry + 6, 160, 56, chance >= 1f ? "Enchant" : "<color=#FFB08A>Risk it</color>", () => Inv.Enchant(scroll, s));
            }, $"Nothing of {ItemDatabase.GradeNames[scroll.Def.grade]} grade to enchant.");
            p.Button(0, p.Height - 150, 260, 56, "Back", () => enchantScroll = null, true, 26, alt: true);
        }

        static readonly string[] SlotNames = { "Weapon", "Helmet", "Chest", "Gloves", "Boots", "Necklace", "Ring" };

        void BuildGear(MenuPanel p, float y)
        {
            for (int i = 0; i < PlayerInventory.SlotCount; i++)
            {
                var slot = (EquipSlot)i;
                var s = Inv.Equipped(slot);
                float ry = y + i * 78;
                p.Label(L + 80, ry, 160, 60, $"<color=#B8946A>{SlotNames[i]}</color>", 24);
                p.Label(L + 420, ry - 4, 520, 40, s != null ? s.Label : "<color=#6E6660>— empty —</color>", 26);
                if (s != null)
                {
                    p.Label(L + 420, ry + 30, 520, 30, $"<size=85%><color=#B8946A>{ItemDatabase.Stats(s.Def, s.enchant)}</color></size>", 22);
                    p.Button(340, ry + 4, 140, 54, "Remove", () => Inv.Unequip(slot), true, 22, alt: true);
                }
            }
            p.Label(0, y + 7 * 78 + 10, 820, 40,
                $"Atk <b>{Progress.Damage:0}</b>   ·   Def <b>{Progress.Defense:0}</b>   ·   Crit <b>{Inv.CritChance:0.#}%</b>   ·   HP <b>{Progress.MaxHp:0}</b>",
                26, TextAlignmentOptions.Center, UITheme.Gold);
        }

        void BuildStats(MenuPanel p, float y)
        {
            var prog = Progress;
            var lines = new List<string>
            {
                $"HP {prog.Hp:0} / {prog.MaxHp:0}        MP {prog.Mp:0} / {prog.MaxMp:0}",
                $"Attack {prog.Damage:0}  ·  Defense {prog.Defense:0}  ·  Critical {Inv.CritChance:0.#}%",
                $"Weapon grade: {(Inv.WeaponGrade >= 0 ? ItemDatabase.GradeNames[Inv.WeaponGrade] : "none")}  ·  Wine Spirits: {(Inv.WeaponGrade >= 0 ? Inv.CountOf(ItemDatabase.ShotId(Inv.WeaponGrade)) : 0):N0}",
                $"XP {prog.Xp:N0} / {prog.XpToNext:N0}    SP {Inv.Sp:N0}",
                prog.IsSitting ? "<color=#8CEB8C>Resting: triple regeneration</color>" : "",
            };
            for (int i = 0; i < lines.Count; i++) p.Label(0, y + i * 44, 820, 42, lines[i], 26, TextAlignmentOptions.Center);
            float by = y + lines.Count * 44 + 10;
            p.Button(-200, by, 360, 60, prog.IsSitting ? "Stand up" : "Sit & rest", () => prog.SetSitting(!prog.IsSitting));
            p.Button(200, by, 360, 60, Inv.AutoShots ? "Wine Spirits: <color=#8CEB8C>ON</color>" : "Wine Spirits: <color=#FF7A6A>OFF</color>",
                () => Inv.AutoShots = !Inv.AutoShots);
            by += 84;
            p.Label(0, by, 820, 40, "<color=#F5CC7A>Blessings</color>", 28, TextAlignmentOptions.Center);
            var buffs = PlayerBuffs.Instance != null ? PlayerBuffs.Instance.All : null;
            if (buffs == null || buffs.Count == 0)
                p.Label(0, by + 44, 820, 36, "<i>None. Visit a Priestess in a town or monastery.</i>", 24, TextAlignmentOptions.Center, UITheme.GoldDim);
            else
                for (int i = 0; i < buffs.Count; i++)
                {
                    var a = buffs[i];
                    p.Label(0, by + 44 + i * 36, 820, 36,
                        $"<color=#{ColorUtility.ToHtmlStringRGB(a.def.color)}>{a.def.name}</color>  {a.def.effect}  ·  {a.Remaining / 60f:0}:{a.Remaining % 60f:00}",
                        24, TextAlignmentOptions.Center);
                }
            p.Label(0, p.Height - 140, 820, 36, "<size=85%><color=#9A918A>X / H: Healing Draught   A / J: Mana Draught   B / Z: sit</color></size>",
                22, TextAlignmentOptions.Center);
        }

        void BuildSkills(MenuPanel p, float y)
        {
            var def = ProfessionDatabase.Get(Progress.Profession);
            for (int i = 0; i < def.skills.Length; i++)
            {
                var s = def.skills[i];
                int lv = Inv.SkillLevelOf(s.id);
                float ry = y + i * 150;
                bool unlocked = Progress.Level >= s.unlockLevel;
                p.Label(L + 410, ry, 820, 44, unlocked
                    ? $"<b>{s.name}</b>  <color=#8CB8FF>Lv {lv}</color>  <color=#B8946A>power ×{PlayerInventory.SkillPowerAt(lv):0.0#}</color>"
                    : $"<color=#6E6660><b>{s.name}</b>  (unlocks at level {s.unlockLevel})</color>", 28);
                p.Label(L + 410, ry + 42, 820, 34, $"<size=85%>{s.gesture}</size>", 22);
                p.Label(L + 410, ry + 76, 820, 34, $"<size=85%><color=#9A918A>MP {s.mpCost:0} · cooldown {s.cooldown:0.#}s · damage ×{s.damageMultiplier:0.0#}</color></size>", 22);
            }
            p.Label(0, y + 3 * 150, 820, 40, "<i>Spend SP at a Skill Trainer to raise skill levels.</i>", 24, TextAlignmentOptions.Center, UITheme.GoldDim);
        }

        void BuildQuests(MenuPanel p, float y)
        {
            var quests = new List<QuestState>(Inv.Quests);
            p.List(y, quests, 6, 110, (q, i, ry) =>
            {
                p.Label(L + 300, ry, 600, 40, (q.Done ? "<color=#8CEB8C>[Done]</color> " : "") + $"<b>{q.title}</b>", 26);
                p.Label(L + 300, ry + 36, 600, 32, $"<size=85%>Slay {q.monsterType} (Lv {q.minLevel}+) · {q.ground}: <b>{q.have}/{q.need}</b></size>", 22);
                p.Label(L + 300, ry + 66, 600, 30, $"<size=80%><color=#B8946A>Reward: {q.xp:N0} XP · {q.crowns:N0} Crowns · {q.sp:N0} SP</color></size>", 20);
                p.Button(340, ry + 14, 140, 54, q.Done ? "<size=80%>Report to Elder</size>" : "Abandon", q.Done ? (System.Action)null : () => Inv.Abandon(q),
                    !q.Done, 22, alt: true);
            }, $"No quests. Village Elders hand them out (up to {PlayerInventory.MaxQuests}).");
        }

        void BuildLog(MenuPanel p, float y)
        {
            var log = SystemLog.Entries;
            int n = Mathf.Min(16, log.Count);
            for (int i = 0; i < n; i++)
                p.Label(0, y + i * 44, 820, 42, log[log.Count - 1 - i].text, 22, TextAlignmentOptions.MidlineLeft);
            if (n == 0) p.Label(0, y, 820, 42, "<i>Nothing yet.</i>", 24, TextAlignmentOptions.Center, UITheme.GoldDim);
        }
    }
}
