using UnityEngine;
using UnityEngine.XR;

namespace VinoAge.Gameplay
{
    public enum HandMotion { None, Down, Up, Sideways, Forward }

    /// <summary>
    /// One controller: position/velocity measured in XR-Origin space (so walking or turning with
    /// the thumbstick doesn't look like a swing), trigger state and haptics.
    /// </summary>
    public class TrackedHand
    {
        public readonly Transform transform;
        public readonly XRNode node;
        readonly Transform origin;

        const int History = 4;
        readonly Vector3[] positions = new Vector3[History];
        readonly float[] times = new float[History];
        int head, count;

        public Vector3 LocalVelocity { get; private set; }
        public Vector3 WorldVelocity => origin != null ? origin.TransformDirection(LocalVelocity) : LocalVelocity;
        public float Speed => LocalVelocity.magnitude;

        public bool Trigger { get; private set; }
        public bool TriggerDown { get; private set; }
        public bool TriggerUp { get; private set; }
        /// <summary>A / X pressed this frame.</summary>
        public bool PrimaryDown { get; private set; }
        /// <summary>B / Y pressed this frame.</summary>
        public bool SecondaryDown { get; private set; }
        /// <summary>Menu button (left controller) pressed this frame.</summary>
        public bool MenuDown { get; private set; }
        bool primary, secondary, menu;

        // gesture state: a gesture fires once, then re-arms when the hand slows down
        bool gestureArmed = true;
        public HandMotion LastMotion { get; private set; }
        public float LastMotionTime { get; private set; } = -10f;

        public TrackedHand(Transform t, XRNode node, Transform origin)
        {
            transform = t;
            this.node = node;
            this.origin = origin;
        }

        public Vector3 Position => transform.position;

        public void Tick()
        {
            var local = origin != null ? origin.InverseTransformPoint(transform.position) : transform.position;
            positions[head] = local;
            times[head] = Time.time;
            int oldest = count < History ? 0 : (head + 1) % History;
            float dt = Time.time - times[oldest];
            LocalVelocity = dt > 0.0001f ? (local - positions[oldest]) / dt : Vector3.zero;
            head = (head + 1) % History;
            count = Mathf.Min(count + 1, History);

            bool was = Trigger;
            var dev = InputDevices.GetDeviceAtXRNode(node);
            if (dev.isValid && dev.TryGetFeatureValue(CommonUsages.trigger, out float v))
                Trigger = was ? v > 0.35f : v > 0.65f;
            else
                Trigger = false;
            TriggerDown = Trigger && !was;
            TriggerUp = !Trigger && was;

            bool p = dev.isValid && dev.TryGetFeatureValue(CommonUsages.primaryButton, out bool pb) && pb;
            bool s = dev.isValid && dev.TryGetFeatureValue(CommonUsages.secondaryButton, out bool sb) && sb;
            bool m = dev.isValid && dev.TryGetFeatureValue(CommonUsages.menuButton, out bool mb) && mb;
            PrimaryDown = p && !primary;
            SecondaryDown = s && !secondary;
            MenuDown = m && !menu;
            primary = p; secondary = s; menu = m;
        }

        /// <summary>Debug/desktop: simulate the trigger.</summary>
        public void ForceTrigger(bool pressed)
        {
            bool was = Trigger;
            Trigger = pressed;
            TriggerDown = Trigger && !was;
            TriggerUp = !Trigger && was;
        }

        /// <summary>
        /// Classifies the current motion relative to where the player's head faces.
        /// Returns a motion only once per movement (re-arms below half the threshold).
        /// </summary>
        public HandMotion DetectMotion(float threshold, Vector3 headForwardLocal)
        {
            var v = LocalVelocity;
            float speed = v.magnitude;
            if (speed < threshold * 0.5f) gestureArmed = true;
            if (!gestureArmed || speed < threshold) return HandMotion.None;

            var fwd = headForwardLocal;
            fwd.y = 0;
            fwd = fwd.sqrMagnitude < 0.001f ? Vector3.forward : fwd.normalized;
            var right = Vector3.Cross(Vector3.up, fwd);
            float f = Vector3.Dot(v, fwd), r = Vector3.Dot(v, right), u = v.y;
            float horiz = Mathf.Sqrt(f * f + r * r);

            var m = HandMotion.None;
            if (u < 0 && -u > 1.2f * horiz) m = HandMotion.Down;
            else if (u > 0 && u > 1.2f * horiz) m = HandMotion.Up;
            else if (f > 0 && f > 1.5f * Mathf.Max(Mathf.Abs(u), Mathf.Abs(r))) m = HandMotion.Forward;
            else if (Mathf.Abs(r) > 1.3f * Mathf.Abs(u)) m = HandMotion.Sideways;

            if (m != HandMotion.None)
            {
                gestureArmed = false;
                LastMotion = m;
                LastMotionTime = Time.time;
            }
            return m;
        }

        public void Haptic(float amplitude, float duration)
        {
            var dev = InputDevices.GetDeviceAtXRNode(node);
            if (dev.isValid && dev.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                dev.SendHapticImpulse(0, Mathf.Clamp01(amplitude), duration);
        }
    }
}
