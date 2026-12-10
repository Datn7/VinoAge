using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Base for a profession's gameplay. Lives on the player object; only the active one is enabled.
    /// Desktop testing: keys 1/2/3 cast the profession's skills without controllers.
    /// </summary>
    public abstract class ProfessionBehaviour : MonoBehaviour
    {
        public abstract ProfessionId Profession { get; }

        protected PlayerRig Rig { get; private set; }
        protected PlayerProgress Progress => Rig.Progress;
        protected ProfessionDef Def => ProfessionDatabase.Get(Profession);
        protected SkillDef Skill(int i) => Def.skills[i];

        void OnEnable()
        {
            Rig = GetComponent<PlayerRig>();
            if (Rig == null || Rig.Left == null) return; // rig not ready yet
            OnEquip();
        }

        void OnDisable()
        {
            if (Rig != null && Rig.Left != null) OnUnequip();
        }

        protected abstract void OnEquip();
        protected abstract void OnUnequip();
        protected abstract void DebugCast(int skillIndex);

        protected virtual void Update()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.digit1Key.wasPressedThisFrame) DebugCast(0);
            if (kb.digit2Key.wasPressedThisFrame) DebugCast(1);
            if (kb.digit3Key.wasPressedThisFrame) DebugCast(2);
#endif
        }

        /// <summary>Melee hit damage from swing speed. Returns (damage, crit).</summary>
        protected (float, bool) SwingDamage(float tipSpeed, float multiplier)
        {
            float power = Mathf.Clamp(tipSpeed / 3.5f, 0.3f, 2f);
            bool crit = tipSpeed > 6.5f;
            float dmg = Progress.Damage * multiplier * power * (crit ? 1.5f : 1f) * Random.Range(0.92f, 1.08f);
            return (dmg, crit);
        }

        protected TrainingTarget NearestTargetAhead(float range)
        {
            TrainingTarget best = null;
            float bestD = range;
            foreach (var t in TrainingTarget.All)
            {
                if (!t.IsAlive) continue;
                var to = t.AimPoint - Rig.Head.position;
                float d = to.magnitude;
                if (d < bestD && Vector3.Angle(Rig.Head.forward, to) < 45f) { best = t; bestD = d; }
            }
            return best;
        }

        protected static void DestroySafe(Object o)
        {
            if (o != null) Destroy(o);
        }
    }
}
