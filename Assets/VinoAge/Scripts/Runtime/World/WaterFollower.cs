using UnityEngine;

namespace VinoAge.World
{
    /// <summary>One water plane that follows the viewer (snapped, so waves don't slide).</summary>
    public class WaterFollower : MonoBehaviour
    {
        public Transform viewer;
        public float height;
        public float snap = 16f;

        void Start()
        {
            if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
        }

        void LateUpdate()
        {
            if (viewer == null) return;
            var p = viewer.position;
            transform.position = new Vector3(Mathf.Round(p.x / snap) * snap, height, Mathf.Round(p.z / snap) * snap);
        }
    }
}
