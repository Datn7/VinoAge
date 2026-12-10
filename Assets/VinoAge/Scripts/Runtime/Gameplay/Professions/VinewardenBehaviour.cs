using System.Collections;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Melee profession. Sword in the right hand.
    ///   Blade Strike  : any swing that connects; damage scales with tip speed.
    ///   Crimson Arc   : fast sideways slash (≥ arcSpeed) → cone hit in front.
    ///   Earthsplitter : fast downward chop (≥ chopSpeed) → shockwave line forward.
    /// </summary>
    public class VinewardenBehaviour : ProfessionBehaviour
    {
        public override ProfessionId Profession => ProfessionId.Vinewarden;

        public float arcSpeed = 4f;
        public float chopSpeed = 4f;

        static readonly Color ArcColor = new Color(1f, 0.25f, 0.3f);
        static readonly Color QuakeColor = new Color(1f, 0.6f, 0.25f);

        GameObject sword;
        MeleeWeapon melee;

        protected override void OnEquip()
        {
            sword = Rig.Equip(Rig.swordPrefab, Rig.Right);
            melee = sword != null ? sword.GetComponentInChildren<MeleeWeapon>() : null;
            if (melee != null) melee.Hit += OnSwordHit;
        }

        protected override void OnUnequip()
        {
            if (melee != null) melee.Hit -= OnSwordHit;
            DestroySafe(sword);
        }

        void OnSwordHit(TrainingTarget target, Vector3 point, float tipSpeed)
        {
            var (dmg, crit) = SwingDamage(tipSpeed, Skill(0).damageMultiplier);
            target.TakeDamage(dmg, point, crit);
            Rig.Right.Haptic(crit ? 0.9f : 0.5f, crit ? 0.12f : 0.06f);
        }

        protected override void Update()
        {
            base.Update();
            var m = Rig.Right.DetectMotion(Mathf.Min(arcSpeed, chopSpeed), Rig.HeadForwardLocal);
            if (m == HandMotion.Sideways && Rig.Right.Speed >= arcSpeed) CrimsonArc();
            else if (m == HandMotion.Down && Rig.Right.Speed >= chopSpeed) Earthsplitter();
        }

        void CrimsonArc()
        {
            var s = Skill(1);
            if (!Rig.TryUseSkill(s)) return;
            var feet = Rig.FeetPosition;
            var fwd = Rig.HeadForwardFlat;
            CombatUtil.DamageSphere(feet + Vector3.up, 3.5f, Progress.Damage * s.damageMultiplier, t =>
            {
                var to = t.transform.position - feet;
                to.y = 0;
                return to.sqrMagnitude < 0.04f || Vector3.Angle(fwd, to) < 65f;
            });
            CombatFx.Ring(feet + Vector3.up * 1.1f, ArcColor, 3.5f, 0.35f, 0.03f);
            CombatFx.Burst(Rig.Right.Position, ArcColor, 25, 4f, 0.1f, 0.5f, 0f);
            CombatFx.Sound("slash", Rig.Right.Position);
            Rig.Right.Haptic(1f, 0.15f);
        }

        void Earthsplitter()
        {
            var s = Skill(2);
            if (!Rig.TryUseSkill(s)) return;
            var feet = Rig.FeetPosition;
            var fwd = Rig.HeadForwardFlat;
            var right = Vector3.Cross(Vector3.up, fwd);
            CombatUtil.DamageSphere(feet + fwd * 3.75f, 4.5f, Progress.Damage * s.damageMultiplier, t =>
            {
                var to = t.transform.position - feet;
                float along = Vector3.Dot(to, fwd);
                return along > -0.3f && along < 7.5f && Mathf.Abs(Vector3.Dot(to, right)) < 1.6f;
            });
            StartCoroutine(QuakeFx(feet, fwd));
            CombatFx.Sound("boom", feet + fwd * 2f);
            Rig.Right.Haptic(1f, 0.25f);
            Rig.Left.Haptic(0.6f, 0.25f);
        }

        IEnumerator QuakeFx(Vector3 feet, Vector3 fwd)
        {
            for (float d = 0.8f; d <= 7.5f; d += 0.8f)
            {
                var p = feet + fwd * d + Vector3.up * 0.05f;
                CombatFx.Burst(p, QuakeColor, 10, 3f, 0.14f, 0.5f, 1.5f);
                CombatFx.Ring(p, QuakeColor, 0.7f, 0.3f, 0.03f);
                yield return new WaitForSeconds(0.035f);
            }
        }

        protected override void DebugCast(int i)
        {
            if (i == 0)
            {
                var t = NearestTargetAhead(3.5f);
                if (t != null) t.TakeDamage(SwingDamage(4f, 1f).Item1, t.AimPoint);
            }
            else if (i == 1) CrimsonArc();
            else Earthsplitter();
        }
    }
}
