using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    public enum ItemType { Weapon, Armor, Jewelry, Potion, Shot, Scroll, Material }
    public enum EquipSlot { None = -1, Weapon = 0, Helmet, Chest, Gloves, Boots, Necklace, Ring }
    public enum WeaponKind { None, Sword, Staff, Bow }

    public class ItemDef
    {
        public string id, name, description;
        public ItemType type;
        public EquipSlot slot = EquipSlot.None;
        public WeaponKind weapon;
        public int grade;            // 0..5, see ItemDatabase.GradeNames
        public float attack, defense, hp, crit;
        public long price;           // merchants buy at this price, sell back at half
        public bool Stackable => type == ItemType.Potion || type == ItemType.Shot || type == ItemType.Scroll || type == ItemType.Material;
        public bool Equippable => slot != EquipSlot.None;
        public bool Enchantable => type == ItemType.Weapon || type == ItemType.Armor || type == ItemType.Jewelry;
    }

    /// <summary>
    /// Every item in the game, generated from a few tables (grades × bases), so balancing is
    /// changing a number here. Grades gate by level like a classic MMO gear ladder.
    /// </summary>
    public static class ItemDatabase
    {
        public static readonly string[] GradeNames = { "Plain", "Bronze", "Iron", "Silver", "Golden", "Amber" };
        public static readonly int[] GradeLevel = { 1, 20, 40, 52, 61, 76 };
        static readonly int[] GradeRefLevel = { 6, 24, 44, 55, 66, 82 };
        public static readonly string[] GradeColors = { "#D9D2C5", "#D9925A", "#A9B4C2", "#E4E9F2", "#F5C84B", "#FF9A3C" };
        static readonly long[] GradeWeaponPrice = { 400, 6000, 26000, 62000, 150000, 420000 };

        public const string Crowns = "crowns";
        public const string HealingDraught = "c_hp", ManaDraught = "c_mp", ReturnScroll = "c_return", Crystals = "m_crystal";

        static readonly Dictionary<string, ItemDef> byId = new Dictionary<string, ItemDef>();
        public static IEnumerable<ItemDef> All => byId.Values;

        public static int GradeForLevel(int level)
        {
            int g = 0;
            for (int i = 0; i < GradeLevel.Length; i++) if (level >= GradeLevel[i]) g = i;
            return g;
        }

        public static string Colored(ItemDef d) => $"<color={GradeColors[d.grade]}>{d.name}</color>";

        public static ItemDef Get(string id) => id != null && byId.TryGetValue(id, out var d) ? d : null;

        public static string WeaponId(WeaponKind k, int grade) => $"w_{k.ToString().ToLowerInvariant()}_{grade}";
        public static string ArmorId(EquipSlot s, int grade) => $"a_{s.ToString().ToLowerInvariant()}_{grade}";
        public static string JewelId(EquipSlot s, int grade) => $"j_{s.ToString().ToLowerInvariant()}_{grade}";
        public static string ShotId(int grade) => $"s_shot_{grade}";
        public static string WeaponScrollId(int grade) => $"e_weapon_{grade}";
        public static string ArmorScrollId(int grade) => $"e_armor_{grade}";

        public static WeaponKind WeaponFor(ProfessionId p) =>
            p == ProfessionId.QvevriMystic ? WeaponKind.Staff : p == ProfessionId.Thornstalker ? WeaponKind.Bow : WeaponKind.Sword;

        static ItemDatabase()
        {
            string[] swords = { "Pruning Blade", "Vine Cutter", "Cellar Sword", "Harvest Saber", "Vintner's Edge", "Qvevri Fang" };
            string[] staves = { "Oak Rod", "Clay Wand", "Ember Staff", "Moon Staff", "Sun Scepter", "Amber Focus" };
            string[] bows = { "Hunting Bow", "Hill Bow", "Thorn Longbow", "Silverstring", "Eagle Bow", "Amber Recurve" };
            string[] armorSet = { "Leather", "Bronze", "Ironbound", "Silverleaf", "Gilded", "Amberplate" };

            for (int g = 0; g < 6; g++)
            {
                string gn = GradeNames[g];
                float refDmg = LevelTable.PlayerBaseDamage(GradeRefLevel[g]);
                float atk = Mathf.Round(refDmg * 0.45f);
                Add(new ItemDef { id = WeaponId(WeaponKind.Sword, g), name = swords[g], type = ItemType.Weapon, slot = EquipSlot.Weapon,
                    weapon = WeaponKind.Sword, grade = g, attack = atk, price = GradeWeaponPrice[g], description = "Sword (Vinewarden)" });
                Add(new ItemDef { id = WeaponId(WeaponKind.Staff, g), name = staves[g], type = ItemType.Weapon, slot = EquipSlot.Weapon,
                    weapon = WeaponKind.Staff, grade = g, attack = atk, price = GradeWeaponPrice[g], description = "Staff (Qvevri Mystic)" });
                Add(new ItemDef { id = WeaponId(WeaponKind.Bow, g), name = bows[g], type = ItemType.Weapon, slot = EquipSlot.Weapon,
                    weapon = WeaponKind.Bow, grade = g, attack = atk, price = GradeWeaponPrice[g], description = "Bow (Thornstalker)" });

                float setDef = Mathf.Round(6f + 1.6f * GradeRefLevel[g]);
                long setPrice = GradeWeaponPrice[g];
                void Armor(EquipSlot s, string piece, float share) => Add(new ItemDef
                {
                    id = ArmorId(s, g), name = $"{armorSet[g]} {piece}", type = ItemType.Armor, slot = s, grade = g,
                    defense = Mathf.Max(1, Mathf.Round(setDef * share)), price = (long)(setPrice * share * 0.9f), description = "Armor"
                });
                Armor(EquipSlot.Helmet, "Helm", 0.2f);
                Armor(EquipSlot.Chest, "Hauberk", 0.4f);
                Armor(EquipSlot.Gloves, "Gloves", 0.15f);
                Armor(EquipSlot.Boots, "Boots", 0.25f);
                Add(new ItemDef { id = JewelId(EquipSlot.Necklace, g), name = $"{gn} Grapevine Necklace", type = ItemType.Jewelry,
                    slot = EquipSlot.Necklace, grade = g, hp = Mathf.Round(12f + 7f * GradeRefLevel[g]), price = setPrice / 3, description = "Max HP" });
                Add(new ItemDef { id = JewelId(EquipSlot.Ring, g), name = $"{gn} Seal Ring", type = ItemType.Jewelry,
                    slot = EquipSlot.Ring, grade = g, crit = 2f + g, price = setPrice / 3, description = "Critical rate" });

                Add(new ItemDef { id = ShotId(g), name = $"Wine Spirit ({gn})", type = ItemType.Shot, grade = g, price = 3 + g * g * 4,
                    description = $"Consumed per hit with a {gn} weapon: much stronger blows" });
                Add(new ItemDef { id = WeaponScrollId(g), name = $"Weapon Enchant Scroll ({gn})", type = ItemType.Scroll, grade = g,
                    price = GradeWeaponPrice[g] / 3 + 200, description = "+1 to a weapon. Safe up to +3; beyond that it may shatter" });
                Add(new ItemDef { id = ArmorScrollId(g), name = $"Armor Enchant Scroll ({gn})", type = ItemType.Scroll, grade = g,
                    price = GradeWeaponPrice[g] / 12 + 100, description = "+1 to armor or jewelry. Safe up to +3; beyond that it may shatter" });
            }

            Add(new ItemDef { id = HealingDraught, name = "Healing Draught", type = ItemType.Potion, price = 60, description = "Restores 35% HP" });
            Add(new ItemDef { id = ManaDraught, name = "Mana Draught", type = ItemType.Potion, price = 120, description = "Restores 30% MP" });
            Add(new ItemDef { id = ReturnScroll, name = "Scroll of Return", type = ItemType.Scroll, price = 400, description = "Back to the nearest settlement" });
            Add(new ItemDef { id = Crystals, name = "Wine Crystals", type = ItemType.Material, price = 15, description = "Left when gear shatters" });
            Add(new ItemDef { id = "m_tusk", name = "Boar Tusk", type = ItemType.Material, price = 12, description = "Monster trophy" });
            Add(new ItemDef { id = "m_fang", name = "Thorn Fang", type = ItemType.Material, price = 30, description = "Monster trophy" });
            Add(new ItemDef { id = "m_vine", name = "Living Vine", type = ItemType.Material, price = 70, description = "Monster trophy" });
            Add(new ItemDef { id = "m_shard", name = "Golem Shard", type = ItemType.Material, price = 160, description = "Monster trophy" });
            Add(new ItemDef { id = "m_essence", name = "Wraith Essence", type = ItemType.Material, price = 380, description = "Monster trophy" });
            Add(new ItemDef { id = "m_core", name = "Colossus Core", type = ItemType.Material, price = 900, description = "Monster trophy" });
        }

        static void Add(ItemDef d) => byId[d.id] = d;

        /// <summary>Trophy material a monster type drops (by name; unknown types drop crystals).</summary>
        public static string MaterialFor(string monsterType)
        {
            if (string.IsNullOrEmpty(monsterType)) return Crystals;
            if (monsterType.Contains("Boar")) return "m_tusk";
            if (monsterType.Contains("hound") || monsterType.Contains("Hound")) return "m_fang";
            if (monsterType.Contains("Vine")) return "m_vine";
            if (monsterType.Contains("Golem")) return "m_shard";
            if (monsterType.Contains("Wraith")) return "m_essence";
            if (monsterType.Contains("Colossus")) return "m_core";
            return Crystals;
        }

        /// <summary>Short stat summary, e.g. "Atk 46" or "Def 18 · +3".</summary>
        public static string Stats(ItemDef d, int enchant)
        {
            var e = enchant > 0 ? $" (+{enchant})" : "";
            switch (d.type)
            {
                case ItemType.Weapon: return $"Atk {d.attack * EnchantFactor(d, enchant):0}{e}";
                case ItemType.Armor: return $"Def {d.defense * EnchantFactor(d, enchant):0}{e}";
                case ItemType.Jewelry:
                    return d.slot == EquipSlot.Necklace ? $"HP +{d.hp * EnchantFactor(d, enchant):0}{e}" : $"Crit +{d.crit * EnchantFactor(d, enchant):0.#}%{e}";
                default: return d.description;
            }
        }

        public static float EnchantFactor(ItemDef d, int enchant) =>
            1f + enchant * (d.type == ItemType.Weapon ? 0.05f : 0.06f) + (enchant > 3 ? (enchant - 3) * 0.02f : 0f);
    }
}
