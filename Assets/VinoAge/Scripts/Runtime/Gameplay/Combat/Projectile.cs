using System;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>Moving sphere-cast projectile (bolts, arrows). Add to any visual object.</summary>
    public class Projectile : MonoBehaviour
    {
        public Vector3 velocity;
        public float gravity;
        public float radius = 0.08f;
        public float damage = 10f;
        public bool pierce;
        public float maxLifetime = 4f;
        public Transform ignoreRoot;
        public Color impactColor = Color.white;
        /// <summary>Called on impact with anything (point). Used for AoE spells.</summary>
        public Action<Vector3> onImpact;
        public bool critical;

        readonly HashSet<TrainingTarget> hitTargets = new HashSet<TrainingTarget>();
        readonly RaycastHit[] buffer = new RaycastHit[16];
        float age;

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (age > maxLifetime) { Destroy(gameObject); return; }

            velocity += Vector3.down * gravity * dt;
            var step = velocity * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f)
            {
                int n = Physics.SphereCastNonAlloc(transform.position, radius, step / dist, buffer, dist, ~0,
                    QueryTriggerInteraction.Ignore);
                Array.Sort(buffer, 0, n, HitComparer.Instance);
                for (int i = 0; i < n; i++)
                {
                    var h = buffer[i];
                    if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                    var point = h.point == Vector3.zero ? transform.position : h.point;
                    var target = h.collider.GetComponentInParent<TrainingTarget>();
                    if (target != null)
                    {
                        if (!target.IsAlive || !hitTargets.Add(target)) continue;
                        target.TakeDamage(damage * UnityEngine.Random.Range(0.9f, 1.1f), point, critical);
                        if (pierce) continue;
                    }
                    Impact(point);
                    return;
                }
                transform.position += step;
                transform.rotation = Quaternion.LookRotation(velocity);
            }
        }

        void Impact(Vector3 point)
        {
            transform.position = point;
            CombatFx.Burst(point, impactColor, 10, 2f, 0.07f, 0.35f);
            onImpact?.Invoke(point);
            Destroy(gameObject);
        }

        class HitComparer : IComparer<RaycastHit>
        {
            public static readonly HitComparer Instance = new HitComparer();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }
    }
}
