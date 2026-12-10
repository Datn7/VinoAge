using System.Collections;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Caster profession. Staff in the right hand, focus orb in the left.
    ///   Wine Bolt      : push/punch either hand forward → bolt in that direction.
    ///   Grape Nova     : slam BOTH hands down together → blast around you.
    ///   Crimson Meteor : raise BOTH hands up fast → meteor where you look.
    /// The staff can also be swung for weak melee hits.
    /// </summary>
    public class QvevriMysticBehaviour : ProfessionBehaviour
    {
        public override ProfessionId Profession => ProfessionId.QvevriMystic;

        public float gestureSpeed = 2.2f;
        [Tooltip("Max seconds between the two hands for a two-hand gesture.")]
        public float twoHandWindow = 0.3f;
        public float boltSpeed = 16f;

        static readonly Color BoltColor = new Color(0.9f, 0.2f, 0.45f);
        static readonly Color NovaColor = new Color(0.7f, 0.3f, 1f);
        static readonly Color MeteorColor = new Color(1f, 0.35f, 0.2f);

        GameObject staff, orb;
        MeleeWeapon melee;
        float leftDown = -10, rightDown = -10, leftUp = -10, rightUp = -10;

        protected override void OnEquip()
        {
            staff = Rig.Equip(Rig.staffPrefab, Rig.Right);
            orb = Rig.Equip(Rig.focusOrbPrefab, Rig.Left);
            melee = staff != null ? staff.GetComponentInChildren<MeleeWeapon>() : null;
            if (melee != null) melee.Hit += OnStaffHit;
        }

        protected override void OnUnequip()
        {
            if (melee != null) melee.Hit -= OnStaffHit;
            DestroySafe(staff);
            DestroySafe(orb);
        }

        void OnStaffHit(TrainingTarget target, Vector3 point, float tipSpeed)
        {
            var (dmg, crit) = SwingDamage(tipSpeed, 0.45f);
            target.TakeDamage(dmg, point, crit);
            Rig.Right.Haptic(0.4f, 0.05f);
        }

        protected override void Update()
        {
            base.Update();
            var fwd = Rig.HeadForwardLocal;
            HandleHand(Rig.Left, Rig.Left.DetectMotion(gestureSpeed, fwd), ref leftDown, ref leftUp);
            HandleHand(Rig.Right, Rig.Right.DetectMotion(gestureSpeed, fwd), ref rightDown, ref rightUp);

            if (Mathf.Abs(leftDown - rightDown) < twoHandWindow)
            {
                leftDown = rightDown = -10;
                GrapeNova();
            }
            if (Mathf.Abs(leftUp - rightUp) < twoHandWindow)
            {
                leftUp = rightUp = -10;
                CrimsonMeteor();
            }
        }

        void HandleHand(TrackedHand hand, HandMotion m, ref float downTime, ref float upTime)
        {
            switch (m)
            {
                case HandMotion.Forward:
                    var dir = (hand.WorldVelocity.normalized + Rig.Head.forward).normalized;
                    WineBolt(hand, dir);
                    break;
                case HandMotion.Down: downTime = Time.time; break;
                case HandMotion.Up: upTime = Time.time; break;
            }
        }

        void WineBolt(TrackedHand hand, Vector3 dir)
        {
            var s = Skill(0);
            if (!Rig.TryUseSkill(s)) return;
            var p = Rig.Launch(Rig.boltPrefab, hand.Position + dir * 0.15f, dir * boltSpeed, Progress.Damage * s.damageMultiplier);
            p.radius = 0.15f;
            p.impactColor = BoltColor;
            CombatFx.Sound("cast", hand.Position, 0.7f);
            hand.Haptic(0.5f, 0.08f);
        }

        void GrapeNova()
        {
            var s = Skill(1);
            if (!Rig.TryUseSkill(s)) return;
            var feet = Rig.FeetPosition;
            CombatUtil.DamageSphere(feet + Vector3.up, 4.5f, Progress.Damage * s.damageMultiplier);
            CombatFx.Ring(feet + Vector3.up * 0.1f, NovaColor, 4.5f, 0.5f, 0.05f);
            CombatFx.Ring(feet + Vector3.up * 0.8f, NovaColor, 3.5f, 0.4f, 0.03f);
            CombatFx.Burst(feet + Vector3.up * 0.3f, NovaColor, 50, 6f, 0.12f, 0.6f, 0f);
            CombatFx.Sound("boom", feet);
            Rig.Left.Haptic(1f, 0.2f);
            Rig.Right.Haptic(1f, 0.2f);
        }

        void CrimsonMeteor()
        {
            var s = Skill(2);
            if (!Rig.TryUseSkill(s)) return;
            var target = CombatUtil.GroundPointAhead(Rig.Head, 20f, Rig.Origin);
            StartCoroutine(MeteorRoutine(target, Progress.Damage * s.damageMultiplier));
            Rig.Left.Haptic(0.7f, 0.15f);
            Rig.Right.Haptic(0.7f, 0.15f);
        }

        IEnumerator MeteorRoutine(Vector3 target, float damage)
        {
            CombatFx.Ring(target + Vector3.up * 0.05f, MeteorColor * 0.6f, 3.5f, 0.7f, 0.02f);
            CombatFx.Sound("cast", Rig.Head.position);
            var start = target + new Vector3(2f, 14f, -2f);
            var meteor = Rig.meteorPrefab != null ? Instantiate(Rig.meteorPrefab, start, Quaternion.identity) : null;
            const float fall = 0.7f;
            for (float t = 0; t < fall; t += Time.deltaTime)
            {
                if (meteor != null) meteor.transform.position = Vector3.Lerp(start, target, (t / fall) * (t / fall));
                yield return null;
            }
            if (meteor != null) Destroy(meteor);
            CombatUtil.DamageSphere(target + Vector3.up * 0.5f, 3.5f, damage);
            CombatFx.Ring(target + Vector3.up * 0.1f, MeteorColor, 3.5f, 0.6f, 0.08f);
            CombatFx.Burst(target + Vector3.up * 0.3f, MeteorColor, 70, 7f, 0.18f, 0.9f, 1.2f);
            CombatFx.Sound("boom", target, 1f);
        }

        protected override void DebugCast(int i)
        {
            if (i == 0) WineBolt(Rig.Right, Rig.Head.forward);
            else if (i == 1) GrapeNova();
            else CrimsonMeteor();
        }
    }
}
