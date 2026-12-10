using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>
    /// Brings the endless world's places to life around the player:
    ///  • spawns a Gatekeeper NPC (teleporter) at every settlement nearby, despawns them behind you
    ///  • knows the teleport destinations (the starting town + nearest settlements)
    ///  • shows "Entering ..." banners for settlements and named regions
    /// The NPC look comes from <see cref="gatekeeperPrefab"/> (visual only): replace it with your model.
    /// </summary>
    public class WorldPopulator : MonoBehaviour
    {
        public TerrainStreamer streamer;
        [Tooltip("Visual only (no scripts needed). Feet at the pivot, facing +Z, ~1.8 m tall.")]
        public GameObject gatekeeperPrefab;
        public Sprite panelSprite;
        public Sprite buttonSprite;
        public Sprite closeButtonSprite;

        [Header("Gatekeepers")]
        public float spawnRadius = 220f;
        [Tooltip("How far away settlements show up in a gatekeeper's list.")]
        public float teleportRange = 6000f;
        [Range(2, 12)] public int maxDestinations = 8;

        [Header("Location banners")]
        public bool showBanners = true;

        public static WorldPopulator Instance { get; private set; }

        readonly Dictionary<Settlement, TeleporterNPC> npcs = new Dictionary<Settlement, TeleporterNPC>();
        readonly List<Settlement> scratch = new List<Settlement>();
        float nextCheck;
        string currentPlace;
        LocationBanner banner;

        static readonly Color[] RobeColors =
        {
            new Color(0.45f, 0.08f, 0.12f), new Color(0.12f, 0.2f, 0.42f), new Color(0.18f, 0.32f, 0.16f),
            new Color(0.38f, 0.26f, 0.1f), new Color(0.3f, 0.12f, 0.36f), new Color(0.2f, 0.2f, 0.22f)
        };

        EndlessGenerator Gen => streamer != null ? streamer.Generator : null;

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            if (streamer == null) streamer = TerrainStreamer.Instance;
            if (showBanners) banner = LocationBanner.Create();
        }

        Vector3 PlayerPosition()
        {
            var cam = Camera.main;
            return cam != null ? cam.transform.position : transform.position;
        }

        void Update()
        {
            if (Time.time < nextCheck || Gen == null) return;
            nextCheck = Time.time + 0.5f;
            Refresh();
        }

        /// <summary>Spawn/despawn gatekeepers and update the location banner.</summary>
        public void Refresh()
        {
            var gen = Gen;
            if (gen == null) return;
            var p3 = PlayerPosition();
            var p = new Vector2(p3.x, p3.z);

            scratch.Clear();
            scratch.AddRange(gen.SettlementsWithin(p, spawnRadius));
            foreach (var st in scratch)
                if (!npcs.ContainsKey(st)) npcs[st] = SpawnGatekeeper(st);
            var remove = new List<Settlement>();
            foreach (var kv in npcs)
                if (kv.Value == null || (kv.Key.center - p).magnitude > spawnRadius + 80f) remove.Add(kv.Key);
            foreach (var st in remove)
            {
                if (npcs[st] != null) Destroy(npcs[st].gameObject);
                npcs.Remove(st);
            }

            if (banner == null) return;
            var here = gen.SettlementAt(p.x, p.y);
            var region = gen.RegionAt(p.x, p.y);
            string key = here != null ? here.displayName : region.name;
            if (key == currentPlace) return;
            currentPlace = key;
            if (here != null) banner.Show(here.displayName, $"{EndlessGenerator.KindLabel(here.kind)} · {region.name}");
            else banner.Show(region.name, RegionLabel(region.kind));
        }

        static string RegionLabel(RegionKind k) => k switch
        {
            RegionKind.Mountains => "Mountains",
            RegionKind.Lake => "Lakeland",
            RegionKind.Forest => "Forest",
            _ => "Lowlands"
        };

        // ------------------------------------------------------------------ placement
        /// <summary>Where a settlement's gatekeeper stands and which way it faces (deterministic).</summary>
        public static void Placement(Settlement st, out Vector2 npc, out Vector2 facing)
        {
            float angle = Noise2D.Hash01(st.hash, 3, 99) * Mathf.PI * 2f;
            var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            npc = st.center + dir * Mathf.Min(7f, st.radius * 0.3f);
            facing = -dir; // looks toward the plaza centre
        }

        /// <summary>Arrival point for travellers: a few steps in front of the gatekeeper, facing it.</summary>
        public static void Arrival(Settlement st, out Vector2 point, out float yaw)
        {
            Placement(st, out var npc, out var facing);
            point = npc + facing * 4.5f;
            var look = npc - point;
            yaw = Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg;
        }

        TeleporterNPC SpawnGatekeeper(Settlement st)
        {
            Placement(st, out var xz, out var facing);
            var pos = new Vector3(xz.x, 0, xz.y);
            if (streamer.TryGetHeight(pos, out float h)) pos.y = h;
            var root = new GameObject($"Gatekeeper {st.keeperName} ({st.displayName})");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(new Vector3(facing.x, 0, facing.y)));

            if (gatekeeperPrefab != null)
            {
                var visual = Instantiate(gatekeeperPrefab, root.transform, false);
                visual.name = "Visual";
                // placeholder robes get a random colour per gatekeeper (renderers named "Robe*")
                var mpb = new MaterialPropertyBlock();
                var color = RobeColors[Mathf.Abs(st.hash) % RobeColors.Length];
                foreach (var r in visual.GetComponentsInChildren<Renderer>())
                {
                    if (!r.name.StartsWith("Robe")) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("_BaseColor", color);
                    r.SetPropertyBlock(mpb);
                }
            }
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.4f;
            col.height = 1.9f;
            col.center = new Vector3(0, 0.95f, 0);

            var npc = root.AddComponent<TeleporterNPC>();
            npc.Init(this, st);
            return npc;
        }

        // ------------------------------------------------------------------ teleporting
        /// <summary>The starting town first, then the nearest settlements (excluding where you are).</summary>
        public List<Settlement> Destinations(Settlement here)
        {
            var result = new List<Settlement>();
            var gen = Gen;
            if (gen == null) return result;
            if (here != gen.Spawn) result.Add(gen.Spawn);
            foreach (var st in gen.SettlementsWithin(here.center, teleportRange))
            {
                if (result.Count >= maxDestinations) break;
                if (st == here || st.isSpawn || result.Contains(st)) continue;
                result.Add(st);
            }
            return result;
        }

        public void TeleportTo(Settlement dest)
        {
            foreach (var n in npcs.Values) if (n != null) n.CloseMenu();
            Arrival(dest, out var point, out float yaw);
            PlayerTeleport.To(this, new Vector3(point.x, 0, point.y), yaw, () =>
            {
                nextCheck = 0;
                Refresh(); // the destination gatekeeper appears before the fade-in
            });
        }
    }

    /// <summary>Big fading "Entering ..." text that floats in front of the player.</summary>
    public class LocationBanner : MonoBehaviour
    {
        TextMeshPro title, subtitle;
        float shownAt = -100f;
        const float Hold = 3.2f, FadeTime = 0.6f;

        public static LocationBanner Create()
        {
            var cam = Camera.main;
            if (cam == null) return null;
            var go = new GameObject("Location Banner");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(0, 0.32f, 2.2f);
            var b = go.AddComponent<LocationBanner>();
            b.title = MakeText(go.transform, "Title", 0.6f, new Color(0.96f, 0.8f, 0.48f), Vector3.zero);
            b.subtitle = MakeText(go.transform, "Subtitle", 0.32f, new Color(0.93f, 0.89f, 0.82f), new Vector3(0, -0.16f, 0));
            b.SetAlpha(0);
            return b;
        }

        static TextMeshPro MakeText(Transform parent, string name, float size, Color color, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMeshPro>();
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(4f, 0.6f);
            t.fontStyle = name == "Title" ? FontStyles.Bold | FontStyles.SmallCaps : FontStyles.Italic;
            t.outlineWidth = 0.15f;
            t.outlineColor = new Color32(0, 0, 0, 160);
            return t;
        }

        public void Show(string main, string sub)
        {
            title.text = main;
            subtitle.text = sub;
            shownAt = Time.time;
        }

        void SetAlpha(float a)
        {
            title.alpha = a;
            subtitle.alpha = a * 0.9f;
        }

        void Update()
        {
            float t = Time.time - shownAt;
            float a = t < FadeTime ? t / FadeTime : t < FadeTime + Hold ? 1f : 1f - (t - FadeTime - Hold) / FadeTime;
            SetAlpha(Mathf.Clamp01(a));
        }
    }
}
