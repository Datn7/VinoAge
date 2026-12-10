using System;
using UnityEngine;
using VinoAge.Auth;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// The local player's level, XP, profession, HP and MP. Saved per account in PlayerPrefs
    /// (moves to the server in the online phase).
    /// </summary>
    public class PlayerProgress : MonoBehaviour
    {
        public static PlayerProgress Instance { get; private set; }

        [Tooltip("Development XP multiplier (x1 = real rate).")]
        public float xpRate = 1f;
        public float mpRegenPerSecond = 4f;

        public int Level { get; private set; } = LevelTable.MinLevel;
        public long Xp { get; private set; }
        public ProfessionId Profession { get; private set; } = ProfessionId.Vinewarden;
        public float Hp { get; private set; }
        public float Mp { get; private set; }

        public float MaxHp => (LevelTable.PlayerMaxHp(Level) + (PlayerInventory.Instance != null ? PlayerInventory.Instance.BonusHp : 0f))
                              * (PlayerBuffs.Instance != null ? PlayerBuffs.Instance.MaxHp : 1f);
        public float MaxMp => LevelTable.PlayerMaxMp(Level) * ProfessionDatabase.Get(Profession).mpMultiplier;
        public long XpToNext => LevelTable.XpToNext(Level);
        public bool IsMaxLevel => Level >= LevelTable.MaxLevel;
        public float XpFraction => IsMaxLevel ? 1f : (float)Xp / XpToNext;
        /// <summary>Attack: level base × profession, plus the weapon, times blessings.</summary>
        public float Damage => (LevelTable.PlayerBaseDamage(Level) * ProfessionDatabase.Get(Profession).damageMultiplier
                                + (PlayerInventory.Instance != null ? PlayerInventory.Instance.WeaponAttack : 0f))
                               * (PlayerBuffs.Instance != null ? PlayerBuffs.Instance.Attack : 1f);
        public float Defense => (PlayerInventory.Instance != null ? PlayerInventory.Instance.Defense : 0f)
                                * (PlayerBuffs.Instance != null ? PlayerBuffs.Instance.Defense : 1f);

        /// <summary>Resting: triple regeneration, cancelled by moving, attacking or being hit.</summary>
        public bool IsSitting { get; private set; }
        Vector3 sitPosition;

        public event Action Changed;
        public event Action<int> LeveledUp;
        public event Action<ProfessionId> ProfessionChanged;
        public event Action<long> XpGained;
        /// <summary>Damage taken (amount, attacker name).</summary>
        public event Action<float, string> Damaged;
        public event Action Died;

        public bool IsDead { get; private set; }
        public float LastDamageTime { get; private set; } = -100f;
        [Tooltip("Seconds without taking damage before HP regenerates.")]
        public float hpRegenDelay = 6f;
        [Tooltip("Fraction of max HP regenerated per second out of combat.")]
        public float hpRegenRate = 0.04f;

        string SaveKey => "vinoage.progress." + (GameSession.IsLoggedIn ? GameSession.Username.ToLowerInvariant() : "local");

        [Serializable]
        class SaveData { public int level; public long xp; public int profession; public float xpRate = 1f; }

        void Awake()
        {
            Instance = this;
            Load();
            Hp = MaxHp;
            Mp = MaxMp;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (IsDead) return;
            bool changed = false;
            if (IsSitting && PlayerRig.Instance != null)
            {
                var d = PlayerRig.Instance.FeetPosition - sitPosition;
                d.y = 0;
                if (d.magnitude > 0.5f) SetSitting(false);
            }
            float rest = IsSitting ? 3f : 1f;
            if (Hp > MaxHp) { Hp = MaxHp; changed = true; }
            if (Mp > MaxMp) { Mp = MaxMp; changed = true; }
            if (Mp < MaxMp)
            {
                float buff = PlayerBuffs.Instance != null ? PlayerBuffs.Instance.MpRegen : 1f;
                Mp = Mathf.Min(MaxMp, Mp + mpRegenPerSecond * (1f + Level * 0.05f) * buff * rest * Time.deltaTime);
                changed = true;
            }
            if (Hp < MaxHp && Time.time - LastDamageTime > (IsSitting ? hpRegenDelay * 0.5f : hpRegenDelay))
            {
                Hp = Mathf.Min(MaxHp, Hp + MaxHp * hpRegenRate * rest * Time.deltaTime);
                changed = true;
            }
            if (changed) Changed?.Invoke();
        }

        public bool InCombat => Time.time - LastDamageTime < hpRegenDelay;

        public void SetSitting(bool sit)
        {
            if (IsDead || sit == IsSitting) return;
            IsSitting = sit;
            if (sit && PlayerRig.Instance != null) sitPosition = PlayerRig.Instance.FeetPosition;
            SystemLog.Add(sit ? "You sit down to rest." : "You stand up.");
            Changed?.Invoke();
        }

        public void Heal(float amount)
        {
            if (IsDead) return;
            Hp = Mathf.Min(MaxHp, Hp + amount);
            Changed?.Invoke();
        }

        public void RestoreMp(float amount)
        {
            Mp = Mathf.Min(MaxMp, Mp + amount);
            Changed?.Invoke();
        }

        /// <summary>Armor soaks part of a hit; the stronger the attacker, the less it soaks.</summary>
        public float Mitigate(float amount, int attackerLevel)
        {
            float def = Defense;
            return amount * (1f - def / (def + 30f + 3.5f * Mathf.Max(1, attackerLevel)));
        }

        public void TakeDamage(float amount, string attacker = null, int attackerLevel = 0)
        {
            if (IsDead || amount <= 0) return;
            if (attackerLevel > 0) amount = Mitigate(amount, attackerLevel);
            if (IsSitting) SetSitting(false);
            amount = Mathf.Max(1f, Mathf.Round(amount));
            Hp = Mathf.Max(0, Hp - amount);
            LastDamageTime = Time.time;
            Damaged?.Invoke(amount, attacker);
            Changed?.Invoke();
            if (Hp > 0) return;
            IsDead = true;
            IsSitting = false;
            // death penalty: a slice of the current level's XP (never drops a level)
            if (Level >= 5 && !IsMaxLevel)
            {
                long loss = Math.Min(Xp, (long)(XpToNext * 0.04f));
                if (loss > 0)
                {
                    Xp -= loss;
                    SystemLog.Add($"<color=#FF7A6A>You have died and lost {loss:N0} XP.</color>");
                    Save();
                }
            }
            else SystemLog.Add("<color=#FF7A6A>You have died.</color> (No XP is lost below level 5.)");
            Died?.Invoke();
        }

        /// <summary>Back on your feet with full HP/MP (after dying, at a settlement).</summary>
        public void Revive()
        {
            IsDead = false;
            Hp = MaxHp;
            Mp = MaxMp;
            Changed?.Invoke();
        }

        public void AddXp(long baseAmount)
        {
            if (IsMaxLevel || baseAmount <= 0) return;
            long amount = Math.Max(1, (long)(baseAmount * xpRate));
            XpGained?.Invoke(amount);
            Xp += amount;
            while (!IsMaxLevel && Xp >= XpToNext)
            {
                Xp -= XpToNext;
                Level++;
                Hp = MaxHp;
                Mp = MaxMp;
                LeveledUp?.Invoke(Level);
            }
            if (IsMaxLevel) Xp = 0;
            Save();
            Changed?.Invoke();
        }

        public bool TrySpendMp(float amount)
        {
            if (Mp < amount) return false;
            Mp -= amount;
            Changed?.Invoke();
            return true;
        }

        public void SetProfession(ProfessionId id)
        {
            if (id == Profession) return;
            Profession = id;
            Mp = Mathf.Min(Mp, MaxMp);
            Save();
            ProfessionChanged?.Invoke(id);
            Changed?.Invoke();
        }

        public void SetXpRate(float rate)
        {
            xpRate = rate;
            Save();
            Changed?.Invoke();
        }

        public void ResetProgress()
        {
            Level = LevelTable.MinLevel;
            Xp = 0;
            Hp = MaxHp;
            Mp = MaxMp;
            Save();
            Changed?.Invoke();
        }

        void Load()
        {
            var json = Online.SaveStore.Load(Online.SaveStore.Progress, SaveKey);
            if (GameSession.HasCharacter) Profession = (ProfessionId)Mathf.Clamp(GameSession.Profession, 0, 2);
            if (string.IsNullOrEmpty(json)) return;
            var d = JsonUtility.FromJson<SaveData>(json);
            Level = Mathf.Clamp(d.level, LevelTable.MinLevel, LevelTable.MaxLevel);
            Xp = d.xp;
            Profession = (ProfessionId)Mathf.Clamp(GameSession.HasCharacter ? GameSession.Profession : d.profession, 0, 2);
            xpRate = d.xpRate <= 0 ? 1f : d.xpRate;
        }

        void Save()
        {
            var d = new SaveData { level = Level, xp = Xp, profession = (int)Profession, xpRate = xpRate };
            Online.SaveStore.Save(Online.SaveStore.Progress, SaveKey, JsonUtility.ToJson(d));
        }
    }
}
