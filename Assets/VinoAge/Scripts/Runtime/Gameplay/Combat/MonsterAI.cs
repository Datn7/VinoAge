using System.Collections;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Simple open-world monster brain on top of a <see cref="TrainingTarget"/>:
    /// wanders around its home, chases the player (aggressive types on sight, passive ones when hit),
    /// attacks in melee, gives up and walks home (healing) when pulled too far from its ground,
    /// and respawns at home after dying.
    /// Ground height comes from a delegate so this works with any terrain system.
    /// </summary>
    [RequireComponent(typeof(TrainingTarget))]
    public class MonsterAI : MonoBehaviour
    {
        public bool aggressive;
        public float walkSpeed = 1.1f;
        public float runSpeed = 3f;
        public float aggroRange = 9f;
        public float attackRange = 1.8f;
        public float attackInterval = 1.8f;
        [Tooltip("How far from home it follows the player before giving up.")]
        public float leash = 45f;
        public float wanderRadius = 12f;

        /// <summary>Ground height at a world position (false = unknown, keep current height).</summary>
        public System.Func<Vector3, (bool ok, float y)> groundHeight;
        /// <summary>Is a world position walkable (e.g. not under water)?</summary>
        public System.Func<Vector3, bool> walkable;

        enum State { Idle, Wander, Chase, Return }

        TrainingTarget target;
        Transform visual;
        Vector3 home, wanderTo;
        State state;
        float nextDecision, nextAttack, stepPhase;
        bool moving;

        public bool IsHunting => state == State.Chase;

        /// <summary>Monsters of the same kind nearby join a fight (social monsters).</summary>
        public float socialRange = 12f;
        static readonly System.Collections.Generic.List<MonsterAI> all = new System.Collections.Generic.List<MonsterAI>();
        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        void Awake()
        {
            target = GetComponent<TrainingTarget>();
            target.Damaged += OnDamaged;
            target.Respawning += OnRespawning;
            target.respawnSeconds = 25f;
        }

        public void Init(Vector3 homePosition, float leashRadius, bool isAggressive, float speed)
        {
            home = homePosition;
            leash = leashRadius;
            aggressive = isAggressive;
            runSpeed = speed;
            walkSpeed = speed * 0.38f;
            wanderRadius = Mathf.Min(14f, leashRadius * 0.5f);
            visual = transform.Find("Visual");
            nextDecision = Time.time + Random.Range(0.5f, 5f);
        }

        void OnDamaged(float amount)
        {
            if (state == State.Return) return;
            bool wasChasing = state == State.Chase;
            state = State.Chase; // anything fights back
            if (wasChasing || target.rank == 2) return;
            foreach (var other in all)
            {
                if (other == this || other.state == State.Chase || other.state == State.Return || !other.target.IsAlive) continue;
                if (other.target.typeName != target.typeName) continue;
                if ((other.transform.position - transform.position).sqrMagnitude > socialRange * socialRange) continue;
                other.state = State.Chase;
                CombatFx.Text("!", other.target.AimPoint + Vector3.up * 0.9f, new Color(1f, 0.6f, 0.3f), 80, 0.7f, 0.3f);
            }
        }

        void OnRespawning()
        {
            state = State.Idle;
            transform.position = Grounded(home);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        void Update()
        {
            moving = false;
            if (!target.IsAlive) return;
            var progress = PlayerProgress.Instance;
            var rig = PlayerRig.Instance;
            bool playerOk = progress != null && rig != null && !progress.IsDead;
            Vector3 player = playerOk ? rig.FeetPosition : Vector3.zero;
            float dist = playerOk ? Flat(player - transform.position).magnitude : float.MaxValue;
            float fromHome = Flat(transform.position - home).magnitude;

            switch (state)
            {
                case State.Idle:
                case State.Wander:
                    if (aggressive && playerOk && dist < aggroRange && Flat(player - home).magnitude < leash)
                    {
                        state = State.Chase;
                        CombatFx.Text("!", target.AimPoint + Vector3.up * 0.9f, new Color(1f, 0.35f, 0.3f), 90, 0.8f, 0.3f);
                        break;
                    }
                    if (Time.time >= nextDecision)
                    {
                        nextDecision = Time.time + Random.Range(4f, 10f);
                        var c = Random.insideUnitCircle * wanderRadius;
                        var want = home + new Vector3(c.x, 0, c.y);
                        if (walkable == null || walkable(want)) { wanderTo = want; state = State.Wander; }
                    }
                    if (state == State.Wander && !MoveTo(wanderTo, walkSpeed, 0.5f)) state = State.Idle;
                    break;

                case State.Chase:
                    if (!playerOk || fromHome > leash || dist > Mathf.Max(aggroRange * 4f, 70f)) // archers & mages hit from afar
                    {
                        state = State.Return;
                        break;
                    }
                    if (dist > attackRange * 0.85f) MoveTo(player, runSpeed, attackRange * 0.8f);
                    else Face(player);
                    if (dist <= attackRange && Time.time >= nextAttack)
                    {
                        nextAttack = Time.time + attackInterval;
                        StartCoroutine(Attack(progress, rig));
                    }
                    break;

                case State.Return:
                    target.HealFull();
                    if (!MoveTo(home, runSpeed * 1.2f, 1.5f))
                    {
                        state = State.Idle;
                        nextDecision = Time.time + Random.Range(2f, 5f);
                    }
                    break;
            }
            Animate();
        }

        IEnumerator Attack(PlayerProgress progress, PlayerRig rig)
        {
            // wind-up lunge, then the hit lands if the player is still in reach
            if (visual != null)
            {
                for (float t = 0; t < 0.22f; t += Time.deltaTime)
                {
                    visual.localPosition = Vector3.forward * Mathf.Sin(t / 0.22f * Mathf.PI) * 0.35f;
                    yield return null;
                }
                visual.localPosition = Vector3.zero;
            }
            if (!target.IsAlive || progress == null || progress.IsDead || rig == null) yield break;
            if (Flat(rig.FeetPosition - transform.position).magnitude > attackRange * 1.25f) yield break;
            float rankMult = target.rank == 2 ? 2.2f : target.rank == 1 ? 1.4f : 1f;
            progress.TakeDamage(LevelTable.MonsterDamage(target.level, progress.Level) * rankMult * Random.Range(0.85f, 1.15f),
                target.displayName, target.level);
            CombatFx.Sound("hit", rig.Head.position, 0.6f);
        }

        /// <summary>Walks toward a point. Returns false once within <paramref name="stopAt"/> meters.</summary>
        bool MoveTo(Vector3 to, float speed, float stopAt)
        {
            var d = Flat(to - transform.position);
            float len = d.magnitude;
            if (len <= stopAt) return false;
            var step = d / len * Mathf.Min(len - stopAt * 0.5f, speed * Time.deltaTime);
            var next = Grounded(transform.position + step);
            if (walkable != null && !walkable(next) && state != State.Return) return false; // don't wade into lakes
            transform.position = next;
            Face(to);
            moving = true;
            return true;
        }

        void Face(Vector3 to)
        {
            var d = Flat(to - transform.position);
            if (d.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(d), Time.deltaTime * 6f);
        }

        Vector3 Grounded(Vector3 p)
        {
            if (groundHeight != null)
            {
                var (ok, y) = groundHeight(p);
                if (ok) p.y = y;
            }
            return p;
        }

        void Animate()
        {
            if (visual == null) return;
            // a little bob while moving; placeholder for real walk animations
            if (moving)
            {
                stepPhase += Time.deltaTime * (state == State.Wander ? 7f : 13f);
                visual.localPosition = new Vector3(0, Mathf.Abs(Mathf.Sin(stepPhase)) * 0.07f, 0);
            }
            else if (stepPhase != 0f)
            {
                stepPhase = 0f;
                visual.localPosition = Vector3.zero;
            }
        }
    }
}
