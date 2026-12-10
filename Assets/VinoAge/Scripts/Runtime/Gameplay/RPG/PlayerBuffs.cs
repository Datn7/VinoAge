using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    public class BuffDef
    {
        public string id, name, effect;
        public float attack = 1f, defense = 1f, maxHp = 1f, mpRegen = 1f, crit;
        public Color color = Color.white;
    }

    /// <summary>Timed blessings (priestess buffs). Multipliers are read by the stats code.</summary>
    public class PlayerBuffs : MonoBehaviour
    {
        public static PlayerBuffs Instance { get; private set; }

        public static readonly BuffDef[] Blessings =
        {
            new BuffDef { id = "might", name = "Vine's Might", effect = "Atk +12%", attack = 1.12f, color = new Color(1f, 0.45f, 0.35f) },
            new BuffDef { id = "bark", name = "Bark Skin", effect = "Def +15%", defense = 1.15f, color = new Color(0.65f, 0.5f, 0.3f) },
            new BuffDef { id = "vigor", name = "Vigor", effect = "Max HP +10%", maxHp = 1.1f, color = new Color(0.4f, 0.9f, 0.4f) },
            new BuffDef { id = "clarity", name = "Clarity", effect = "MP regen +40%", mpRegen = 1.4f, color = new Color(0.4f, 0.6f, 1f) },
            new BuffDef { id = "focus", name = "Hunter's Focus", effect = "Crit +5%", crit = 5f, color = new Color(1f, 0.85f, 0.35f) },
        };

        public class Active { public BuffDef def; public float until; public float Remaining => Mathf.Max(0, until - Time.time); }
        readonly List<Active> active = new List<Active>();
        public IReadOnlyList<Active> All => active;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Apply(BuffDef def, float seconds)
        {
            var a = active.Find(x => x.def == def);
            if (a == null) active.Add(a = new Active { def = def });
            a.until = Time.time + seconds;
        }

        public void ClearAll() => active.Clear();

        void Update()
        {
            for (int i = active.Count - 1; i >= 0; i--)
                if (active[i].Remaining <= 0)
                {
                    SystemLog.Add($"<color=#9A918A>{active[i].def.name} has worn off.</color>");
                    active.RemoveAt(i);
                }
        }

        float Product(System.Func<BuffDef, float> f)
        {
            float k = 1f;
            foreach (var a in active) k *= f(a.def);
            return k;
        }

        public float Attack => Product(d => d.attack);
        public float Defense => Product(d => d.defense);
        public float MaxHp => Product(d => d.maxHp);
        public float MpRegen => Product(d => d.mpRegen);
        public float Crit { get { float c = 0; foreach (var a in active) c += a.def.crit; return c; } }
    }
}
