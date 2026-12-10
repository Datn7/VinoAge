using System;
using System.Collections.Generic;
using UnityEngine;
using VinoAge.Auth;

namespace VinoAge.Gameplay
{
    [Serializable]
    public class ItemStack
    {
        public string id;
        public int count = 1;
        public int enchant;
        public ItemDef Def => ItemDatabase.Get(id);
        public string Label
        {
            get
            {
                var d = Def;
                if (d == null) return id;
                var name = (enchant > 0 ? $"+{enchant} " : "") + ItemDatabase.Colored(d);
                return count > 1 ? $"{name} <color=#B8946A>×{count}</color>" : name;
            }
        }
    }

    [Serializable]
    public class QuestState
    {
        public string id, title, monsterType, ground, giver;
        public int minLevel, need, have;
        public long xp, crowns, sp;
        public string rewardItem;
        public int rewardCount;
        public bool Done => have >= need;
    }

    [Serializable]
    public class SkillLevel { public string id; public int level = 1; }

    /// <summary>
    /// Everything the player owns and has learnt beyond level/XP: crowns, SP, bag, equipment,
    /// warehouse, skill levels, quests and the Wine Spirit (damage shot) toggle. Also computes
    /// gear stats and applies per-hit bonuses (shots, crits, skill levels). Saved per account.
    /// </summary>
    public class PlayerInventory : MonoBehaviour
    {
        public static PlayerInventory Instance { get; private set; }

        public const int SlotCount = 7;
        public const int MaxQuests = 5;
        public const int MaxSkillLevel = 10;
        public const int SafeEnchant = 3, MaxEnchant = 16;
        public const float ShotMultiplier = 1.8f;

        [Serializable]
        class SaveData
        {
            public bool initialized;
            public long crowns, sp;
            public List<ItemStack> items = new List<ItemStack>();
            public List<ItemStack> equipped = new List<ItemStack>();
            public List<ItemStack> warehouse = new List<ItemStack>();
            public List<SkillLevel> skills = new List<SkillLevel>();
            public List<QuestState> quests = new List<QuestState>();
            public bool autoShots = true;
        }

        SaveData data = new SaveData();
        float hpPotionReady, mpPotionReady, lastShot = -10f;
        bool dirty;

        public long Crowns => data.crowns;
        public long Sp => data.sp;
        public bool AutoShots { get => data.autoShots; set { data.autoShots = value; MarkDirty(); } }
        public IReadOnlyList<ItemStack> Items => data.items;
        public IReadOnlyList<ItemStack> Warehouse => data.warehouse;
        public IReadOnlyList<QuestState> Quests => data.quests;
        public float HpPotionCooldown => Mathf.Max(0, hpPotionReady - Time.time);
        public float MpPotionCooldown => Mathf.Max(0, mpPotionReady - Time.time);

        public event Action Changed;
        /// <summary>Scroll of Return used: the world sends the player to the nearest settlement.</summary>
        public static event Action ReturnRequested;

        PlayerProgress Progress => PlayerProgress.Instance;
        string SaveKey => "vinoage.inventory." + (GameSession.IsLoggedIn ? GameSession.Username.ToLowerInvariant() : "local");

        void Awake()
        {
            Instance = this;
            Load();
            while (data.equipped.Count < SlotCount) data.equipped.Add(new ItemStack { id = "", count = 0 });
        }

        void Start()
        {
            if (!data.initialized) GiveStarterKit();
            if (Progress != null)
            {
                Progress.XpGained += OnXp;
                Progress.ProfessionChanged += _ => Changed?.Invoke();
            }
        }

        void OnEnable()
        {
            TrainingTarget.PlayerDamageModifier = ModifyOutgoing;
            TrainingTarget.AnyDied += OnMonsterDied;
        }

        void OnDisable()
        {
            if (TrainingTarget.PlayerDamageModifier == ModifyOutgoing) TrainingTarget.PlayerDamageModifier = null;
            TrainingTarget.AnyDied -= OnMonsterDied;
            Save();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }
        void OnApplicationPause(bool pause) { if (pause) Save(); }

        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;
            Save();
            Changed?.Invoke();
        }

        void MarkDirty() => dirty = true;

        void GiveStarterKit()
        {
            data.initialized = true;
            var kind = ItemDatabase.WeaponFor(Progress != null ? Progress.Profession : ProfessionId.Vinewarden);
            Add(ItemDatabase.WeaponId(kind, 0), 1, log: false);
            Equip(data.items[data.items.Count - 1]);
            Add(ItemDatabase.ArmorId(EquipSlot.Chest, 0), 1, log: false);
            Equip(data.items[data.items.Count - 1]);
            Add(ItemDatabase.HealingDraught, 10, log: false);
            Add(ItemDatabase.ManaDraught, 5, log: false);
            Add(ItemDatabase.ShotId(0), 300, log: false);
            Add(ItemDatabase.ReturnScroll, 2, log: false);
            data.crowns = 500;
            SystemLog.Add("<color=#F5CC7A>Welcome to VinoAge.</color> Starter gear equipped; open the menu (Y / Tab) to see your bag.");
            MarkDirty();
        }

        // ------------------------------------------------------------------ stats
        public ItemStack Equipped(EquipSlot slot)
        {
            var s = data.equipped[(int)slot];
            return string.IsNullOrEmpty(s.id) ? null : s;
        }

        public ItemDef WeaponDef => Equipped(EquipSlot.Weapon)?.Def;

        /// <summary>Weapon attack (full if it suits the profession, half otherwise).</summary>
        public float WeaponAttack
        {
            get
            {
                var w = Equipped(EquipSlot.Weapon);
                var d = w?.Def;
                if (d == null) return 0f;
                float atk = d.attack * ItemDatabase.EnchantFactor(d, w.enchant);
                return Progress != null && d.weapon != ItemDatabase.WeaponFor(Progress.Profession) ? atk * 0.5f : atk;
            }
        }

        float Sum(Func<ItemDef, float> f)
        {
            float t = 0;
            foreach (var s in data.equipped)
            {
                var d = s.Def;
                if (d != null) t += f(d) * ItemDatabase.EnchantFactor(d, s.enchant);
            }
            return t;
        }

        public float Defense => Sum(d => d.defense);
        public float BonusHp => Sum(d => d.hp);
        public float CritChance => 5f + Sum(d => d.crit) + (PlayerBuffs.Instance != null ? PlayerBuffs.Instance.Crit : 0f);
        public int WeaponGrade => WeaponDef != null ? WeaponDef.grade : -1;

        /// <summary>Per-hit bonuses on everything the player damages: skill level, Wine Spirit, extra crits.</summary>
        (float, bool) ModifyOutgoing(float amount, bool crit)
        {
            amount *= SkillPower();
            if (TryShot()) amount *= ShotMultiplier;
            if (!crit && UnityEngine.Random.value * 100f < CritChance)
            {
                crit = true;
                amount *= 1.6f;
            }
            return (amount, crit);
        }

        bool TryShot()
        {
            // one shot covers every hit of the same blow / spell (AoE)
            if (Time.time - lastShot < 0.25f) return true;
            if (!data.autoShots || WeaponGrade < 0) return false;
            var shot = Find(ItemDatabase.ShotId(WeaponGrade));
            if (shot == null) return false;
            RemoveCount(shot, 1);
            lastShot = Time.time;
            var rig = PlayerRig.Instance;
            if (rig != null) CombatFx.Burst(rig.Right.Position, new Color(1f, 0.75f, 0.3f), 10, 1.5f, 0.05f, 0.3f);
            if (shot.count == 0) SystemLog.Add("<color=#FF9A80>Out of Wine Spirits for your weapon grade.</color>");
            return true;
        }

        // ------------------------------------------------------------------ items
        public ItemStack Find(string id) => data.items.Find(s => s.id == id && s.count > 0);
        public int CountOf(string id)
        {
            int n = 0;
            foreach (var s in data.items) if (s.id == id) n += s.count;
            return n;
        }

        public void Add(string id, int count = 1, int enchant = 0, bool log = true)
        {
            if (id == ItemDatabase.Crowns) { AddCrowns(count, log); return; }
            var d = ItemDatabase.Get(id);
            if (d == null || count <= 0) return;
            if (d.Stackable)
            {
                var s = Find(id) ?? data.items.Find(x => x.id == id);
                if (s == null) data.items.Add(new ItemStack { id = id, count = count });
                else s.count += count;
            }
            else
                for (int i = 0; i < count; i++) data.items.Add(new ItemStack { id = id, count = 1, enchant = enchant });
            if (log) SystemLog.Add(count > 1 ? $"You obtained {ItemDatabase.Colored(d)} ×{count}." : $"You obtained {ItemDatabase.Colored(d)}.");
            MarkDirty();
        }

        public void AddCrowns(long amount, bool log = true)
        {
            if (amount <= 0) return;
            data.crowns += amount;
            if (log) SystemLog.Add($"You obtained <color=#F5CC7A>{amount:N0} Crowns</color>.");
            MarkDirty();
        }

        public bool SpendCrowns(long amount)
        {
            if (amount < 0 || data.crowns < amount) return false;
            data.crowns -= amount;
            MarkDirty();
            return true;
        }

        public void RemoveCount(ItemStack s, int count)
        {
            s.count -= count;
            if (s.count <= 0) data.items.Remove(s);
            MarkDirty();
        }

        public bool CanEquip(ItemDef d, out string why)
        {
            why = null;
            if (d == null || !d.Equippable) { why = "Cannot be equipped"; return false; }
            int need = ItemDatabase.GradeLevel[d.grade];
            if (Progress != null && Progress.Level < need) { why = $"Requires level {need}"; return false; }
            return true;
        }

        public bool Equip(ItemStack s)
        {
            var d = s?.Def;
            if (!CanEquip(d, out var why)) { SystemLog.Add($"<color=#FF7A6A>{why}.</color>"); return false; }
            Unequip(d.slot, log: false);
            data.items.Remove(s);
            data.equipped[(int)d.slot] = s;
            SystemLog.Add($"Equipped {s.Label}.");
            if (d.type == ItemType.Weapon && Progress != null && d.weapon != ItemDatabase.WeaponFor(Progress.Profession))
                SystemLog.Add("<color=#FF9A80>Not your profession's weapon: half attack.</color>");
            MarkDirty();
            return true;
        }

        public void Unequip(EquipSlot slot, bool log = true)
        {
            var s = Equipped(slot);
            if (s == null) return;
            data.items.Add(s);
            data.equipped[(int)slot] = new ItemStack { id = "", count = 0 };
            if (log) SystemLog.Add($"Unequipped {s.Label}.");
            MarkDirty();
        }

        /// <summary>Use a potion / Scroll of Return. Enchant scrolls go through <see cref="Enchant"/>.</summary>
        public bool Use(ItemStack s)
        {
            var d = s?.Def;
            var p = Progress;
            if (d == null || p == null || p.IsDead) return false;
            if (d.id == ItemDatabase.HealingDraught)
            {
                if (HpPotionCooldown > 0) return false;
                hpPotionReady = Time.time + 10f;
                p.Heal(p.MaxHp * 0.35f);
                CombatFx.Sound("levelup", PlayerRig.Instance != null ? PlayerRig.Instance.Head.position : transform.position, 0.3f);
            }
            else if (d.id == ItemDatabase.ManaDraught)
            {
                if (MpPotionCooldown > 0) return false;
                mpPotionReady = Time.time + 10f;
                p.RestoreMp(p.MaxMp * 0.3f);
            }
            else if (d.id == ItemDatabase.ReturnScroll)
            {
                if (ReturnRequested == null) { SystemLog.Add("Nowhere to return to here."); return false; }
                ReturnRequested.Invoke();
            }
            else return false;
            SystemLog.Add($"Used {ItemDatabase.Colored(d)}.");
            RemoveCount(s, 1);
            return true;
        }

        public bool UseById(string id)
        {
            var s = Find(id);
            if (s == null)
            {
                SystemLog.Add($"<color=#FF9A80>No {ItemDatabase.Get(id)?.name ?? id} left.</color>");
                return false;
            }
            return Use(s);
        }

        /// <summary>Every enchantable item (bag + equipped) a scroll can be read on.</summary>
        public List<ItemStack> EnchantTargets(ItemDef scroll)
        {
            var list = new List<ItemStack>();
            bool weaponScroll = scroll.id.StartsWith("e_weapon");
            void Consider(ItemStack s)
            {
                var d = s?.Def;
                if (d == null || !d.Enchantable || d.grade != scroll.grade || s.enchant >= MaxEnchant) return;
                if (weaponScroll != (d.type == ItemType.Weapon)) return;
                list.Add(s);
            }
            foreach (var s in data.equipped) if (!string.IsNullOrEmpty(s.id)) Consider(s);
            foreach (var s in data.items) Consider(s);
            return list;
        }

        public static float EnchantChance(int current) => current < SafeEnchant ? 1f : Mathf.Max(0.2f, 0.66f - (current - SafeEnchant) * 0.03f);

        /// <summary>Reads an enchant scroll on an item. Above the safe level a failure shatters it into crystals.</summary>
        public bool Enchant(ItemStack scroll, ItemStack target)
        {
            var sd = scroll?.Def;
            var td = target?.Def;
            if (sd == null || td == null || !EnchantTargets(sd).Contains(target)) return false;
            RemoveCount(scroll, 1);
            var rig = PlayerRig.Instance;
            var fxAt = rig != null ? rig.Head.position + rig.HeadForwardFlat * 0.8f : transform.position;
            if (UnityEngine.Random.value <= EnchantChance(target.enchant))
            {
                target.enchant++;
                SystemLog.Add($"<color=#8CEB8C>Enchant succeeded:</color> {target.Label}.");
                CombatFx.Burst(fxAt, new Color(1f, 0.8f, 0.3f), 40, 2f, 0.06f, 0.8f);
                CombatFx.Sound("levelup", fxAt, 0.6f);
            }
            else
            {
                int crystals = Mathf.Max(1, (int)(td.price / 40));
                for (int i = 0; i < SlotCount; i++)
                    if (data.equipped[i] == target) data.equipped[i] = new ItemStack { id = "", count = 0 };
                data.items.Remove(target);
                SystemLog.Add($"<color=#FF7A6A>Enchant failed! +{target.enchant} {td.name} shattered</color> into {crystals} Wine Crystals.");
                Add(ItemDatabase.Crystals, crystals, log: false);
                CombatFx.Burst(fxAt, new Color(0.6f, 0.6f, 0.65f), 50, 3f, 0.05f, 0.8f);
                CombatFx.Sound("death", fxAt, 0.7f);
            }
            MarkDirty();
            return true;
        }

        // ------------------------------------------------------------------ trade & storage
        public bool Buy(ItemDef d, int count)
        {
            long cost = d.price * count;
            if (!SpendCrowns(cost)) { SystemLog.Add("<color=#FF7A6A>Not enough Crowns.</color>"); return false; }
            Add(d.id, count, log: false);
            SystemLog.Add($"Bought {ItemDatabase.Colored(d)}{(count > 1 ? " ×" + count : "")} for {cost:N0} Crowns.");
            return true;
        }

        public static long SellPrice(ItemStack s) => Math.Max(1, (long)(s.Def.price * 0.5f * (1f + s.enchant * 0.25f)));

        public void Sell(ItemStack s, int count)
        {
            count = Mathf.Clamp(count, 1, s.count);
            long gain = SellPrice(s) * count;
            RemoveCount(s, count);
            data.crowns += gain;
            SystemLog.Add($"Sold {ItemDatabase.Colored(s.Def)}{(count > 1 ? " ×" + count : "")} for {gain:N0} Crowns.");
            MarkDirty();
        }

        public void Deposit(ItemStack s)
        {
            data.items.Remove(s);
            var same = s.Def != null && s.Def.Stackable ? data.warehouse.Find(x => x.id == s.id) : null;
            if (same != null) same.count += s.count; else data.warehouse.Add(s);
            MarkDirty();
        }

        public void Withdraw(ItemStack s)
        {
            data.warehouse.Remove(s);
            var same = s.Def != null && s.Def.Stackable ? data.items.Find(x => x.id == s.id) : null;
            if (same != null) same.count += s.count; else data.items.Add(s);
            MarkDirty();
        }

        // ------------------------------------------------------------------ skills
        public int SkillLevelOf(string skillId)
        {
            var s = data.skills.Find(x => x.id == skillId);
            return s != null ? s.level : 1;
        }

        public static float SkillPowerAt(int level) => 1f + 0.1f * (level - 1);

        float SkillPower()
        {
            var rig = PlayerRig.Instance;
            var p = Progress;
            if (rig == null || p == null) return 1f;
            var def = ProfessionDatabase.Get(p.Profession);
            string id = Time.time - rig.LastSkillTime < 3f && rig.LastSkill != null ? rig.LastSkill.id : def.skills[0].id;
            return SkillPowerAt(SkillLevelOf(id));
        }

        public static long SkillCost(SkillDef s, int nextLevel, int skillIndex) => (long)(120 * nextLevel * nextLevel * (1 + skillIndex));
        public static int SkillLevelRequirement(SkillDef s, int nextLevel) => s.unlockLevel + (nextLevel - 1) * 7;

        public bool UpgradeSkill(SkillDef s, int skillIndex, out string why)
        {
            int next = SkillLevelOf(s.id) + 1;
            why = null;
            if (next > MaxSkillLevel) { why = "Already mastered"; return false; }
            int req = SkillLevelRequirement(s, next);
            if (Progress.Level < req) { why = $"Requires level {req}"; return false; }
            long cost = SkillCost(s, next, skillIndex);
            if (data.sp < cost) { why = $"Need {cost:N0} SP"; return false; }
            data.sp -= cost;
            var e = data.skills.Find(x => x.id == s.id);
            if (e == null) data.skills.Add(e = new SkillLevel { id = s.id, level = 1 });
            e.level = next;
            SystemLog.Add($"<color=#8CEB8C>{s.name} is now level {next}</color> (power ×{SkillPowerAt(next):0.0#}).");
            MarkDirty();
            return true;
        }

        void OnXp(long amount)
        {
            long sp = Math.Max(1, amount / 8);
            data.sp += sp;
            SystemLog.Add($"You earned <color=#F5CC7A>{amount:N0} XP</color> and <color=#8CB8FF>{sp:N0} SP</color>.");
            MarkDirty();
        }

        // ------------------------------------------------------------------ quests
        public bool HasQuest(string id) => data.quests.Exists(q => q.id == id);

        public bool Accept(QuestState q)
        {
            if (HasQuest(q.id) || data.quests.Count >= MaxQuests) return false;
            data.quests.Add(q);
            SystemLog.Add($"<color=#F5CC7A>Quest accepted:</color> {q.title}.");
            MarkDirty();
            return true;
        }

        public void Abandon(QuestState q)
        {
            data.quests.Remove(q);
            SystemLog.Add($"Quest abandoned: {q.title}.");
            MarkDirty();
        }

        public void Claim(QuestState q)
        {
            if (!q.Done) return;
            data.quests.Remove(q);
            SystemLog.Add($"<color=#8CEB8C>Quest complete:</color> {q.title}!");
            if (q.crowns > 0) AddCrowns(q.crowns);
            if (!string.IsNullOrEmpty(q.rewardItem)) Add(q.rewardItem, Mathf.Max(1, q.rewardCount));
            if (q.sp > 0) { data.sp += q.sp; SystemLog.Add($"You earned <color=#8CB8FF>{q.sp:N0} SP</color>."); }
            if (q.xp > 0 && Progress != null) Progress.AddXp(q.xp);
            MarkDirty();
        }

        void OnMonsterDied(TrainingTarget t)
        {
            foreach (var q in data.quests)
            {
                if (q.Done || q.monsterType != t.typeName || t.level < q.minLevel - 3) continue;
                q.have++;
                SystemLog.Add(q.Done
                    ? $"<color=#8CEB8C>{q.title}: done!</color> Report to any Village Elder."
                    : $"{q.title}: {q.have}/{q.need}");
                MarkDirty();
            }
        }

        // ------------------------------------------------------------------ save
        void Load()
        {
            var json = Online.SaveStore.Load(Online.SaveStore.Inventory, SaveKey);
            if (string.IsNullOrEmpty(json)) return;
            try { data = JsonUtility.FromJson<SaveData>(json) ?? new SaveData(); }
            catch (Exception e) { Debug.LogWarning("[VinoAge] Inventory save unreadable, starting fresh: " + e.Message); data = new SaveData(); }
            data.items.RemoveAll(s => s.Def == null || s.count <= 0);
            data.warehouse.RemoveAll(s => s.Def == null || s.count <= 0);
        }

        public void Save()
        {
            Online.SaveStore.Save(Online.SaveStore.Inventory, SaveKey, JsonUtility.ToJson(data));
        }

        /// <summary>Dev: wipe the bag and start over with the starter kit.</summary>
        public void ResetAll()
        {
            data = new SaveData();
            while (data.equipped.Count < SlotCount) data.equipped.Add(new ItemStack { id = "", count = 0 });
            GiveStarterKit();
        }
    }
}
