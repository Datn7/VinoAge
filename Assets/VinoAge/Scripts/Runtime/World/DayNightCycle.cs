using UnityEngine;

namespace VinoAge.World
{
    /// <summary>
    /// Moves the sun through the day and blends light, ambient, fog and sky exposure.
    /// Cheap enough for Quest: one directional light, no realtime GI updates.
    /// The time is a plain float so a server can later sync it to everyone.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        public Light sun;
        [Tooltip("Procedural skybox material; a runtime copy is used so the asset is never modified.")]
        public Material daySky;
        [Range(0, 24)] public float timeOfDay = 10f;
        [Tooltip("Real minutes per in-game day. 0 = time stands still.")]
        public float dayLengthMinutes = 40f;
        [Tooltip("Compass direction the sun rises from (degrees).")]
        public float sunYaw = -35f;
        [Range(0, 80)] public float maxSunPitch = 62f;

        public Color noonLight = new Color(1f, 0.95f, 0.86f);
        public Color sunsetLight = new Color(1f, 0.55f, 0.3f);
        public Color noonFog = new Color(0.68f, 0.72f, 0.78f);
        public Color sunsetFog = new Color(0.78f, 0.55f, 0.42f);
        public Color nightFog = new Color(0.06f, 0.08f, 0.13f);
        public Color daySkyAmbient = new Color(0.55f, 0.62f, 0.75f);
        public Color nightSkyAmbient = new Color(0.1f, 0.13f, 0.22f);
        public float noonIntensity = 1.25f;

        Material skyInstance;
        Color equator0, ground0;

        void Start()
        {
            if (sun == null) sun = RenderSettings.sun;
            if (daySky != null)
            {
                skyInstance = new Material(daySky);
                RenderSettings.skybox = skyInstance;
            }
            equator0 = RenderSettings.ambientEquatorColor;
            ground0 = RenderSettings.ambientGroundColor;
            Apply();
        }

        void OnDestroy()
        {
            if (skyInstance != null) Destroy(skyInstance);
        }

        void Update()
        {
            if (dayLengthMinutes > 0f) timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * 24f / (dayLengthMinutes * 60f), 24f);
            Apply();
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        void Apply()
        {
            if (sun == null) return;
            // 6:00 sunrise, 12:00 noon, 18:00 sunset
            float angle = (timeOfDay - 6f) / 12f * Mathf.PI;        // 0..π during the day
            float elevation = Mathf.Sin(angle);                     // -1..1
            float pitch = elevation * maxSunPitch;
            float yaw = sunYaw + (timeOfDay - 12f) / 12f * 150f;
            sun.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

            float day = Smooth(-0.08f, 0.25f, elevation);            // 0 night .. 1 day
            float golden = Smooth(0.45f, 0.05f, elevation) * Smooth(-0.1f, 0.05f, elevation);
            sun.intensity = noonIntensity * day;
            sun.color = Color.Lerp(noonLight, sunsetLight, golden);
            sun.enabled = day > 0.01f;

            RenderSettings.ambientSkyColor = Color.Lerp(nightSkyAmbient, daySkyAmbient, day);
            RenderSettings.ambientEquatorColor = Color.Lerp(nightSkyAmbient * 0.8f, equator0, day) + sunsetLight * golden * 0.15f;
            RenderSettings.ambientGroundColor = Color.Lerp(ground0 * 0.35f, ground0, day);
            var fog = Color.Lerp(nightFog, noonFog, day);
            RenderSettings.fogColor = Color.Lerp(fog, sunsetFog, golden * 0.7f);
            if (skyInstance != null && skyInstance.HasProperty("_Exposure"))
                skyInstance.SetFloat("_Exposure", Mathf.Lerp(0.12f, 1.25f, day));
            // the sky below the horizon shows past the far clip (e.g. from a mountain top): keep it the haze colour
            if (skyInstance != null && skyInstance.HasProperty("_GroundColor"))
                skyInstance.SetColor("_GroundColor", RenderSettings.fogColor * 0.9f);
        }
    }
}
