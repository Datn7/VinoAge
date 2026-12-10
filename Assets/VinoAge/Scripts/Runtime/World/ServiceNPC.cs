using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VinoAge.Gameplay;
using VinoAge.UI;

namespace VinoAge.World
{
    public enum NpcRole { Merchant, Warehouse, Elder, Priestess, Trainer }

    /// <summary>
    /// Townsfolk who offer a service: walk up (3 m) and their menu opens beside them.
    /// Merchant (buy / sell), Warehouse Keeper (storage), Village Elder (quests),
    /// Priestess (blessings), Skill Trainer (spend SP on skill levels).
    /// </summary>
    public class ServiceNPC : MonoBehaviour
    {
        public float openDistance = 3f, closeDistance = 4.2f;

        public NpcRole Role { get; private set; }
        public string PersonName { get; private set; }
        public Settlement Home { get; private set; }

        WorldPopulator populator;
        Transform nameplate;
        MenuPanel menu;
        bool dismissed;

        static readonly string[] Names = { "Nino", "Dato", "Keti", "Sandro", "Tamta", "Luka", "Ana", "Gogi", "Salome", "Beka",
            "Mariam", "Vano", "Natia", "Temo", "Eka", "Zaza", "Lika", "Guram", "Sopo", "Archil" };

        public string RoleTitle() => RoleTitle(Role);

        public static string RoleTitle(NpcRole r) => r switch
        {
            NpcRole.Merchant => "Merchant",
            NpcRole.Warehouse => "Warehouse Keeper",
            NpcRole.Elder => "Village Elder",
            NpcRole.Priestess => "Priestess",
            _ => "Skill Trainer"
        };

        public void Init(WorldPopulator owner, Settlement home, NpcRole role)
        {
            populator = owner;
            Home = home;
            Role = role;
            PersonName = Names[Mathf.Abs(home.hash * 31 + (int)role * 7919) % Names.Length];
            var go = new GameObject("Nameplate");
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TextMeshPro>();
            nameplate = t.transform;
            nameplate.localPosition = new Vector3(0, 2.05f, 0);
            t.text = $"<b>{PersonName}</b>\n<size=70%><color=#B8946A>{RoleTitle(role)}</color></size>";
            t.fontSize = 1.5f;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(0.93f, 0.89f, 0.82f);
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(2.5f, 0.6f);
            t.outlineWidth = 0.15f;
            t.outlineColor = new Color32(0, 0, 0, 180);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var head = cam.transform.position;
            var flat = new Vector3(head.x - transform.position.x, 0, head.z - transform.position.z);
            float d = flat.magnitude;
            if (d > closeDistance) dismissed = false;
            if (menu == null && d < openDistance && !dismissed && !PlayerTeleport.Busy) OpenMenu(cam);
            else if (menu != null && d > closeDistance) CloseMenu();
            if (d < 8f && d > 0.1f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat / d), Time.deltaTime * 3f);
            if (nameplate != null) nameplate.rotation = cam.transform.rotation;
        }

        public void CloseMenu()
        {
            if (menu == null) return;
            if (PlayerInventory.Instance != null) PlayerInventory.Instance.Changed -= menu.Refresh;
            Destroy(menu.gameObject);
            menu = null;
        }

        void OnDestroy() => CloseMenu();

        public void OpenMenu(Camera cam)
        {
            menu = MenuPanel.Create($"{PersonName} ({RoleTitle(Role)})", new Vector2(860, 1000));
            var head = cam.transform.position;
            var toPlayer = head - transform.position;
            toPlayer.y = 0;
            toPlayer.Normalize();
            var side = Vector3.Cross(Vector3.up, toPlayer);
            var pos = transform.position + toPlayer * 1.2f + side * 0.5f + Vector3.up * 1.35f;
            menu.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head));
            if (PlayerInventory.Instance != null) PlayerInventory.Instance.Changed += menu.Refresh;
            menu.SetBuilder(Build);
        }

        // ------------------------------------------------------------------ menus
        PlayerInventory Inv => PlayerInventory.Instance;
        PlayerProgress Progress => PlayerProgress.Instance;
        const float L = -430 + 40;

        void Build(MenuPanel p)
        {
            if (Inv == null || Progress == null)
            {
                p.Title(PersonName, "…");
                return;
            }
            p.Title($"{RoleTitle(Role)} {PersonName}",
                $"{Home.displayName}   ·   <color=#F5CC7A>{Inv.Crowns:N0} Crowns</color>   ·   <color=#8CB8FF>{Inv.Sp:N0} SP</color>");
            switch (Role)
            {
                case NpcRole.Merchant: BuildMerchant(p); break;
                case NpcRole.Warehouse: BuildWarehouse(p); break;
                case NpcRole.Elder: BuildElder(p); break;
                case NpcRole.Priestess: BuildPriestess(p); break;
                default: BuildTrainer(p); break;
            }
            p.Button(0, p.Height - 82, 260, 56, "Farewell", () => { dismissed = true; CloseMenu(); }, true, 26);
        }

        void Row(MenuPanel p, float y, string label, string sub)
        {
            p.Label(L + 250, y, 500, 40, label, 25);
            if (!string.IsNullOrEmpty(sub)) p.Label(L + 250, y + 34, 500, 30, $"<size=85%><color=#B8946A>{sub}</color></size>", 21);
        }

        List<ItemDef> MerchantStock()
        {
            int g = ItemDatabase.GradeForLevel(Progress.Level);
            var kind = ItemDatabase.WeaponFor(Progress.Profession);
            var ids = new List<string> { ItemDatabase.HealingDraught, ItemDatabase.ManaDraught, ItemDatabase.ReturnScroll, ItemDatabase.ShotId(g) };
            if (g > 0) ids.Add(ItemDatabase.ShotId(g - 1));
            ids.Add(ItemDatabase.ArmorScrollId(g));
            ids.Add(ItemDatabase.WeaponScrollId(g));
            for (int gg = g; gg >= Mathf.Max(0, g - 1); gg--)
            {
                ids.Add(ItemDatabase.WeaponId(kind, gg));
                foreach (var s in new[] { EquipSlot.Helmet, EquipSlot.Chest, EquipSlot.Gloves, EquipSlot.Boots }) ids.Add(ItemDatabase.ArmorId(s, gg));
                ids.Add(ItemDatabase.JewelId(EquipSlot.Necklace, gg));
                ids.Add(ItemDatabase.JewelId(EquipSlot.Ring, gg));
            }
            return ids.ConvertAll(ItemDatabase.Get);
        }

        void BuildMerchant(MenuPanel p)
        {
            float y = p.Tabs(128, new[] { "Buy", "Sell" });
            if (p.Tab == 0)
            {
                p.List(y, MerchantStock(), 9, 74, (d, i, ry) =>
                {
                    Row(p, ry, ItemDatabase.Colored(d), $"{ItemDatabase.Stats(d, 0)}  ·  {d.price:N0} Cr");
                    bool afford = Inv.Crowns >= d.price;
                    if (d.Stackable)
                    {
                        int bulk = d.type == ItemType.Shot ? 100 : 10;
                        p.Button(210, ry + 6, 140, 56, "Buy", () => Inv.Buy(d, 1), afford, 24);
                        p.Button(350, ry + 6, 120, 56, $"×{bulk}", () => Inv.Buy(d, bulk), Inv.Crowns >= d.price * bulk, 24);
                    }
                    else p.Button(280, ry + 6, 200, 56, "Buy", () => Inv.Buy(d, 1), afford, 24);
                });
            }
            else
            {
                var items = new List<ItemStack>(Inv.Items);
                p.List(y, items, 9, 74, (s, i, ry) =>
                {
                    long price = PlayerInventory.SellPrice(s);
                    Row(p, ry, s.Label, $"{price:N0} Cr each");
                    p.Button(210, ry + 6, 140, 56, "Sell", () => Inv.Sell(s, 1), true, 24);
                    if (s.count > 1) p.Button(350, ry + 6, 120, 56, "All", () => Inv.Sell(s, s.count), true, 24);
                }, "Nothing to sell.");
            }
        }

        void BuildWarehouse(MenuPanel p)
        {
            float y = p.Tabs(128, new[] { "Deposit", "Withdraw" });
            var list = new List<ItemStack>(p.Tab == 0 ? Inv.Items : Inv.Warehouse);
            p.List(y, list, 9, 74, (s, i, ry) =>
            {
                Row(p, ry, s.Label, ItemDatabase.Stats(s.Def, s.enchant));
                if (p.Tab == 0) p.Button(280, ry + 6, 200, 56, "Store", () => Inv.Deposit(s), true, 24);
                else p.Button(280, ry + 6, 200, 56, "Take", () => Inv.Withdraw(s), true, 24);
            }, p.Tab == 0 ? "Your bag is empty." : "Nothing stored here. Storage is shared by every warehouse.");
        }

        void BuildElder(MenuPanel p)
        {
            float y = 140;
            var done = new List<QuestState>(Inv.Quests).FindAll(q => q.Done);
            foreach (var q in done)
            {
                Row(p, y, $"<color=#8CEB8C>Completed:</color> {q.title}", $"{q.xp:N0} XP · {q.crowns:N0} Cr · {q.sp:N0} SP");
                p.Button(280, y + 6, 200, 56, "Claim", () => Inv.Claim(q), true, 24);
                y += 78;
            }
            p.Label(0, y + 6, 780, 40, "<color=#F5CC7A>Work for brave hands</color>", 28, TextAlignmentOptions.Center);
            y += 52;
            var offers = populator.QuestsFor(Home, Progress.Level);
            p.List(y, offers, 6, 108, (q, i, ry) =>
            {
                p.Label(L + 250, ry, 500, 40, $"<b>{q.title}</b>", 25);
                p.Label(L + 250, ry + 34, 500, 30, $"<size=85%>Slay {q.need} {q.monsterType} (Lv {q.minLevel}+) at {q.ground}</size>", 21);
                p.Label(L + 250, ry + 64, 500, 30, $"<size=80%><color=#B8946A>{q.xp:N0} XP · {q.crowns:N0} Cr · {q.sp:N0} SP" +
                    (q.rewardItem != null ? $" · {ItemDatabase.Get(q.rewardItem)?.name} ×{q.rewardCount}" : "") + "</color></size>", 19);
                bool has = Inv.HasQuest(q.id);
                bool full = Inv.Quests.Count >= PlayerInventory.MaxQuests;
                p.Button(280, ry + 14, 200, 56, has ? "Accepted" : full ? "<size=80%>Quest log full</size>" : "Accept",
                    () => Inv.Accept(q), !has && !full, 24);
            }, "No one needs help right now.");
        }

        void BuildPriestess(MenuPanel p)
        {
            float y = 140;
            bool free = Progress.Level <= 40;
            long cost = free ? 0 : 250L * Progress.Level;
            p.Label(0, y, 780, 40, free ? "<i>The young are blessed freely, until level 40.</i>" : $"<i>An offering of {cost:N0} Crowns, child.</i>",
                24, TextAlignmentOptions.Center);
            y += 54;
            foreach (var b in PlayerBuffs.Blessings)
            {
                Row(p, y, $"<color=#{ColorUtility.ToHtmlStringRGB(b.color)}>{b.name}</color>", $"{b.effect} · 20 minutes");
                y += 70;
            }
            p.Button(0, y + 20, 520, 66, free ? "Receive all blessings" : $"Receive all blessings ({cost:N0} Cr)", () =>
            {
                if (!free && !Inv.SpendCrowns(cost)) { SystemLog.Add("<color=#FF7A6A>Not enough Crowns.</color>"); return; }
                foreach (var b in PlayerBuffs.Blessings) PlayerBuffs.Instance.Apply(b, 20f * 60f);
                SystemLog.Add("<color=#8CEB8C>You feel blessed.</color>");
                var rig = PlayerRig.Instance;
                if (rig != null)
                {
                    CombatFx.Ring(rig.FeetPosition + Vector3.up * 0.05f, new Color(0.6f, 0.9f, 1f), 1.8f, 0.8f);
                    CombatFx.Burst(rig.FeetPosition + Vector3.up, new Color(0.7f, 0.9f, 1f), 40, 2f, 0.06f, 1f, -0.4f);
                    CombatFx.Sound("levelup", rig.Head.position, 0.5f);
                }
            }, free || Inv.Crowns >= cost, 28);
        }

        void BuildTrainer(MenuPanel p)
        {
            float y = 150;
            var def = ProfessionDatabase.Get(Progress.Profession);
            p.Label(0, y, 780, 40, $"<i>Skills of the {def.name}. SP comes from every kill.</i>", 24, TextAlignmentOptions.Center);
            y += 60;
            for (int i = 0; i < def.skills.Length; i++)
            {
                var s = def.skills[i];
                int lv = Inv.SkillLevelOf(s.id);
                int next = lv + 1;
                Row(p, y, $"<b>{s.name}</b>  <color=#8CB8FF>Lv {lv}</color>",
                    next > PlayerInventory.MaxSkillLevel ? "Mastered"
                        : $"Next: power ×{PlayerInventory.SkillPowerAt(next):0.0#} · {PlayerInventory.SkillCost(s, next, i):N0} SP · needs Lv {PlayerInventory.SkillLevelRequirement(s, next)}");
                int idx = i;
                bool can = next <= PlayerInventory.MaxSkillLevel && Progress.Level >= PlayerInventory.SkillLevelRequirement(s, next)
                           && Inv.Sp >= PlayerInventory.SkillCost(s, next, i) && Progress.Level >= s.unlockLevel;
                p.Button(280, y + 6, 200, 56, "Train", () => Inv.UpgradeSkill(s, idx, out _), can, 24);
                y += 96;
            }
        }
    }
}
