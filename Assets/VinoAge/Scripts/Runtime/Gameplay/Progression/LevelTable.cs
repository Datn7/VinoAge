using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>All leveling math in one place so it is easy to rebalance.</summary>
    public static class LevelTable
    {
        public const int MinLevel = 1;
        public const int MaxLevel = 95;

        /// <summary>XP needed to go from <paramref name="level"/> to level+1.</summary>
        public static long XpToNext(int level)
        {
            if (level >= MaxLevel) return 0;
            return (long)Mathf.Round(50f * Mathf.Pow(level, 1.9f) + 50f);
        }

        /// <summary>Base XP a monster of this level gives.</summary>
        public static long MonsterXp(int monsterLevel) =>
            (long)Mathf.Round(20f * Mathf.Pow(monsterLevel, 1.6f));

        /// <summary>Farming far weaker monsters gives little XP; stronger ones give a bonus.</summary>
        public static float LevelDifferenceModifier(int playerLevel, int monsterLevel)
        {
            int diff = playerLevel - monsterLevel;
            if (diff > 8) return Mathf.Max(0.05f, 1f - (diff - 8) * 0.1f);
            if (diff < 0) return Mathf.Min(1.5f, 1f + -diff * 0.05f);
            return 1f;
        }

        public static float MonsterHp(int monsterLevel) => 30f + 12f * Mathf.Pow(monsterLevel, 1.35f);

        /// <summary>One monster hit on the player; monsters above the player's level hit harder.</summary>
        public static float MonsterDamage(int monsterLevel, int playerLevel)
        {
            // tuned so an even-level fight lasts ~25-30 s of monster swings against a full HP bar
            float dmg = 3f + 1.2f * Mathf.Pow(monsterLevel, 1.1f);
            return dmg * Mathf.Clamp(1f + 0.06f * (monsterLevel - playerLevel), 0.5f, 3f);
        }

        public static float PlayerBaseDamage(int level) => 10f + 4f * (level - 1);
        public static float PlayerMaxHp(int level) => 100f + 28f * (level - 1);
        public static float PlayerMaxMp(int level) => 50f + 9f * (level - 1);
    }
}
