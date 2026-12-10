using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VinoAge.World;

namespace VinoAge.EditorTools
{
    /// <summary>Generate / bake / preview / scene-build operations behind the Terrain Generator window.</summary>
    public static class WorldTools
    {
        public const string DefaultSettingsPath = "Assets/VinoAge/World/Kakheti/Kakheti_WorldSettings.asset";
        const string MatDir = "Assets/VinoAge/Materials/World";
        const string PreviewRootName = "World Preview (editor only, not saved)";
        public const string LiveRootName = "World Live Preview (editor only, not saved)";

        // ------------------------------------------------------------------ settings & materials
        public static WorldSettings GetOrCreateDefault()
        {
            var s = AssetDatabase.LoadAssetAtPath<WorldSettings>(DefaultSettingsPath);
            if (s != null)
            {
                if (s.vegetation.Exists(l => l.prefab == null)) { EnsureMaterials(s); WorldPrefabs.EnsureVegetationPrefabs(s); }
                return s;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(DefaultSettingsPath));
            s = ScriptableObject.CreateInstance<WorldSettings>();
            s.ResetToDefaults();
            AssetDatabase.CreateAsset(s, DefaultSettingsPath);
            EnsureMaterials(s);
            AssetDatabase.SaveAssets();
            return s;
        }

        public static void EnsureMaterials(WorldSettings s)
        {
            Directory.CreateDirectory(MatDir);
            var terrainShader = Shader.Find("VinoAge/TerrainVertexColor");
            var waterShader = Shader.Find("VinoAge/Water");
            if (terrainShader == null || waterShader == null)
            {
                Debug.LogError("[VinoAge] World shaders not found (Assets/VinoAge/Shaders). Let Unity import them first.");
                return;
            }
            var detail = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/VinoAge/Art/Generated/ground_stone.png");

            s.terrainMaterial = GetMat("M_Terrain", terrainShader, m =>
            {
                m.SetTexture("_DetailTex", detail);
                m.SetFloat("_DetailScale", 0.12f);
                m.SetFloat("_DetailStrength", 0.3f);
                m.SetFloat("_WindStrength", 0f);
            });
            s.vegetationMaterial = GetMat("M_Vegetation", terrainShader, m =>
            {
                m.SetTexture("_DetailTex", detail);
                m.SetFloat("_DetailScale", 0.5f);
                m.SetFloat("_DetailStrength", 0.1f);
                m.SetFloat("_WindStrength", 0.08f);
                m.enableInstancing = true;
            });
            s.waterMaterial = GetMat("M_Water", waterShader, m => { });
            EditorUtility.SetDirty(s);
        }

        static Material GetMat(string name, Shader shader, System.Action<Material> init)
        {
            var path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                init(m);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        // ------------------------------------------------------------------ generation
        public static WorldHeightfield Generate(WorldSettings s)
        {
            try
            {
                var f = WorldGenerator.Generate(s, (msg, p) =>
                    EditorUtility.DisplayProgressBar("VinoAge Terrain", msg, p));
                EditorUtility.SetDirty(s); // zones store their resolved heights
                return f;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        public static Texture2D HeightPreview(WorldSettings s, WorldHeightfield f, int size = 384)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int gx = x * (f.width - 1) / (size - 1), gz = y * (f.depth - 1) / (size - 1);
                float h = f.H(gx, gz);
                px[y * size + x] = h < s.waterLevel
                    ? (Color32)Color.Lerp(new Color(0.05f, 0.12f, 0.3f), new Color(0.2f, 0.4f, 0.6f), h / Mathf.Max(0.001f, s.waterLevel))
                    : (Color32)new Color(h, h, h);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        public static Texture2D BiomePreview(WorldSettings s, WorldHeightfield f, int size = 384)
        {
            var pal = BiomePalette.From(s);
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            var light = new Vector3(-0.5f, 0.75f, -0.45f).normalized;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int gx = x * (f.width - 1) / (size - 1), gz = y * (f.depth - 1) / (size - 1);
                float h = f.H(gx, gz);
                float hl = f.H(gx - 1, gz) * s.heightScale, hr = f.H(gx + 1, gz) * s.heightScale;
                float hd = f.H(gx, gz - 1) * s.heightScale, hu = f.H(gx, gz + 1) * s.heightScale;
                var n = new Vector3(hl - hr, 2f * f.spacing, hd - hu).normalized;
                float slope = Mathf.Acos(n.y) * Mathf.Rad2Deg;
                Color c = pal.VertexColor(h, slope, f.M(gx, gz), gx, gz);
                if (h < s.waterLevel) c = Color.Lerp(c, new Color(0.12f, 0.3f, 0.45f), 0.75f);
                float shade = 0.45f + 0.75f * Mathf.Clamp01(Vector3.Dot(n, light));
                px[y * size + x] = (Color32)(c * shade);
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        // ------------------------------------------------------------------ endless world map
        /// <summary>
        /// Top-down biome map of an endless world around a center point (north up), hill-shaded,
        /// rendered on all cores. Settlements found inside the area are returned for labels.
        /// </summary>
        public static Texture2D EndlessMap(WorldSettings s, EndlessGenerator gen, Vector2 center, float sizeMeters,
            int size, List<Settlement> settlements)
        {
            var pal = BiomePalette.From(s);
            float half = sizeMeters * 0.5f, step = sizeMeters / size;
            var min = center - Vector2.one * half;
            var near = new List<Settlement>();
            gen.SettlementsNear(min, center + Vector2.one * half, near);
            var hs = new float[(size + 1) * (size + 1)];
            var ms = new float[hs.Length];
            Parallel.For(0, size + 1, y =>
            {
                for (int x = 0; x <= size; x++)
                {
                    gen.Sample(min.x + x * step, min.y + y * step, near, out float h, out float m);
                    hs[y * (size + 1) + x] = h;
                    ms[y * (size + 1) + x] = m;
                }
            });
            var px = new Color32[size * size];
            var light = new Vector3(-0.5f, 0.75f, -0.45f).normalized;
            float exaggerate = Mathf.Clamp(step / 8f, 1f, 6f); // keep relief readable when zoomed out
            Parallel.For(0, size, y =>
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * (size + 1) + x;
                    float h = hs[i];
                    float hx = (hs[i + 1] - h) * s.heightScale * exaggerate, hz = (hs[i + size + 1] - h) * s.heightScale * exaggerate;
                    var n = new Vector3(-hx, step, -hz).normalized;
                    float slope = Mathf.Acos(Mathf.Clamp(new Vector3(-hx / exaggerate, step, -hz / exaggerate).normalized.y, -1, 1)) * Mathf.Rad2Deg;
                    Color c = pal.VertexColor(h, slope, ms[i], x, y);
                    if (h < s.waterLevel)
                        c = Color.Lerp(new Color(0.16f, 0.36f, 0.5f), new Color(0.07f, 0.16f, 0.3f), (s.waterLevel - h) / Mathf.Max(0.01f, s.waterLevel));
                    float shade = 0.5f + 0.7f * Mathf.Clamp01(Vector3.Dot(n, light));
                    c *= h < s.waterLevel ? 1f : shade;
                    c.a = 1;
                    px[y * size + x] = c;
                }
            });
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply();
            if (settlements != null)
            {
                settlements.Clear();
                foreach (var st in near.Distinct())
                    if (Mathf.Abs(st.center.x - center.x) < half && Mathf.Abs(st.center.y - center.y) < half) settlements.Add(st);
            }
            return tex;
        }

        // ------------------------------------------------------------------ live scene preview
        public static TerrainStreamer FindStreamer(WorldSettings s) =>
            Object.FindObjectsByType<TerrainStreamer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .FirstOrDefault(t => t.settings == s);

        public static bool IsLivePreviewOn(WorldSettings s)
        {
            var t = FindStreamer(s);
            return t != null && t.previewInEditor && t.isActiveAndEnabled;
        }

        /// <summary>
        /// Streams the world around the Scene view camera while editing. Uses the scene's own
        /// streamer if it has one, otherwise a temporary unsaved one.
        /// </summary>
        public static void SetLivePreview(WorldSettings s, bool on)
        {
            EnsureMaterials(s);
            var t = FindStreamer(s);
            if (on)
            {
                ClearScenePreview(); // the static preview would overlap the live one
                if (t == null)
                {
                    var go = new GameObject(LiveRootName) { hideFlags = HideFlags.DontSave };
                    t = go.AddComponent<TerrainStreamer>();
                    t.settings = s;
                }
                t.previewInEditor = true;
                t.Rebuild();
                if (s.mode == WorldMode.Endless) FocusSceneView(s, t.Generator != null ? t.Generator.Spawn.center : s.spawnPoint);
            }
            else if (t != null)
            {
                if (t.gameObject.name == LiveRootName) Object.DestroyImmediate(t.gameObject);
                else
                {
                    t.previewInEditor = false;
                    t.Rebuild();
                }
            }
            SceneView.RepaintAll();
        }

        /// <summary>Move the Scene view camera above a world X/Z position.</summary>
        public static void FocusSceneView(WorldSettings s, Vector2 xz)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            float y = s.waterLevel * s.heightScale;
            var t = FindStreamer(s);
            if (t != null && t.Generator != null) y = t.Generator.Height01(xz.x, xz.y) * s.heightScale;
            else if (s.mode == WorldMode.Endless) y = new EndlessGenerator(s).Height01(xz.x, xz.y) * s.heightScale;
            sv.LookAt(new Vector3(xz.x, y + 10f, xz.y), Quaternion.Euler(28f, sv.rotation.eulerAngles.y, 0f), 220f);
        }

        // ------------------------------------------------------------------ bake
        public static void Bake(WorldSettings s)
        {
            EnsureMaterials(s);
            var f = Generate(s);
            string dir = $"Assets/VinoAge/Resources/{s.ResourcesFolder}";
            Directory.CreateDirectory(dir);
            foreach (var old in Directory.GetFiles(dir, "c_*.bytes*")) File.Delete(old);

            int total = s.chunksX * s.chunksZ, done = 0;
            long bytes = 0;
            try
            {
                for (int cz = 0; cz < s.chunksZ; cz++)
                for (int cx = 0; cx < s.chunksX; cx++)
                {
                    if ((done & 15) == 0)
                        EditorUtility.DisplayProgressBar("VinoAge Terrain", $"Writing chunk {done}/{total}", done / (float)total);
                    var data = ChunkData.Encode(f, cx, cz, s.chunkResolution, WorldSettings.Border);
                    File.WriteAllBytes($"{dir}/c_{cx}_{cz}.bytes", data);
                    bytes += data.Length;
                    done++;
                }
                string previewDir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(s));
                if (string.IsNullOrEmpty(previewDir)) previewDir = "Assets/VinoAge/World/" + s.worldId;
                File.WriteAllBytes($"{previewDir}/Preview_Height.png", HeightPreview(s, f, 512).EncodeToPNG());
                File.WriteAllBytes($"{previewDir}/Preview_Biomes.png", BiomePreview(s, f, 512).EncodeToPNG());
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            AssetDatabase.Refresh();
            Debug.Log($"[VinoAge] Baked world '{s.worldId}': {total} chunks, {bytes / 1024f:0} KB → {dir}");
        }

        // ------------------------------------------------------------------ editor 3D preview
        public static void BuildScenePreview(WorldSettings s, WorldHeightfield f)
        {
            ClearScenePreview();
            EnsureMaterials(s);
            var root = new GameObject(PreviewRootName) { hideFlags = HideFlags.DontSave };
            var pal = BiomePalette.From(s);
            int step = Mathf.Clamp(s.chunkResolution / 8, 1, s.chunkResolution / 2);
            for (int cz = 0; cz < s.chunksZ; cz++)
            for (int cx = 0; cx < s.chunksX; cx++)
            {
                var data = ChunkData.Decode(ChunkData.Encode(f, cx, cz, s.chunkResolution, WorldSettings.Border), cx, cz);
                var mesh = ChunkMeshBuilder.Build(data, step, s.Spacing, s.heightScale, pal).ToMesh($"Preview {cx},{cz}");
                mesh.hideFlags = HideFlags.DontSave;
                var go = new GameObject($"Preview {cx},{cz}", typeof(MeshFilter), typeof(MeshRenderer)) { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(root.transform, false);
                go.transform.position = new Vector3(cx * s.chunkSize, 0, cz * s.chunkSize);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = s.terrainMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.hideFlags = HideFlags.DontSave;
            water.name = "Preview Water";
            water.transform.SetParent(root.transform, false);
            water.transform.position = new Vector3(s.WorldSizeX * 0.5f, s.WaterHeight, s.WorldSizeZ * 0.5f);
            water.transform.localScale = new Vector3(s.WorldSizeX / 10f, 1, s.WorldSizeZ / 10f);
            water.GetComponent<Renderer>().sharedMaterial = s.waterMaterial;
        }

        public static void ClearScenePreview() => ClearScenePreview(false);

        public static void ClearScenePreview(bool includeLive)
        {
            // DontSave objects can end up outside any scene (they survive scene changes), so search
            // every loaded object, not just the open scene's.
            foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go == null || EditorUtility.IsPersistent(go)) continue;
                if (includeLive && go != null && go.name == LiveRootName)
                {
                    Object.DestroyImmediate(go);
                    continue;
                }
                if (go != null && go.name == PreviewRootName)
                {
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
                        if (mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("Preview")) Object.DestroyImmediate(mf.sharedMesh);
                    Object.DestroyImmediate(go);
                }
            }
        }

        // ------------------------------------------------------------------ scene
        public static string ScenePath(WorldSettings s) => $"Assets/VinoAge/Scenes/World_{s.worldId}.unity";

        public static void BuildWorldScene(WorldSettings s)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            ClearScenePreview(true);
            EnsureMaterials(s);
            WorldPrefabs.EnsureVegetationPrefabs(s);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // daylight, haze that hides the streaming edge
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 1.15f);
            sky.SetColor("_SkyTint", new Color(0.55f, 0.58f, 0.68f));
            sky.SetColor("_GroundColor", new Color(0.6f, 0.64f, 0.7f)); // below the horizon = haze, no dark band past the far clip
            sky.SetFloat("_Exposure", 1.25f);
            sky = LoginSceneBuilder.SaveMat(sky, "M_SkyDay");
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.47f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.72f, 0.78f);
            bool horizon = s.mode == WorldMode.Endless && s.horizonDistance > s.loadRadius;
            float viewDistance = horizon ? s.horizonDistance : s.loadRadius;
            // with a horizon ring the haze can reach far: distant ranges fade instead of vanishing
            RenderSettings.fogStartDistance = horizon ? s.loadRadius * 0.6f : s.loadRadius * 0.35f;
            RenderSettings.fogEndDistance = viewDistance * 0.95f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            RenderSettings.sun = sun;

            LoginSceneBuilder.SetupXR();
            var origin = Object.FindAnyObjectByType<XROrigin>();
            Vector2 spawnXZ;
            float spawnY;
            if (s.mode == WorldMode.Endless)
            {
                var gen = new EndlessGenerator(s);
                spawnXZ = gen.Spawn.center; // nearest flat lowland to the requested spawn point
                spawnY = gen.Spawn.height01 * s.heightScale;
            }
            else
            {
                var zone = s.flattenZones.Count > 0
                    ? s.flattenZones[0]
                    : new FlattenZone { center = new Vector2(s.WorldSizeX / 2, s.WorldSizeZ / 2), height = 0.3f };
                spawnXZ = zone.center;
                spawnY = zone.FinalHeight * s.heightScale;
            }
            if (origin != null)
            {
                origin.transform.position = new Vector3(spawnXZ.x, spawnY + 0.1f, spawnXZ.y);
                if (origin.Camera != null) origin.Camera.farClipPlane = viewDistance + 100f;
            }

            var world = new GameObject("World").AddComponent<TerrainStreamer>();
            world.settings = s;
            world.snapToGround = origin != null ? origin.transform : null;
            world.previewInEditor = true;

            if (s.mode == WorldMode.Endless)
            {
                var pop = world.gameObject.AddComponent<WorldPopulator>();
                pop.streamer = world;
                pop.gatekeeperPrefab = WorldPrefabs.GetOrCreateGatekeeper();
                pop.panelSprite = LoginSceneBuilder.LoadSprite("ui_panel_frame");
                pop.buttonSprite = LoginSceneBuilder.LoadSprite("ui_button_secondary");
                pop.closeButtonSprite = LoginSceneBuilder.LoadSprite("ui_button");
                pop.serviceNpcPrefab = WorldPrefabs.GetOrCreateTownsfolk();
                pop.lootBagPrefab = WorldPrefabs.GetOrCreateLootBag();
            }

            if (s.mode == WorldMode.Endless)
            {
                WorldPrefabs.EnsureMonsters(s);
                TrainingGroundsBuilder.EnsurePlayerSystems(); // levels, professions, weapons, HUD, combat FX
            }

            var cycle = sun.gameObject.AddComponent<DayNightCycle>();
            cycle.sun = sun;
            cycle.daySky = sky;

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.name = "Water";
            water.transform.localScale = new Vector3(viewDistance * 2.2f / 10f, 1, viewDistance * 2.2f / 10f);
            var wr = water.GetComponent<MeshRenderer>();
            wr.sharedMaterial = s.waterMaterial;
            wr.shadowCastingMode = ShadowCastingMode.Off;
            water.AddComponent<WaterFollower>().height = s.WaterHeight;
            water.transform.position = new Vector3(spawnXZ.x, s.WaterHeight, spawnXZ.y);

            var path = ScenePath(s);
            EditorSceneManager.SaveScene(scene, path);
            var list = EditorBuildSettings.scenes.Where(x => x.path != path).ToList();
            list.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[VinoAge] World scene built: " + path);
        }

        // ------------------------------------------------------------------ menu shortcuts
        [MenuItem("VinoAge/World/Bake Default World", priority = 31)]
        public static void BakeDefault() => Bake(GetOrCreateDefault());

        [MenuItem("VinoAge/World/Toggle Live Scene Preview", priority = 33)]
        public static void ToggleLiveDefault()
        {
            var s = GetOrCreateDefault();
            SetLivePreview(s, !IsLivePreviewOn(s));
        }

        [MenuItem("VinoAge/World/Build World Scene", priority = 32)]
        public static void BuildDefaultScene() => BuildWorldScene(GetOrCreateDefault());

        /// <summary>Bake + build scene + 3D preview in one go (used by automation).</summary>
        public static void BakeBuildAndPreview()
        {
            var s = GetOrCreateDefault();
            if (s.mode == WorldMode.Endless)
            {
                BuildWorldScene(s);
                var t0 = System.DateTime.Now;
                var map = EndlessMap(s, new EndlessGenerator(s), new EndlessGenerator(s).Spawn.center, 16000f, 512, null);
                File.WriteAllBytes("Temp/vinoage_map.png", map.EncodeToPNG());
                var g = new EndlessGenerator(s);
                var sb = new System.Text.StringBuilder("[VinoAge] Places near spawn: ");
                foreach (var st in g.SettlementsWithin(g.Spawn.center, 3000f))
                    sb.Append($"{st.displayName} [{st.kind}, keeper {st.keeperName}, {(st.center - g.Spawn.center).magnitude:0} m]; ");
                sb.Append(" | Regions: ");
                foreach (var off in new[] { Vector2.zero, new Vector2(3000, 0), new Vector2(0, 3000), new Vector2(-3000, -3000) })
                    sb.Append(g.RegionAt(g.Spawn.center.x + off.x, g.Spawn.center.y + off.y).name + "; ");
                sb.Append(" | Hunting grounds: ");
                foreach (var hg in g.HuntingGroundsWithin(g.Spawn.center, 2500f))
                    sb.Append($"{hg.name} [{hg.LevelLabel}, {(hg.center - g.Spawn.center).magnitude:0} m, {string.Join("/", WorldPopulator.TypesFor(hg, s.monsters).ConvertAll(m => m.name))}]; ");
                WorldPopulator.Arrival(g.Spawn, out var arr, out float yaw);
                WorldPopulator.Placement(g.Spawn, out var npcAt, out _);
                sb.Append($" | Spawn gatekeeper at {npcAt}, arrival {arr} yaw {yaw:0}");
                Debug.Log(sb.ToString());
                Debug.Log($"[VinoAge] Spawn ground {new EndlessGenerator(s).Spawn.height01 * s.heightScale:0.0} m at {new EndlessGenerator(s).Spawn.center}. Endless map 16 km written in {(System.DateTime.Now - t0).TotalMilliseconds:0} ms");
                return;
            }
            Bake(s);
            BuildWorldScene(s);
            BuildScenePreview(s, Generate(s));
        }
    }
}
