using System.IO;
using System.Linq;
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

        // ------------------------------------------------------------------ settings & materials
        public static WorldSettings GetOrCreateDefault()
        {
            var s = AssetDatabase.LoadAssetAtPath<WorldSettings>(DefaultSettingsPath);
            if (s != null) return s;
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
                return WorldGenerator.Generate(s, (msg, p) =>
                    EditorUtility.DisplayProgressBar("VinoAge Terrain", msg, p));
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

        public static void ClearScenePreview()
        {
            foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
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
            EnsureMaterials(s);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // daylight, haze that hides the streaming edge
            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunSize", 0.035f);
            sky.SetFloat("_AtmosphereThickness", 1.15f);
            sky.SetColor("_SkyTint", new Color(0.55f, 0.58f, 0.68f));
            sky.SetColor("_GroundColor", new Color(0.42f, 0.4f, 0.38f));
            sky.SetFloat("_Exposure", 1.25f);
            RenderSettings.skybox = LoginSceneBuilder.SaveMat(sky, "M_SkyDay");
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.47f, 0.44f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.68f, 0.72f, 0.78f);
            RenderSettings.fogStartDistance = s.loadRadius * 0.35f;
            RenderSettings.fogEndDistance = s.loadRadius * 0.92f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, -35f, 0f);
            RenderSettings.sun = sun;

            LoginSceneBuilder.SetupXR();
            var origin = Object.FindAnyObjectByType<XROrigin>();
            var spawn = s.flattenZones.Count > 0
                ? s.flattenZones[0]
                : new FlattenZone { center = new Vector2(s.WorldSizeX / 2, s.WorldSizeZ / 2), height = 0.3f };
            if (origin != null)
            {
                origin.transform.position = new Vector3(spawn.center.x, spawn.height * s.heightScale + 0.1f, spawn.center.y);
                if (origin.Camera != null) origin.Camera.farClipPlane = s.loadRadius + 60f;
            }

            var world = new GameObject("World").AddComponent<TerrainStreamer>();
            world.settings = s;
            world.snapToGround = origin != null ? origin.transform : null;

            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.name = "Water";
            water.transform.localScale = new Vector3(s.loadRadius * 2.2f / 10f, 1, s.loadRadius * 2.2f / 10f);
            var wr = water.GetComponent<MeshRenderer>();
            wr.sharedMaterial = s.waterMaterial;
            wr.shadowCastingMode = ShadowCastingMode.Off;
            water.AddComponent<WaterFollower>().height = s.WaterHeight;
            water.transform.position = new Vector3(spawn.center.x, s.WaterHeight, spawn.center.y);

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

        [MenuItem("VinoAge/World/Build World Scene", priority = 32)]
        public static void BuildDefaultScene() => BuildWorldScene(GetOrCreateDefault());

        /// <summary>Bake + build scene + 3D preview in one go (used by automation).</summary>
        public static void BakeBuildAndPreview()
        {
            var s = GetOrCreateDefault();
            Bake(s);
            BuildWorldScene(s);
            BuildScenePreview(s, Generate(s));
        }
    }
}
