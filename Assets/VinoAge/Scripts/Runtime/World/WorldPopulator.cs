using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using VinoAge.Gameplay;

namespace VinoAge.World
{
    /// <summary>
    /// Brings the endless world's places to life around the player:
    ///  • spawns a Gatekeeper NPC (teleporter) at every settlement nearby, despawns them behind you
    ///  • knows the teleport destinations (the starting town + nearest settlements)
    ///  • spawns the monsters of nearby hunting grounds (types from WorldSettings.monsters)
    ///  • shows "Entering ..." banners for settlements, hunting grounds and named regions
    ///  • brings a fallen player back to the nearest settlement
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
        [Range(2, 12)] public int maxDestinations = 6;
        [Range(0, 8)] public int maxHuntingDestinations = 4;

        [Header("Hunting grounds")]
        [Tooltip("Monsters appear when you get this close to a hunting ground's edge.")]
        public float huntSpawnDistance = 140f;
        public int monstersPerGroundMin = 5, monstersPerGroundMax = 9;

        [Header("Location banners")]
        public bool showBanners = true;

        public static WorldPopulator Instance { get; private set; }

        readonly Dictionary<Settlement, TeleporterNPC> npcs = new Dictionary<Settlement, TeleporterNPC>();
        readonly List<Settlement> scratch = new List<Settlement>();
        readonly Dictionary<HuntingGround, List<GameObject>> hunts = new Dictionary<HuntingGround, List<GameObject>>();
        Transform huntRoot;
        PlayerProgress progress;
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
            huntRoot = new GameObject("Monsters").transform;
            huntRoot.SetParent(transform, false);
            progress = PlayerProgress.Instance;
            if (progress != null)
            {
                progress.Died += OnPlayerDied;
                progress.Damaged += OnPlayerDamaged;
            }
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

            RefreshHunts(gen, p);

            if (banner == null) return;
            var here = gen.SettlementAt(p.x, p.y);
            var hunt = here == null ? gen.HuntingGroundAt(p.x, p.y) : null;
            var region = gen.RegionAt(p.x, p.y);
            string key = here != null ? here.displayName : hunt != null ? "hunt:" + hunt.name : region.name;
            if (key == currentPlace) return;
            currentPlace = key;
            if (here != null) banner.Show(here.displayName, $"{EndlessGenerator.KindLabel(here.kind)} · {region.name}");
            else if (hunt != null) banner.Show(hunt.name, $"Hunting ground · {hunt.LevelLabel}", HuntColor);
            else banner.Show(region.name, RegionLabel(region.kind));
        }

        public static readonly Color HuntColor = new Color(1f, 0.5f, 0.4f);

        // ------------------------------------------------------------------ hunting grounds
        void RefreshHunts(EndlessGenerator gen, Vector2 p)
        {
            var settings = streamer.settings;
            if (settings == null || settings.monsters == null || settings.monsters.Count == 0) return;
            foreach (var g in gen.HuntingGroundsWithin(p, huntSpawnDistance + 80f))
                if (!hunts.ContainsKey(g) && (g.center - p).magnitude < g.radius + huntSpawnDistance)
                    hunts[g] = SpawnHunt(g, settings);
            List<HuntingGround> remove = null;
            foreach (var kv in hunts)
            {
                if ((kv.Key.center - p).magnitude < kv.Key.radius + huntSpawnDistance + 80f) continue;
                // keep a ground alive while one of its monsters is still chasing you
                bool busy = false;
                foreach (var m in kv.Value)
                    if (m != null && m.TryGetComponent<MonsterAI>(out var ai) && ai.IsHunting) busy = true;
                if (busy) continue;
                (remove ??= new List<HuntingGround>()).Add(kv.Key);
            }
            if (remove == null) return;
            foreach (var g in remove)
            {
                foreach (var m in hunts[g]) if (m != null) Destroy(m);
                hunts.Remove(g);
            }
        }

        /// <summary>The monster types that fit a ground's level range (closest by level if none do).</summary>
        public static List<MonsterType> TypesFor(HuntingGround g, List<MonsterType> all)
        {
            var fit = all.FindAll(t => t != null && t.weight > 0 && t.minLevel <= g.maxLevel && t.maxLevel >= g.minLevel);
            if (fit.Count > 0) return fit;
            MonsterType best = null;
            int bestGap = int.MaxValue;
            foreach (var t in all)
            {
                if (t == null) continue;
                int gap = Mathf.Min(Mathf.Abs(t.minLevel - g.minLevel), Mathf.Abs(t.maxLevel - g.maxLevel));
                if (gap < bestGap) { bestGap = gap; best = t; }
            }
            return best != null ? new List<MonsterType> { best } : fit;
        }

        static MonsterType PickWeighted(List<MonsterType> types, System.Random rng)
        {
            float total = 0;
            foreach (var t in types) total += Mathf.Max(0.01f, t.weight);
            float r = (float)rng.NextDouble() * total;
            foreach (var t in types)
            {
                r -= Mathf.Max(0.01f, t.weight);
                if (r <= 0) return t;
            }
            return types[types.Count - 1];
        }

        bool Walkable(Vector3 p) =>
            !streamer.TryGetHeight(p, out float h) || h > streamer.settings.WaterHeight + 0.3f;

        List<GameObject> SpawnHunt(HuntingGround g, WorldSettings settings)
        {
            var list = new List<GameObject>();
            var types = TypesFor(g, settings.monsters);
            if (types.Count == 0) return list;
            // each ground has one or two kinds of monster, always the same ones (deterministic)
            var rng = new System.Random(g.hash);
            var chosen = new List<MonsterType> { PickWeighted(types, rng) };
            if (types.Count > 1 && rng.NextDouble() < 0.6)
            {
                var rest = types.FindAll(t => t != chosen[0]);
                chosen.Add(PickWeighted(rest, rng));
            }
            int count = Mathf.Clamp(Mathf.RoundToInt(g.radius / 7f), monstersPerGroundMin, monstersPerGroundMax);
            for (int i = 0; i < count; i++)
            {
                var type = chosen[i % chosen.Count];
                Vector3 pos = default;
                bool found = false;
                for (int tries = 0; tries < 6 && !found; tries++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float r = Mathf.Sqrt((float)rng.NextDouble()) * g.radius * 0.85f;
                    pos = new Vector3(g.center.x + Mathf.Cos(a) * r, 0, g.center.y + Mathf.Sin(a) * r);
                    found = Walkable(pos);
                }
                if (!found) continue;
                int lo = Mathf.Max(g.minLevel, type.minLevel), hi = Mathf.Min(g.maxLevel, type.maxLevel);
                if (hi < lo) { lo = g.minLevel; hi = g.maxLevel; }
                int level = lo + rng.Next(hi - lo + 1);
                list.Add(SpawnMonster(type, level, pos, (float)rng.NextDouble() * 360f, g.radius + 25f));
            }
            return list;
        }

        GameObject SpawnMonster(MonsterType type, int level, Vector3 pos, float yaw, float leash)
        {
            if (streamer.TryGetHeight(pos, out float h)) pos.y = h;
            var root = new GameObject($"{type.name} (Lv {level})");
            root.transform.SetParent(huntRoot, false);
            root.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));

            GameObject vis;
            if (type.prefab != null) vis = Instantiate(type.prefab, root.transform, false);
            else
            {
                vis = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                vis.transform.SetParent(root.transform, false);
                vis.transform.localPosition = Vector3.up;
            }
            vis.name = "Visual";
            vis.transform.localScale *= Mathf.Max(0.05f, type.scale);
            if (vis.GetComponentInChildren<Collider>() == null)
            {
                // hit box from the model's bounds
                var b = new Bounds(pos + Vector3.up, Vector3.one);
                bool any = false;
                foreach (var r in vis.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }
                var cap = root.AddComponent<CapsuleCollider>();
                cap.center = root.transform.InverseTransformPoint(b.center);
                cap.height = b.size.y;
                cap.radius = Mathf.Max(0.2f, Mathf.Min(b.extents.x, b.extents.z));
            }

            var target = root.AddComponent<TrainingTarget>();
            target.Configure(type.name, level, type.hpMultiplier, type.xpMultiplier, type.labelHeight * type.scale,
                type.hitColor, type.aggressive);
            var ai = root.AddComponent<MonsterAI>();
            ai.groundHeight = p => streamer.TryGetHeight(p, out float y) ? (true, y) : (false, 0f);
            ai.walkable = Walkable;
            ai.attackRange = Mathf.Clamp(1.5f * type.scale, 1.4f, 4f);
            ai.aggroRange = 8f + 2f * type.scale;
            ai.Init(pos, leash, type.aggressive, type.moveSpeed);
            return root;
        }

        // ------------------------------------------------------------------ player damage & death
        void OnPlayerDamaged(float amount, string attacker)
        {
            var cam = Camera.main;
            if (cam == null || PlayerTeleport.Busy) return;
            var t = cam.transform;
            CombatFx.Text($"-{amount:0}", t.position + t.forward * 0.9f - t.up * 0.22f + t.right * 0.12f,
                new Color(1f, 0.3f, 0.25f), 52, 0.8f, 0.15f);
            var fader = ScreenFader.For(cam);
            if (fader != null) StartCoroutine(fader.Flash(new Color(0.55f, 0f, 0f, 0.35f), 0.4f));
        }

        void OnPlayerDied() => StartCoroutine(DeathRoutine());

        IEnumerator DeathRoutine()
        {
            var gen = Gen;
            var p3 = PlayerPosition();
            var p = new Vector2(p3.x, p3.z);
            Settlement home = gen != null ? gen.Spawn : null;
            if (gen != null)
            {
                var near = gen.SettlementsWithin(p, 4000f);
                if (near.Count > 0) home = near[0];
            }
            if (banner != null)
                banner.Show("You have fallen", home != null ? $"Returning to {home.displayName}…" : "", HuntColor);
            currentPlace = null;
            yield return new WaitForSeconds(2.2f);
            if (home == null)
            {
                progress.Revive();
                yield break;
            }
            Arrival(home, out var point, out float yaw);
            PlayerTeleport.To(this, new Vector3(point.x, 0, point.y), yaw, () =>
            {
                progress.Revive();
                nextCheck = 0;
                Refresh();
            });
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

        /// <summary>
        /// A handful of hunting grounds to offer: nearest first, but at most one per 10-level
        /// bracket so low and high level players both find somewhere worth going.
        /// </summary>
        public List<HuntingGround> HuntingDestinations(Vector2 from)
        {
            var result = new List<HuntingGround>();
            var gen = Gen;
            if (gen == null || maxHuntingDestinations <= 0) return result;
            var brackets = new HashSet<int>();
            foreach (var g in gen.HuntingGroundsWithin(from, teleportRange))
            {
                if (result.Count >= maxHuntingDestinations) break;
                if (!brackets.Add(g.minLevel / 10)) continue;
                result.Add(g);
            }
            result.Sort((a, b) => a.minLevel.CompareTo(b.minLevel));
            return result;
        }

        /// <summary>Arrival for a hunting ground: just outside its edge (on dry land), facing the middle.</summary>
        public static void HuntArrival(HuntingGround g, Vector2 towards, System.Func<Vector2, bool> dry, out Vector2 point, out float yaw)
        {
            var dir = towards - g.center;
            dir = dir.sqrMagnitude < 1f ? Vector2.up : dir.normalized;
            point = g.center + dir * (g.radius + 18f);
            for (int i = 0; i < 8 && dry != null && !dry(point); i++)
            {
                float a = Mathf.Atan2(dir.y, dir.x) + (i + 1) * Mathf.PI / 4f;
                point = g.center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (g.radius + 18f);
            }
            var look = g.center - point;
            yaw = Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg;
        }

        public void TeleportTo(HuntingGround dest, Vector2 from)
        {
            foreach (var n in npcs.Values) if (n != null) n.CloseMenu();
            HuntArrival(dest, from, xz => Walkable(new Vector3(xz.x, 0, xz.y)), out var point, out float yaw);
            PlayerTeleport.To(this, new Vector3(point.x, 0, point.y), yaw, () =>
            {
                nextCheck = 0;
                Refresh(); // monsters appear before the fade-in
            });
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

        public void Show(string main, string sub, Color? titleColor = null)
        {
            title.color = titleColor ?? new Color(0.96f, 0.8f, 0.48f);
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
