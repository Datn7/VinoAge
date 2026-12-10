using System.Collections;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Archer profession. Bow in the left hand; the right hand draws.
    ///   Thorn Arrow    : hold right trigger near the bow, pull back, release. Power = draw length.
    ///   Piercing Shot  : keep a full draw for 1 s (arrow glows gold) → pierces, double damage.
    ///   Rain of Thorns : release while aiming above 45° → arrows rain 12 m ahead.
    /// </summary>
    public class ThornstalkerBehaviour : ProfessionBehaviour
    {
        public override ProfessionId Profession => ProfessionId.Thornstalker;

        public float grabRadius = 0.3f;
        public float fullDrawLength = 0.55f;
        public float chargeTime = 1f;

        static readonly Color ArrowColor = new Color(0.6f, 0.9f, 0.4f);
        static readonly Color ChargedColor = new Color(1f, 0.8f, 0.3f);

        GameObject bow, nocked;
        BowVisual bowVisual;
        bool drawing, charged;
        float draw, fullDrawTime;
        Renderer[] nockedRenderers;
        MaterialPropertyBlock mpb;

        Vector3 Aim => drawing
            ? (Rig.Left.Position - Rig.Right.Position).normalized
            : Rig.HeadForwardFlat;

        protected override void OnEquip()
        {
            bow = Rig.Equip(Rig.bowPrefab, Rig.Left);
            bowVisual = bow != null ? bow.GetComponent<BowVisual>() : null;
            mpb = new MaterialPropertyBlock();
        }

        protected override void OnUnequip()
        {
            CancelDraw();
            DestroySafe(bow);
        }

        protected override void Update()
        {
            base.Update();
            var right = Rig.Right;

            if (!drawing && right.TriggerDown &&
                Vector3.Distance(right.Position, Rig.Left.Position) < grabRadius + fullDrawLength * 0.3f)
                StartDraw();

            if (drawing)
            {
                float dist = Vector3.Distance(right.Position, Rig.Left.Position);
                float newDraw = Mathf.Clamp01((dist - 0.12f) / fullDrawLength);
                if (Mathf.Abs(newDraw - draw) > 0.04f) right.Haptic(0.08f + 0.25f * newDraw, 0.02f);
                draw = newDraw;

                if (draw > 0.95f)
                {
                    fullDrawTime += Time.deltaTime;
                    if (!charged && fullDrawTime >= chargeTime && Rig.IsUnlocked(Skill(1)))
                    {
                        charged = true;
                        SetNockedColor(ChargedColor);
                        right.Haptic(0.7f, 0.1f);
                        CombatFx.Sound("charge", right.Position, 0.6f);
                    }
                }
                else fullDrawTime = 0;

                if (right.TriggerUp) Release();
            }
        }

        void LateUpdate()
        {
            if (bow == null) return;
            var aim = Aim;
            var up = Vector3.ProjectOnPlane(Rig.Left.transform.forward, aim);
            if (up.sqrMagnitude < 0.01f) up = Vector3.up;
            bow.transform.rotation = Quaternion.LookRotation(aim, up);

            if (bowVisual != null) bowVisual.SetString(drawing ? Rig.Right.Position : (Vector3?)null);
            if (nocked != null)
            {
                nocked.transform.position = Rig.Right.Position;
                nocked.transform.rotation = Quaternion.LookRotation(aim, up);
            }
        }

        void StartDraw()
        {
            drawing = true;
            charged = false;
            draw = 0;
            fullDrawTime = 0;
            if (Rig.arrowPrefab != null)
            {
                nocked = Instantiate(Rig.arrowPrefab);
                foreach (var c in nocked.GetComponentsInChildren<Collider>()) Destroy(c);
                nockedRenderers = nocked.GetComponentsInChildren<Renderer>();
            }
            Rig.Right.Haptic(0.3f, 0.04f);
        }

        void CancelDraw()
        {
            drawing = false;
            charged = false;
            DestroySafe(nocked);
            nocked = null;
            if (bowVisual != null) bowVisual.SetString(null);
        }

        void Release()
        {
            var aim = Aim;
            var from = Rig.Right.Position;
            float power = draw;
            bool wasCharged = charged;
            CancelDraw();
            if (power < 0.15f) return;

            if (aim.y > 0.707f && Rig.TryUseSkill(Skill(2)))
            {
                RainOfThorns(from, aim);
                return;
            }
            if (wasCharged && Rig.TryUseSkill(Skill(1)))
            {
                Shoot(from, aim, 1f, Skill(1).damageMultiplier, pierce: true);
                return;
            }
            if (Rig.TryUseSkill(Skill(0)))
                Shoot(from, aim, power, Skill(0).damageMultiplier, pierce: false);
        }

        void Shoot(Vector3 from, Vector3 dir, float power, float multiplier, bool pierce)
        {
            float speed = 15f + 35f * power;
            float dmg = Progress.Damage * multiplier * (0.4f + 0.6f * power);
            var p = Rig.Launch(Rig.arrowPrefab, from + dir * 0.1f, dir * speed, dmg);
            p.gravity = 4f;
            p.radius = 0.05f;
            p.pierce = pierce;
            p.critical = pierce;
            p.impactColor = pierce ? ChargedColor : ArrowColor;
            if (pierce) TintAll(p.gameObject, ChargedColor);
            CombatFx.Sound("arrow", from, 0.8f);
            Rig.Right.Haptic(0.6f * power + 0.2f, 0.08f);
            Rig.Left.Haptic(0.4f * power + 0.1f, 0.08f);
        }

        void RainOfThorns(Vector3 from, Vector3 aim)
        {
            var up = Rig.Launch(Rig.arrowPrefab, from + aim * 0.1f, aim * 35f, 0f);
            up.maxLifetime = 0.8f;
            var flat = aim;
            flat.y = 0;
            flat = flat.sqrMagnitude < 0.001f ? Rig.HeadForwardFlat : flat.normalized;
            var center = Rig.FeetPosition + flat * 12f;
            StartCoroutine(RainRoutine(center, Progress.Damage * Skill(2).damageMultiplier));
            CombatFx.Sound("arrow", from);
            Rig.Right.Haptic(0.8f, 0.1f);
        }

        IEnumerator RainRoutine(Vector3 center, float damagePerWave)
        {
            CombatFx.Ring(center + Vector3.up * 0.05f, ArrowColor * 0.7f, 3.5f, 0.8f, 0.02f);
            yield return new WaitForSeconds(0.8f);
            for (int wave = 0; wave < 3; wave++)
            {
                for (int i = 0; i < 8; i++)
                {
                    var off = Random.insideUnitCircle * 3.2f;
                    var start = center + new Vector3(off.x, 9f, off.y);
                    var a = Rig.Launch(Rig.arrowPrefab, start, new Vector3(0, -28f, 0) + Random.insideUnitSphere, 0f);
                    a.maxLifetime = 0.6f;
                    a.impactColor = ArrowColor;
                }
                yield return new WaitForSeconds(0.3f);
                CombatUtil.DamageSphere(center + Vector3.up, 3.5f, damagePerWave);
                CombatFx.Sound("hit", center, 0.6f);
            }
        }

        void SetNockedColor(Color c)
        {
            if (nockedRenderers == null) return;
            foreach (var r in nockedRenderers)
            {
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_EmissionColor", c * 0.8f);
                r.SetPropertyBlock(mpb);
            }
        }

        void TintAll(GameObject go, Color c)
        {
            var block = new MaterialPropertyBlock();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.GetPropertyBlock(block);
                block.SetColor("_BaseColor", c);
                r.SetPropertyBlock(block);
            }
        }

        protected override void DebugCast(int i)
        {
            var dir = Rig.Head.forward;
            var from = Rig.Head.position + dir * 0.3f + Vector3.down * 0.15f;
            if (i == 0 && Rig.TryUseSkill(Skill(0))) Shoot(from, dir, 1f, 1f, false);
            else if (i == 1 && Rig.TryUseSkill(Skill(1))) Shoot(from, dir, 1f, Skill(1).damageMultiplier, true);
            else if (i == 2 && Rig.TryUseSkill(Skill(2))) RainOfThorns(from, (dir + Vector3.up * 2f).normalized);
        }
    }
}
