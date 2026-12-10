using UnityEngine;

namespace VinoAge.Core
{
    /// <summary>Fire-like flicker for a point light.</summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        public float baseIntensity = 2.5f;
        public float amount = 0.6f;
        public float speed = 6f;

        Light lightSource;
        float seed;

        void Awake()
        {
            lightSource = GetComponent<Light>();
            seed = Random.value * 100f;
        }

        void Update()
        {
            float n = Mathf.PerlinNoise(seed, Time.time * speed) - 0.5f;
            lightSource.intensity = baseIntensity + n * 2f * amount;
        }
    }
}
