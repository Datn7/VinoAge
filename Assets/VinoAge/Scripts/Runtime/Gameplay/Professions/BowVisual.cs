using UnityEngine;

namespace VinoAge.Gameplay
{
    /// <summary>Draws the bow string: straight at rest, pulled to the hand while drawing.</summary>
    [RequireComponent(typeof(LineRenderer))]
    public class BowVisual : MonoBehaviour
    {
        public Transform topTip;
        public Transform bottomTip;

        LineRenderer line;

        void Awake()
        {
            line = GetComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 3;
            SetString(null);
        }

        public void SetString(Vector3? pulledTo)
        {
            if (line == null || topTip == null || bottomTip == null) return;
            var a = topTip.position;
            var b = bottomTip.position;
            line.SetPosition(0, a);
            line.SetPosition(1, pulledTo ?? (a + b) * 0.5f);
            line.SetPosition(2, b);
        }

        void LateUpdate()
        {
            // keep the resting string attached while the bow moves
            if (line != null && Vector3.Distance(line.GetPosition(1), (topTip.position + bottomTip.position) * 0.5f) < 0.02f)
                SetString(null);
        }
    }
}
