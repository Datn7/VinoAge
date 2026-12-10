using UnityEngine;
using VinoAge.Gameplay;

namespace VinoAge.World
{
    /// <summary>Glowing rings that mark champions (gold) and raid bosses (red) from afar.</summary>
    public class RankAura : MonoBehaviour
    {
        int rank;
        float height, next;
        TrainingTarget target;

        public void Init(int monsterRank, float labelHeight)
        {
            rank = monsterRank;
            height = labelHeight;
            target = GetComponent<TrainingTarget>();
        }

        void Update()
        {
            if (Time.time < next || target == null || !target.IsAlive) return;
            next = Time.time + (rank == 2 ? 0.9f : 1.4f);
            var c = rank == 2 ? new Color(1f, 0.25f, 0.2f) : new Color(1f, 0.8f, 0.3f);
            CombatFx.Ring(transform.position + Vector3.up * 0.08f, c, rank == 2 ? height * 0.6f : height * 0.45f, 1f, rank == 2 ? 0.08f : 0.05f);
            if (rank == 2) CombatFx.Burst(transform.position + Vector3.up * height * 0.5f, c, 6, 0.8f, 0.08f, 1f, -0.3f);
        }
    }
}
