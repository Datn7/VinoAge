using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VinoAge.UI;

namespace VinoAge.Gameplay
{
    /// <summary>
    /// Runtime effects built from code: particle bursts, expanding rings, floating text, sounds.
    /// Sounds load from Resources/SFX/&lt;name&gt; (replace the .wav files to change them).
    /// </summary>
    public class CombatFx : MonoBehaviour
    {
        public static CombatFx Instance { get; private set; }

        [Tooltip("Additive, vertex-colored particle material (URP Particles/Unlit).")]
        public Material particleMaterial;
        [Tooltip("Additive unlit material used for rings and shockwaves.")]
        public Material ringMaterial;

        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static Transform cam;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        static Transform Cam
        {
            get
            {
                if (cam == null && Camera.main != null) cam = Camera.main.transform;
                return cam;
            }
        }

        // ------------------------------------------------------------------ audio
        public static void Sound(string name, Vector3 pos, float volume = 1f)
        {
            if (!clips.TryGetValue(name, out var clip))
            {
                clip = Resources.Load<AudioClip>("SFX/" + name);
                clips[name] = clip;
            }
            if (clip != null) AudioSource.PlayClipAtPoint(clip, pos, volume);
        }

        // ------------------------------------------------------------------ particles
        public static void Burst(Vector3 pos, Color color, int count = 20, float speed = 3f, float size = 0.12f,
            float life = 0.6f, float gravity = 0.5f)
        {
            if (Instance == null) return;
            var go = new GameObject("FX Burst");
            go.SetActive(false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.duration = 0.1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var emission = ps.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Instance.particleMaterial;
            go.SetActive(true);
            ps.Play();
        }

        // ------------------------------------------------------------------ rings / shockwaves
        public static void Ring(Vector3 pos, Color color, float radius, float duration = 0.5f, float thickness = 0.04f)
        {
            if (Instance == null) return;
            Instance.StartCoroutine(RingRoutine(pos, color, radius, duration, thickness));
        }

        static IEnumerator RingRoutine(Vector3 pos, Color color, float radius, float duration, float thickness)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "FX Ring";
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Instance.ringMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var mpb = new MaterialPropertyBlock();
            go.transform.position = pos;
            for (float t = 0; t < duration; t += Time.deltaTime)
            {
                float k = t / duration;
                float d = Mathf.Lerp(0.2f, radius * 2f, 1f - (1f - k) * (1f - k));
                go.transform.localScale = new Vector3(d, thickness, d);
                mpb.SetColor("_BaseColor", color * (1f - k));
                r.SetPropertyBlock(mpb);
                yield return null;
            }
            Destroy(go);
        }

        // ------------------------------------------------------------------ floating text
        public static void Text(string text, Vector3 pos, Color color, float fontSize = 60f, float duration = 1f,
            float rise = 0.5f)
        {
            var go = new GameObject("FX Text", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(800, 200);
            rt.localScale = Vector3.one * 0.002f;
            rt.position = pos;
            var t = UIFactory.Text("Text", rt, Vector2.zero, Vector2.zero, text, fontSize, color,
                TextAlignmentOptions.Center, FontStyles.Bold);
            var trt = t.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = trt.offsetMax = Vector2.zero;
            t.outlineWidth = 0.25f;
            t.outlineColor = new Color32(10, 5, 8, 255);
            var ft = go.AddComponent<FloatingText>();
            ft.Init(t, duration, rise);
        }

        public static void FaceCamera(Transform t, bool yawOnly = false)
        {
            if (Cam == null) return;
            var dir = t.position - Cam.position;
            if (yawOnly) dir.y = 0;
            if (dir.sqrMagnitude > 0.0001f) t.rotation = Quaternion.LookRotation(dir);
        }
    }

    public class FloatingText : MonoBehaviour
    {
        TMP_Text text;
        float duration, rise, age;
        Vector3 start;
        Color baseColor;

        public void Init(TMP_Text t, float duration, float rise)
        {
            text = t;
            this.duration = duration;
            this.rise = rise;
            start = transform.position;
            baseColor = t.color;
        }

        void LateUpdate()
        {
            age += Time.deltaTime;
            float k = age / duration;
            if (k >= 1f) { Destroy(gameObject); return; }
            transform.position = start + Vector3.up * (rise * (1f - (1f - k) * (1f - k)));
            transform.localScale = Vector3.one * 0.002f * (k < 0.1f ? Mathf.Lerp(1.6f, 1f, k / 0.1f) : 1f);
            var c = baseColor;
            c.a = k < 0.6f ? 1f : 1f - (k - 0.6f) / 0.4f;
            text.color = c;
            CombatFx.FaceCamera(transform);
        }
    }
}
