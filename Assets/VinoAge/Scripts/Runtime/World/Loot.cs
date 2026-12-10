using System.Collections.Generic;
using UnityEngine;
using VinoAge.Gameplay;

namespace VinoAge.World
{
    /// <summary>What a slain monster drops. Rates scale with rank (champion / raid boss).</summary>
    public static class LootTable
    {
        public struct Drop { public string id; public int count; }

        public static List<Drop> Roll(TrainingTarget t)
        {
            var list = new List<Drop>();
            int lv = t.level;
            int grade = ItemDatabase.GradeForLevel(lv);
            float rankMult = t.rank == 2 ? 80f : t.rank == 1 ? 6f : 1f;
            float chanceMult = t.rank == 2 ? 1f : t.rank == 1 ? 5f : 1f;
            bool raid = t.rank == 2;

            long crowns = (long)Mathf.Round((10f + 2.2f * Mathf.Pow(lv, 1.5f)) * Random.Range(0.6f, 1.4f) * rankMult);
            list.Add(new Drop { id = ItemDatabase.Crowns, count = (int)Mathf.Min(int.MaxValue, crowns) });

            if (t.rank > 0 || Random.value < 0.45f)
                list.Add(new Drop { id = ItemDatabase.MaterialFor(t.typeName), count = raid ? Random.Range(10, 21) : Random.Range(1, 4) });
            if (Random.value < 0.07f * chanceMult) list.Add(new Drop { id = ItemDatabase.HealingDraught, count = Random.Range(1, 3) });
            if (Random.value < 0.1f * chanceMult) list.Add(new Drop { id = ItemDatabase.ShotId(grade), count = Random.Range(10, 31) });
            if (Random.value < 0.02f * chanceMult) list.Add(new Drop { id = ItemDatabase.ReturnScroll, count = 1 });

            int armorScrolls = raid ? 3 : Random.value < 0.008f * chanceMult ? 1 : 0;
            int weaponScrolls = raid ? 1 : Random.value < 0.0025f * chanceMult ? 1 : 0;
            if (armorScrolls > 0) list.Add(new Drop { id = ItemDatabase.ArmorScrollId(grade), count = armorScrolls });
            if (weaponScrolls > 0) list.Add(new Drop { id = ItemDatabase.WeaponScrollId(grade), count = weaponScrolls });

            int gear = raid ? 2 : Random.value < 0.01f * (t.rank == 1 ? 6f : 1f) ? 1 : 0;
            for (int i = 0; i < gear; i++) list.Add(new Drop { id = RandomGear(grade), count = 1 });
            return list;
        }

        static string RandomGear(int grade)
        {
            float r = Random.value;
            if (r < 0.3f) return ItemDatabase.WeaponId((WeaponKind)Random.Range(1, 4), grade);
            if (r < 0.85f) return ItemDatabase.ArmorId((EquipSlot)Random.Range((int)EquipSlot.Helmet, (int)EquipSlot.Boots + 1), grade);
            return ItemDatabase.JewelId(Random.value < 0.5f ? EquipSlot.Necklace : EquipSlot.Ring, grade);
        }
    }

    /// <summary>A pouch on the ground. Walk over it to pick everything up. Vanishes after a while.</summary>
    public class LootBag : MonoBehaviour
    {
        public static readonly List<LootBag> All = new List<LootBag>();
        public float pickupRadius = 2.2f;
        public float lifetime = 120f;

        readonly List<LootTable.Drop> drops = new List<LootTable.Drop>();
        float born;
        Transform visual;

        public static LootBag Spawn(GameObject prefab, Vector3 pos, List<LootTable.Drop> items, bool rare)
        {
            var root = new GameObject(rare ? "Loot (rare)" : "Loot");
            root.transform.position = pos;
            GameObject vis;
            if (prefab != null) vis = Instantiate(prefab, root.transform, false);
            else
            {
                vis = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                vis.transform.SetParent(root.transform, false);
                vis.transform.localScale = Vector3.one * 0.3f;
            }
            vis.name = "Visual";
            foreach (var c in vis.GetComponentsInChildren<Collider>()) Destroy(c);
            if (rare) vis.transform.localScale *= 1.5f;
            var bag = root.AddComponent<LootBag>();
            bag.drops.AddRange(items);
            bag.born = Time.time;
            bag.visual = vis.transform;
            CombatFx.Ring(pos + Vector3.up * 0.05f, rare ? new Color(1f, 0.6f, 0.2f) : new Color(1f, 0.85f, 0.4f), rare ? 1.2f : 0.6f, 0.6f);
            return bag;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (visual != null)
            {
                visual.localPosition = Vector3.up * (0.15f + Mathf.Sin((Time.time - born) * 2.5f) * 0.05f);
                visual.localRotation = Quaternion.Euler(0, (Time.time - born) * 60f, 0);
            }
            if (Time.time - born > lifetime) { Destroy(gameObject); return; }
            var rig = PlayerRig.Instance;
            if (rig == null || Time.time - born < 0.6f) return;
            var d = rig.FeetPosition - transform.position;
            if (Mathf.Abs(d.y) < 2.5f && new Vector2(d.x, d.z).magnitude < pickupRadius) Collect();
        }

        public void Collect()
        {
            var inv = PlayerInventory.Instance;
            if (inv == null) return;
            foreach (var d in drops) inv.Add(d.id, d.count);
            CombatFx.Burst(transform.position + Vector3.up * 0.3f, new Color(1f, 0.85f, 0.4f), 14, 1.5f, 0.05f, 0.4f);
            CombatFx.Sound("hit", transform.position, 0.35f);
            Destroy(gameObject);
        }
    }
}
