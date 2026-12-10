using System.Collections.Generic;

namespace VinoAge.Gameplay
{
    public enum ProfessionId { Vinewarden = 0, QvevriMystic = 1, Thornstalker = 2 }

    public class SkillDef
    {
        public string id;
        public string name;
        public int unlockLevel;
        public float mpCost;
        public float cooldown;
        public float damageMultiplier;
        /// <summary>How to perform it with the controllers (shown to the player).</summary>
        public string gesture;
    }

    public class ProfessionDef
    {
        public ProfessionId id;
        public string name;
        public string role;
        public string description;
        public float damageMultiplier = 1f;
        public float mpMultiplier = 1f;
        public SkillDef[] skills;
    }

    /// <summary>The three starting professions and their motion-driven skills.</summary>
    public static class ProfessionDatabase
    {
        public static readonly ProfessionDef Vinewarden = new ProfessionDef
        {
            id = ProfessionId.Vinewarden,
            name = "Vinewarden",
            role = "Melee",
            description = "Sword guardian of the vineyards. Hits harder the faster you swing.",
            damageMultiplier = 1.1f,
            mpMultiplier = 0.8f,
            skills = new[]
            {
                new SkillDef { id = "blade_strike", name = "Blade Strike", unlockLevel = 1, mpCost = 0, cooldown = 0.3f, damageMultiplier = 1f,
                    gesture = "Swing the sword (right hand) through a target" },
                new SkillDef { id = "crimson_arc", name = "Crimson Arc", unlockLevel = 5, mpCost = 12, cooldown = 2f, damageMultiplier = 1.6f,
                    gesture = "Fast sideways slash: hits everything in front" },
                new SkillDef { id = "earthsplitter", name = "Earthsplitter", unlockLevel = 15, mpCost = 25, cooldown = 5f, damageMultiplier = 2.6f,
                    gesture = "Fast overhead chop down: shockwave line forward" },
            }
        };

        public static readonly ProfessionDef QvevriMystic = new ProfessionDef
        {
            id = ProfessionId.QvevriMystic,
            name = "Qvevri Mystic",
            role = "Magic",
            description = "Draws power from the ancient clay vessels. Casts with hand motions.",
            damageMultiplier = 1.0f,
            mpMultiplier = 1.5f,
            skills = new[]
            {
                new SkillDef { id = "wine_bolt", name = "Wine Bolt", unlockLevel = 1, mpCost = 4, cooldown = 0.35f, damageMultiplier = 1f,
                    gesture = "Punch / push either hand forward" },
                new SkillDef { id = "grape_nova", name = "Grape Nova", unlockLevel = 5, mpCost = 22, cooldown = 4f, damageMultiplier = 1.8f,
                    gesture = "Slam BOTH hands down together: blast around you" },
                new SkillDef { id = "crimson_meteor", name = "Crimson Meteor", unlockLevel = 15, mpCost = 40, cooldown = 8f, damageMultiplier = 3.5f,
                    gesture = "Raise BOTH hands up fast: meteor where you look" },
            }
        };

        public static readonly ProfessionDef Thornstalker = new ProfessionDef
        {
            id = ProfessionId.Thornstalker,
            name = "Thornstalker",
            role = "Ranged",
            description = "Hunter of the hills. Real bow: draw with the right hand, release to shoot.",
            damageMultiplier = 1.05f,
            mpMultiplier = 1f,
            skills = new[]
            {
                new SkillDef { id = "thorn_arrow", name = "Thorn Arrow", unlockLevel = 1, mpCost = 0, cooldown = 0.2f, damageMultiplier = 1f,
                    gesture = "Hold right TRIGGER near the bow, pull back, release" },
                new SkillDef { id = "piercing_shot", name = "Piercing Shot", unlockLevel = 5, mpCost = 10, cooldown = 1.5f, damageMultiplier = 2f,
                    gesture = "Hold a FULL draw for 1 second: arrow pierces" },
                new SkillDef { id = "rain_of_thorns", name = "Rain of Thorns", unlockLevel = 15, mpCost = 28, cooldown = 6f, damageMultiplier = 1.4f,
                    gesture = "Shoot straight UP (bow above 45 deg): arrows rain ahead" },
            }
        };

        public static readonly IReadOnlyList<ProfessionDef> All = new[] { Vinewarden, QvevriMystic, Thornstalker };

        public static ProfessionDef Get(ProfessionId id) => All[(int)id];
    }
}
