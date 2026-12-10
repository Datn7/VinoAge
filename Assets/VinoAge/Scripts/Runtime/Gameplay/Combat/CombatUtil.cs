using System;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    public static class CombatUtil
    {
        static readonly Collider[] overlapBuffer = new Collider[128];
        static readonly HashSet<TrainingTarget> seen = new HashSet<TrainingTarget>();

        /// <summary>All living targets whose colliders touch the sphere, optionally filtered.</summary>
        public static List<TrainingTarget> TargetsInSphere(Vector3 center, float radius,
            Func<TrainingTarget, bool> filter = null)
        {
            var result = new List<TrainingTarget>();
            seen.Clear();
            int n = Physics.OverlapSphereNonAlloc(center, radius, overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var t = overlapBuffer[i].GetComponentInParent<TrainingTarget>();
                if (t == null || !t.IsAlive || !seen.Add(t)) continue;
                if (filter == null || filter(t)) result.Add(t);
            }
            return result;
        }

        /// <summary>Damages every target in the sphere. Returns how many were hit.</summary>
        public static int DamageSphere(Vector3 center, float radius, float damage, Func<TrainingTarget, bool> filter = null)
        {
            var targets = TargetsInSphere(center, radius, filter);
            foreach (var t in targets)
                t.TakeDamage(damage * UnityEngine.Random.Range(0.9f, 1.1f), t.AimPoint);
            return targets.Count;
        }

        /// <summary>Point on the ground the player is looking at (or maxDistance ahead).</summary>
        public static Vector3 GroundPointAhead(Transform head, float maxDistance, Transform ignoreRoot)
        {
            var hits = Physics.RaycastAll(head.position, head.forward, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                if (ignoreRoot != null && h.collider.transform.IsChildOf(ignoreRoot)) continue;
                return h.point;
            }
            var flat = head.forward;
            flat.y = 0;
            flat = flat.sqrMagnitude < 0.001f ? Vector3.forward : flat.normalized;
            var p = head.position + flat * (maxDistance * 0.6f);
            p.y = 0;
            return p;
        }
    }
}
