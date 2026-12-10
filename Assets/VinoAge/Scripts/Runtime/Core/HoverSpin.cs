using UnityEngine;

namespace VinoAge.Core
{
    /// <summary>Slow spin + vertical bob, for floating crystals and pickups.</summary>
    public class HoverSpin : MonoBehaviour
    {
        public float degreesPerSecond = 25f;
        public float bobHeight = 0.08f;
        public float bobSpeed = 1.2f;

        Vector3 start;

        void Start() => start = transform.localPosition;

        void Update()
        {
            transform.Rotate(0f, degreesPerSecond * Time.deltaTime, 0f, Space.World);
            transform.localPosition = start + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobHeight);
        }
    }
}
