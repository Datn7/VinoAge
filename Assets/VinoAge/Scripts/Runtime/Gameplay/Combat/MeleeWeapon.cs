using System;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Swept-blade hit detection: every frame, rays are cast from where points along the blade
    /// were last frame to where they are now, so fast swings never pass through targets.
    /// Reports hits with the blade-tip speed (m/s) so damage can scale with swing strength.
    /// </summary>
    public class MeleeWeapon : MonoBehaviour
    {
        public Transform bladeBase;
        public Transform bladeTip;
        [Tooltip("Minimum tip speed (m/s) for a touch to count as a hit.")]
        public float minHitSpeed = 1.2f;
        [Tooltip("Seconds before the same target can be hit again.")]
        public float rehitDelay = 0.35f;
        public int samples = 5;

        /// <summary>(target, hit point, tip speed m/s)</summary>
        public event Action<TrainingTarget, Vector3, float> Hit;

        public float TipSpeed { get; private set; }

        Vector3[] prev;
        Vector3 prevTip;
        bool hasPrev;
        readonly RaycastHit[] buffer = new RaycastHit[16];
        readonly Dictionary<TrainingTarget, float> lastHit = new Dictionary<TrainingTarget, float>();

        void OnEnable() => hasPrev = false;

        void LateUpdate()
        {
            if (bladeBase == null || bladeTip == null) return;
            if (prev == null || prev.Length != samples) prev = new Vector3[samples];

            var tip = bladeTip.position;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            TipSpeed = hasPrev ? Vector3.Distance(tip, prevTip) / dt : 0f;

            // Large jumps = snap turn / teleport, not a swing.
            bool teleported = hasPrev && Vector3.Distance(tip, prevTip) > 0.8f;

            for (int i = 0; i < samples; i++)
            {
                var p = Vector3.Lerp(bladeBase.position, tip, i / (float)(samples - 1));
                if (hasPrev && !teleported && TipSpeed >= minHitSpeed) Sweep(prev[i], p);
                prev[i] = p;
            }
            prevTip = tip;
            hasPrev = true;
        }

        void Sweep(Vector3 from, Vector3 to)
        {
            var d = to - from;
            float len = d.magnitude;
            if (len < 0.0005f) return;
            int n = Physics.RaycastNonAlloc(from, d / len, buffer, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var target = buffer[i].collider.GetComponentInParent<TrainingTarget>();
                if (target == null || !target.IsAlive) continue;
                if (lastHit.TryGetValue(target, out var t) && Time.time - t < rehitDelay) continue;
                lastHit[target] = Time.time;
                Hit?.Invoke(target, buffer[i].point, TipSpeed);
            }
        }
    }
}
