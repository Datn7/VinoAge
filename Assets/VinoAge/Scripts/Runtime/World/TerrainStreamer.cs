using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VinoAge.World
{
    /// <summary>
    /// Streams the world around the viewer.
    ///  • Endless mode: chunks are generated on worker threads from the seed (no files, no size limit).
    ///    Baked mode: chunk files are loaded async from Resources.
    ///  • vegetation scatter + mesh building on worker threads, uploads under a per-frame budget
    ///  • 4 LODs picked by distance (with hysteresis); skirts hide LOD seams; one shared material
    ///  • mesh colliders (baked on worker threads) + tree/rock capsules only near the player
    ///  • vegetation drawn with GPU instancing, culled per chunk by frustum + distance
    ///  • far chunks unloaded, objects pooled
    ///  • live: editing the WorldSettings regenerates the world immediately (edit and play mode);
    ///    with "Preview In Editor" the world also streams around the Scene view camera while editing.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(-100)]
    public class TerrainStreamer : MonoBehaviour
    {
        public WorldSettings settings;
        [Tooltip("What the world streams around. Defaults to the main camera.")]
        public Transform viewer;
        [Tooltip("Optional: placed on the ground at start (e.g. the XR Origin).")]
        public Transform snapToGround;
        public bool drawVegetation = true;
        [Tooltip("Stream the world around the Scene view camera while editing (not saved with the scene).")]
        public bool previewInEditor = true;
        public bool showStats;

        public static TerrainStreamer Instance { get; private set; }

        public int LoadedChunkCount => chunks.Count;
        public int PendingCount => requests.Count + building.Count + uploads.Count;
        public int VisibleVegetationInstances { get; private set; }
        public EndlessGenerator Generator => generator;

        const int LodCount = 4;
        const float LodHysteresis = 8f;
        const float ColliderPadding = 24f;

        sealed class Chunk
        {
            public Vector2Int coord;
            public ChunkData data;
            public VegetationChunk veg;
            public GameObject go;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public MeshCollider collider;
            public readonly Mesh[] lods = new Mesh[LodCount];
            public readonly bool[] building = new bool[LodCount];
            public int lod = -1;
            public bool colliderReady, colliderBaking;
            public readonly List<GameObject> capsules = new List<GameObject>();
            public readonly List<int> capsuleLayers = new List<int>();   // pool index per collider object (-1 = capsule)
            public Matrix4x4[][][] partMatrices;                          // [layer][part] for prefab parts with an offset
            public Vector3 origin;
            public bool unloaded, missing;
        }

        readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        readonly Dictionary<Vector2Int, ResourceRequest> requests = new Dictionary<Vector2Int, ResourceRequest>();
        readonly HashSet<Vector2Int> building = new HashSet<Vector2Int>();
        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly Queue<Action> uploads = new Queue<Action>();
        readonly Stack<GameObject> chunkPool = new Stack<GameObject>();
        readonly Stack<GameObject> capsulePool = new Stack<GameObject>();
        Stack<GameObject>[] proxyPools;
        readonly List<Vector2Int> scratch = new List<Vector2Int>();
        readonly Plane[] frustum = new Plane[6];

        BiomePalette palette;
        VegetationRule[] rules;
        VegetationVisual[] visuals;
        EndlessGenerator generator;
        Transform chunkRoot, colliderRoot;
        Camera viewerCamera;
        bool initialized;
        GameObject horizonGo;
        Mesh horizonMesh;
        Vector2 horizonCenter;
        bool horizonBuilding;
        int epoch;               // bumped on rebuild: results from older jobs are dropped
        float rebuildAt = -1f;   // debounced live rebuild

        bool Endless => settings != null && settings.mode == WorldMode.Endless;
        static bool Playing => Application.isPlaying;
        bool EditPreview => !Playing && previewInEditor;

        // ------------------------------------------------------------------ lifecycle
        void OnEnable()
        {
            WorldSettings.Changed += OnSettingsChanged;
            if (Playing) { Instance = this; return; }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += EditorTick;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
#endif
        }

        void OnDisable()
        {
            WorldSettings.Changed -= OnSettingsChanged;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorTick;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
#endif
            if (Instance == this) Instance = null;
            if (!Playing) Shutdown(); // edit-mode preview objects never outlive the component
        }

        void OnDestroy()
        {
            if (Playing) Shutdown();
        }

        void Start()
        {
            if (!Playing) return;
            if (settings == null) { Debug.LogError("[VinoAge] TerrainStreamer has no WorldSettings."); enabled = false; return; }
            Init();
            if (snapToGround != null && TryGetHeight(snapToGround.position, out float h))
            {
                var cc = snapToGround.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                snapToGround.position = new Vector3(snapToGround.position.x, h + 0.05f, snapToGround.position.z);
                if (cc != null) cc.enabled = true;
            }
        }

        void Init()
        {
            if (settings == null) return;
            if (Playing)
            {
                if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
                viewerCamera = viewer != null ? viewer.GetComponent<Camera>() : null;
                if (viewerCamera == null) viewerCamera = Camera.main;
            }

            palette = BiomePalette.From(settings);
            generator = Endless ? new EndlessGenerator(settings) : null;
            if (settings.vegetationMaterial != null) settings.vegetationMaterial.enableInstancing = true;

            var flags = Playing ? HideFlags.None : HideFlags.HideAndDontSave;
            chunkRoot = new GameObject("Chunks") { hideFlags = flags }.transform;
            chunkRoot.SetParent(transform, false);
            colliderRoot = new GameObject("Vegetation Colliders") { hideFlags = flags }.transform;
            colliderRoot.SetParent(transform, false);

            // vegetation: rules for the worker threads, visuals (prefab parts / collision proxies) for the main thread
            rules = new VegetationRule[settings.vegetation.Count];
            visuals = new VegetationVisual[rules.Length];
            proxyPools = new Stack<GameObject>[rules.Length];
            for (int i = 0; i < rules.Length; i++)
            {
                var layer = settings.vegetation[i];
                rules[i] = VegetationRule.From(layer);
                visuals[i] = VegetationVisual.From(layer, settings.vegetationMaterial, colliderRoot, flags);
                proxyPools[i] = new Stack<GameObject>();
            }
            initialized = true;

            // Ground under the player synchronously, so nobody falls through on frame 1.
            if (Playing) LoadAroundImmediate(ViewerPosition(), settings.chunkSize * 1.2f);
            UpdateHorizon(ViewerXZ(), true);
        }

        void Shutdown()
        {
            epoch++;
            foreach (var c in chunks.Values)
            {
                c.unloaded = true;
                DestroyChunkMeshes(c);
            }
            chunks.Clear();
            requests.Clear();
            building.Clear();
            uploads.Clear();
            while (mainThread.TryDequeue(out _)) { }
            chunkPool.Clear();
            capsulePool.Clear();
            if (visuals != null) foreach (var v in visuals) v?.Destroy();
            visuals = null;
            proxyPools = null;
            if (horizonMesh != null) Kill(horizonMesh);
            if (horizonGo != null) Kill(horizonGo);
            horizonMesh = null;
            horizonGo = null;
            horizonBuilding = false;
            if (chunkRoot != null) Kill(chunkRoot.gameObject);
            if (colliderRoot != null) Kill(colliderRoot.gameObject);
            chunkRoot = colliderRoot = null;
            initialized = false;
        }

        /// <summary>Throw everything away and regenerate (after the settings changed).</summary>
        public void Rebuild()
        {
            rebuildAt = -1f;
            if (!isActiveAndEnabled) return;
            Shutdown();
            if (Playing || EditPreview) Init();
        }

        void OnSettingsChanged(WorldSettings s)
        {
            if (s != settings) return;
            if (Playing && Time.timeSinceLevelLoad < 1f) return; // asset (re)load at startup, not an edit
            rebuildAt = Time.realtimeSinceStartup + 0.35f; // debounce slider drags
        }

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Playing) Destroy(o);
            else DestroyImmediate(o);
        }

        Vector3 ViewerPosition()
        {
#if UNITY_EDITOR
            if (!Playing)
            {
                var sv = UnityEditor.SceneView.lastActiveSceneView;
                if (sv != null && sv.camera != null) return sv.camera.transform.position;
            }
#endif
            var t = viewer != null ? viewer : transform;
            return t.position;
        }

        Vector2 ViewerXZ()
        {
            var p = ViewerPosition();
            return new Vector2(p.x, p.z);
        }

        // ------------------------------------------------------------------ public API
        /// <summary>Ground height (meters) at a world position, if that chunk is loaded.</summary>
        public bool TryGetHeight(Vector3 worldPos, out float height)
        {
            height = 0;
            if (settings == null) return false;
            var coord = new Vector2Int(Mathf.FloorToInt(worldPos.x / settings.chunkSize),
                Mathf.FloorToInt(worldPos.z / settings.chunkSize));
            if (chunks.TryGetValue(coord, out var c) && c.data != null)
            {
                float lx = (worldPos.x - c.origin.x) / settings.Spacing, lz = (worldPos.z - c.origin.z) / settings.Spacing;
                height = c.data.SampleHeight01(lx, lz) * settings.heightScale;
                return true;
            }
            if (generator != null) // endless worlds know the height everywhere, loaded or not
            {
                height = generator.Height01(worldPos.x, worldPos.z) * settings.heightScale;
                return true;
            }
            return false;
        }

        /// <summary>Synchronously load every chunk within radius (spawn, teleports, screenshots).</summary>
        public void LoadAroundImmediate(Vector3 worldPos, float radius)
        {
            if (!initialized) Init();
            if (!initialized) return;
            var p = new Vector2(worldPos.x, worldPos.z);
            foreach (var coord in CoordsInRadius(p, radius)) LoadImmediate(coord, DistanceToChunk(p, coord));
            if (!horizonBuilding) UpdateHorizon(p, true);
        }

        // ------------------------------------------------------------------ update loop
        void Update()
        {
            if (Playing) Tick();
        }

#if UNITY_EDITOR
        void EditorTick()
        {
            if (this == null || Playing) return;
            if (!previewInEditor || settings == null)
            {
                if (initialized) Shutdown();
                return;
            }
            if (!initialized) Init();
            int before = chunks.Count + uploads.Count;
            Tick();
            if (chunks.Count + uploads.Count != before || uploads.Count > 0) UnityEditor.SceneView.RepaintAll();
        }
#endif

        void Tick()
        {
            if (settings == null) return;
            if (rebuildAt > 0 && Time.realtimeSinceStartup >= rebuildAt) Rebuild();
            if (!initialized) return;

            while (mainThread.TryDequeue(out var a)) a();
            int budget = Playing ? settings.maxMeshUploadsPerFrame : settings.maxMeshUploadsPerFrame * 3;
            for (int i = 0; i < budget && uploads.Count > 0; i++) uploads.Dequeue()();

            var p = ViewerXZ();
            RequestLoads(p);
            PollRequests();
            UnloadFar(p);
            foreach (var c in chunks.Values) UpdateChunk(c, p);
            UpdateHorizon(p, false);
        }

        // ------------------------------------------------------------------ horizon (far terrain)
        /// <summary>
        /// One coarse mesh of the surrounding kilometres, so mountain ranges stay visible past the
        /// streamed chunks. Built on a worker thread, re-centred in steps as the viewer moves.
        /// Near the viewer it sinks well below the real chunks so it never pokes through.
        /// </summary>
        void UpdateHorizon(Vector2 p, bool immediate)
        {
            if (generator == null || settings.horizonDistance <= settings.loadRadius || settings.terrainMaterial == null) return;
            int res = Mathf.Clamp(settings.horizonResolution, 16, 254);
            float cell = 2f * settings.horizonDistance / res;
            float snap = cell * 2f;
            var center = new Vector2(Mathf.Round(p.x / snap) * snap, Mathf.Round(p.y / snap) * snap);
            if (horizonBuilding || (horizonGo != null && center == horizonCenter)) return;

            var gen = generator;
            var pal = palette;
            float hs = settings.heightScale, wl = settings.waterLevel;
            // chunks are guaranteed within (loadRadius - recentre offset) of the ring centre
            float covered = settings.loadRadius - snap * 0.71f;
            float inner0 = covered - cell * 2f, inner1 = covered;
            int myEpoch = epoch;
            if (immediate)
            {
                ApplyHorizon(BuildHorizon(gen, pal, center, res, cell, hs, wl, inner0, inner1), center);
                return;
            }
            horizonBuilding = true;
            Task.Run(() =>
            {
                try
                {
                    var arrays = BuildHorizon(gen, pal, center, res, cell, hs, wl, inner0, inner1);
                    mainThread.Enqueue(() =>
                    {
                        horizonBuilding = false;
                        if (myEpoch == epoch) ApplyHorizon(arrays, center);
                    });
                }
                catch (Exception e)
                {
                    mainThread.Enqueue(() => { horizonBuilding = false; Debug.LogException(e); });
                }
            });
        }

        static MeshArrays BuildHorizon(EndlessGenerator gen, BiomePalette pal, Vector2 center, int res, float cell,
            float heightScale, float waterLevel, float inner0, float inner1)
        {
            int n = res + 1;
            float half = res * cell * 0.5f;
            var near = new List<Settlement>();
            gen.SettlementsNear(center - Vector2.one * half, center + Vector2.one * half, near);
            var h01 = new float[n * n];
            var moist = new float[n * n];
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                gen.Sample(center.x - half + x * cell, center.y - half + z * cell, near, out float h, out float m);
                h01[z * n + x] = h;
                moist[z * n + x] = m;
            }
            var verts = new Vector3[n * n];
            var normals = new Vector3[n * n];
            var colors = new Color32[n * n];
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                float lx = -half + x * cell, lz = -half + z * cell;
                float d = Mathf.Sqrt(lx * lx + lz * lz);
                float t = Mathf.Clamp01((d - inner0) / Mathf.Max(1f, inner1 - inner0));
                float sink = Mathf.Lerp(40f, 1.5f, t * t * (3 - 2 * t)); // deep under the chunks, just below them at the streaming edge
                float y = h01[i] * heightScale - sink;
                verts[i] = new Vector3(lx, y, lz);
                float hl = h01[z * n + Mathf.Max(0, x - 1)], hr = h01[z * n + Mathf.Min(n - 1, x + 1)];
                float hd = h01[Mathf.Max(0, z - 1) * n + x], hu = h01[Mathf.Min(n - 1, z + 1) * n + x];
                var nrm = new Vector3((hl - hr) * heightScale, 2f * cell, (hd - hu) * heightScale).normalized;
                normals[i] = nrm;
                float slope = Mathf.Acos(Mathf.Clamp(nrm.y, -1f, 1f)) * Mathf.Rad2Deg;
                colors[i] = pal.VertexColor(h01[i], slope * 1.6f, moist[i], x * 7919, z * 104729);
                if (h01[i] < waterLevel) colors[i] = Color32.Lerp(colors[i], new Color32(38, 80, 105, 0), 0.6f);
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            var idx = new int[res * res * 6];
            int k = 0;
            for (int z = 0; z < res; z++)
            for (int x = 0; x < res; x++)
            {
                int v00 = z * n + x, v10 = v00 + 1, v01 = v00 + n, v11 = v01 + 1;
                idx[k++] = v00; idx[k++] = v01; idx[k++] = v11;
                idx[k++] = v00; idx[k++] = v11; idx[k++] = v10;
            }
            var b = new Bounds();
            b.SetMinMax(new Vector3(-half, minY, -half), new Vector3(half, maxY, half));
            return new MeshArrays { vertices = verts, normals = normals, colors = colors, indices = idx, bounds = b };
        }

        void ApplyHorizon(MeshArrays arrays, Vector2 center)
        {
            if (!initialized) return;
            if (horizonGo == null)
            {
                horizonGo = new GameObject("Horizon", typeof(MeshFilter), typeof(MeshRenderer))
                {
                    hideFlags = chunkRoot.gameObject.hideFlags
                };
                horizonGo.transform.SetParent(transform, false);
                horizonGo.layer = gameObject.layer;
                var r = horizonGo.GetComponent<MeshRenderer>();
                r.sharedMaterial = settings.terrainMaterial;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
            var old = horizonMesh;
            horizonMesh = arrays.ToMesh("Horizon");
            if (!Playing) horizonMesh.hideFlags = HideFlags.HideAndDontSave;
            horizonMesh.UploadMeshData(true);
            horizonGo.GetComponent<MeshFilter>().sharedMesh = horizonMesh;
            horizonGo.transform.position = new Vector3(center.x, 0f, center.y);
            horizonCenter = center;
            if (old != null) Kill(old);
        }

        bool InWorld(int x, int z) => Endless || (x >= 0 && z >= 0 && x < settings.chunksX && z < settings.chunksZ);

        IEnumerable<Vector2Int> CoordsInRadius(Vector2 p, float radius)
        {
            float cs = settings.chunkSize;
            int x0 = Mathf.FloorToInt((p.x - radius) / cs), x1 = Mathf.FloorToInt((p.x + radius) / cs);
            int z0 = Mathf.FloorToInt((p.y - radius) / cs), z1 = Mathf.FloorToInt((p.y + radius) / cs);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (!InWorld(x, z)) continue;
                var coord = new Vector2Int(x, z);
                if (DistanceToChunk(p, coord) <= radius) yield return coord;
            }
        }

        float DistanceToChunk(Vector2 p, Vector2Int coord)
        {
            float cs = settings.chunkSize;
            float dx = Mathf.Max(coord.x * cs - p.x, 0, p.x - (coord.x + 1) * cs);
            float dz = Mathf.Max(coord.y * cs - p.y, 0, p.y - (coord.y + 1) * cs);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void RequestLoads(Vector2 p)
        {
            scratch.Clear();
            foreach (var coord in CoordsInRadius(p, settings.loadRadius))
                if (!chunks.ContainsKey(coord) && !requests.ContainsKey(coord) && !building.Contains(coord))
                    scratch.Add(coord);
            if (scratch.Count == 0) return;
            scratch.Sort((a, b) => DistanceToChunk(p, a).CompareTo(DistanceToChunk(p, b))); // nearest first
            int max = Playing ? settings.maxConcurrentLoads : Mathf.Max(settings.maxConcurrentLoads, SystemInfo.processorCount);
            foreach (var coord in scratch)
            {
                if (requests.Count + building.Count >= max) break;
                if (Endless) StartBuild(coord, null, DistanceToChunk(p, coord));
                else requests.Add(coord, Resources.LoadAsync<TextAsset>(settings.ChunkResourcePath(coord.x, coord.y)));
            }
        }

        void PollRequests()
        {
            if (requests.Count == 0) return;
            scratch.Clear();
            foreach (var kv in requests) if (kv.Value.isDone) scratch.Add(kv.Key);
            var p = ViewerXZ();
            foreach (var coord in scratch)
            {
                var asset = requests[coord].asset as TextAsset;
                requests.Remove(coord);
                if (asset == null)
                {
                    Debug.LogWarning($"[VinoAge] Missing chunk {coord}. Bake the world in VinoAge > Terrain Generator.");
                    chunks[coord] = new Chunk { coord = coord, missing = true }; // don't retry every frame
                    continue;
                }
                var bytes = asset.bytes;
                Resources.UnloadAsset(asset);
                StartBuild(coord, bytes, DistanceToChunk(p, coord));
            }
        }

        /// <summary>Worker thread: decode or generate → scatter vegetation → first mesh at the LOD it needs.</summary>
        void StartBuild(Vector2Int coord, byte[] bytes, float distance)
        {
            building.Add(coord);
            var origin = new Vector3(coord.x * settings.chunkSize, 0, coord.y * settings.chunkSize);
            float cs = settings.chunkSize, sp = settings.Spacing, hs = settings.heightScale;
            int seed = settings.seed, myEpoch = epoch;
            int firstLod = DesiredLod(distance, -1);
            var gen = generator;
            var localRules = rules;
            var localPalette = palette;
            Task.Run(() =>
            {
                try
                {
                    var data = gen != null ? gen.BuildChunk(coord.x, coord.y) : ChunkData.Decode(bytes, coord.x, coord.y);
                    var veg = VegetationScatter.Build(data, localRules, origin, cs, sp, hs, localPalette, seed);
                    var mesh = ChunkMeshBuilder.Build(data, 1 << firstLod, sp, hs, localPalette);
                    mainThread.Enqueue(() => { if (myEpoch == epoch) OnChunkBuilt(coord, data, veg, mesh, firstLod); });
                }
                catch (Exception e)
                {
                    mainThread.Enqueue(() =>
                    {
                        if (myEpoch != epoch) return;
                        building.Remove(coord);
                        Debug.LogException(e);
                    });
                }
            });
        }

        void OnChunkBuilt(Vector2Int coord, ChunkData data, VegetationChunk veg, MeshArrays firstMesh, int firstLod)
        {
            building.Remove(coord);
            if (chunks.ContainsKey(coord)) return;
            if (DistanceToChunk(ViewerXZ(), coord) > settings.loadRadius + settings.unloadPadding) return;
            var c = CreateChunk(coord, data, veg);
            c.building[firstLod] = true;
            uploads.Enqueue(() => FinishLod(c, firstLod, firstMesh));
        }

        void LoadImmediate(Vector2Int coord, float distance)
        {
            if (chunks.TryGetValue(coord, out var existing))
            {
                // already streaming in but no mesh yet: finish it now, or it would be a hole
                if (existing.data != null && existing.lod < 0)
                {
                    int l = DesiredLod(distance, -1);
                    FinishLod(existing, l, ChunkMeshBuilder.Build(existing.data, 1 << l, settings.Spacing, settings.heightScale, palette));
                }
                return;
            }
            ChunkData data;
            if (generator != null) data = generator.BuildChunk(coord.x, coord.y);
            else
            {
                var asset = Resources.Load<TextAsset>(settings.ChunkResourcePath(coord.x, coord.y));
                if (asset == null)
                {
                    Debug.LogWarning($"[VinoAge] Missing chunk {coord}. Bake the world in VinoAge > Terrain Generator.");
                    return;
                }
                data = ChunkData.Decode(asset.bytes, coord.x, coord.y);
                Resources.UnloadAsset(asset);
            }
            var origin = new Vector3(coord.x * settings.chunkSize, 0, coord.y * settings.chunkSize);
            var veg = VegetationScatter.Build(data, rules, origin, settings.chunkSize, settings.Spacing,
                settings.heightScale, palette, settings.seed);
            var c = CreateChunk(coord, data, veg);
            bool physics = Playing && distance <= settings.colliderRadius;
            int lod = physics ? 0 : DesiredLod(distance, -1);
            FinishLod(c, lod, ChunkMeshBuilder.Build(data, 1 << lod, settings.Spacing, settings.heightScale, palette));
            if (!physics) return;
            var mesh = c.lods[0];
            Physics.BakeMesh(mesh.GetEntityId(), false);
            c.collider.sharedMesh = mesh;
            c.collider.enabled = true;
            c.colliderReady = true;
            SpawnCapsules(c);
        }

        Chunk CreateChunk(Vector2Int coord, ChunkData data, VegetationChunk veg)
        {
            var c = new Chunk
            {
                coord = coord, data = data, veg = veg,
                origin = new Vector3(coord.x * settings.chunkSize, 0, coord.y * settings.chunkSize)
            };
            c.go = chunkPool.Count > 0 ? chunkPool.Pop() : NewChunkObject();
            c.go.name = $"Chunk {coord.x},{coord.y}";
            c.go.transform.position = c.origin;
            c.filter = c.go.GetComponent<MeshFilter>();
            c.renderer = c.go.GetComponent<MeshRenderer>();
            c.collider = c.go.GetComponent<MeshCollider>();
            c.collider.enabled = false;
            c.renderer.enabled = false;
            c.go.SetActive(true);
            chunks[coord] = c;
            return c;
        }

        GameObject NewChunkObject()
        {
            var go = new GameObject("Chunk", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
            go.hideFlags = chunkRoot.gameObject.hideFlags;
            go.transform.SetParent(chunkRoot, false);
            go.layer = gameObject.layer;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = settings.terrainMaterial;
            r.shadowCastingMode = settings.terrainCastsShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = true;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            go.GetComponent<MeshCollider>().cookingOptions = MeshColliderCookingOptions.None;
            return go;
        }

        int DesiredLod(float dist, int current)
        {
            int Lod(float d)
            {
                int l = 0;
                var t = settings.lodDistances;
                for (int i = 0; i < t.Length && i < LodCount - 1; i++) if (d > t[i]) l = i + 1;
                return l;
            }
            int lo = Lod(dist - LodHysteresis), hi = Lod(dist + LodHysteresis);
            if (current >= lo && current <= hi) return current;
            return Lod(dist);
        }

        void UpdateChunk(Chunk c, Vector2 p)
        {
            if (c.unloaded || c.data == null) return;
            float dist = DistanceToChunk(p, c.coord);

            int want = DesiredLod(dist, c.lod);
            if (c.lods[want] != null)
            {
                if (c.lod != want) SetLod(c, want);
            }
            else ScheduleLod(c, want);

            if (!Playing) return; // no physics in the editor preview

            bool needCollider = dist <= settings.colliderRadius;
            if (needCollider && !c.colliderReady && !c.colliderBaking)
            {
                if (c.lods[0] == null) ScheduleLod(c, 0);
                else BakeCollider(c);
            }
            else if (!needCollider && dist > settings.colliderRadius + ColliderPadding && c.colliderReady)
            {
                c.collider.enabled = false;
                c.collider.sharedMesh = null;
                c.colliderReady = false;
                ReleaseCapsules(c);
            }
        }

        void SetLod(Chunk c, int lod)
        {
            c.lod = lod;
            c.filter.sharedMesh = c.lods[lod];
            c.renderer.enabled = true;
        }

        void ScheduleLod(Chunk c, int lod)
        {
            if (c.building[lod]) return;
            c.building[lod] = true;
            var data = c.data;
            int step = 1 << lod, myEpoch = epoch;
            float sp = settings.Spacing, hs = settings.heightScale;
            var pal = palette;
            Task.Run(() =>
            {
                try
                {
                    var arrays = ChunkMeshBuilder.Build(data, step, sp, hs, pal);
                    mainThread.Enqueue(() => { if (myEpoch == epoch) uploads.Enqueue(() => FinishLod(c, lod, arrays)); });
                }
                catch (Exception e)
                {
                    mainThread.Enqueue(() => { c.building[lod] = false; Debug.LogException(e); });
                }
            });
        }

        void FinishLod(Chunk c, int lod, MeshArrays arrays)
        {
            c.building[lod] = false;
            if (c.unloaded) return;
            var mesh = arrays.ToMesh($"Terrain {c.coord.x},{c.coord.y} L{lod}");
            if (!Playing) mesh.hideFlags = HideFlags.HideAndDontSave;
            if (lod != 0) mesh.UploadMeshData(true); // free CPU copy; LOD0 stays readable for physics
            if (c.lods[lod] != null) Kill(c.lods[lod]);
            c.lods[lod] = mesh;
            if (c.lod < 0 || DesiredLod(DistanceToChunk(ViewerXZ(), c.coord), c.lod) == lod) SetLod(c, lod);
        }

        void BakeCollider(Chunk c)
        {
            c.colliderBaking = true;
            var mesh = c.lods[0];
            var id = mesh.GetEntityId();
            int myEpoch = epoch;
            Task.Run(() =>
            {
                try { Physics.BakeMesh(id, false); }
                catch (Exception e) { mainThread.Enqueue(() => Debug.LogException(e)); }
                mainThread.Enqueue(() =>
                {
                    c.colliderBaking = false;
                    if (myEpoch != epoch || c.unloaded || mesh == null) return;
                    c.collider.sharedMesh = mesh;
                    c.collider.enabled = true;
                    c.colliderReady = true;
                    SpawnCapsules(c);
                });
            });
        }

        /// <summary>Collision near the player: the prefab's own colliders (pooled proxies) or a capsule.</summary>
        void SpawnCapsules(Chunk c)
        {
            if (c.veg == null) return;
            for (int li = 0; li < rules.Length; li++)
            {
                var r = rules[li];
                if (!r.collider) continue;
                var template = visuals[li].colliderTemplate;
                foreach (var m in c.veg.matrices[li])
                {
                    GameObject go;
                    var pos = m.GetPosition();
                    float scale = m.lossyScale.x;
                    if (template != null)
                    {
                        go = proxyPools[li].Count > 0 ? proxyPools[li].Pop() : Instantiate(template, colliderRoot);
                        go.transform.SetPositionAndRotation(pos, m.rotation);
                        go.transform.localScale = m.lossyScale;
                        c.capsuleLayers.Add(li);
                    }
                    else
                    {
                        go = capsulePool.Count > 0 ? capsulePool.Pop() : NewCapsule();
                        go.transform.position = pos;
                        var cap = go.GetComponent<CapsuleCollider>();
                        cap.radius = r.colliderRadius * scale;
                        cap.height = r.colliderHeight * scale;
                        cap.center = new Vector3(0, cap.height * 0.5f, 0);
                        c.capsuleLayers.Add(-1);
                    }
                    go.SetActive(true);
                    c.capsules.Add(go);
                }
            }
        }

        GameObject NewCapsule()
        {
            var go = new GameObject("Veg Collider", typeof(CapsuleCollider));
            go.transform.SetParent(colliderRoot, false);
            go.layer = gameObject.layer;
            return go;
        }

        void ReleaseCapsules(Chunk c)
        {
            for (int i = 0; i < c.capsules.Count; i++)
            {
                var go = c.capsules[i];
                if (go == null) continue;
                go.SetActive(false);
                int li = c.capsuleLayers[i];
                if (li >= 0 && proxyPools != null && li < proxyPools.Length) proxyPools[li].Push(go);
                else capsulePool.Push(go);
            }
            c.capsules.Clear();
            c.capsuleLayers.Clear();
        }

        void UnloadFar(Vector2 p)
        {
            scratch.Clear();
            float limit = settings.loadRadius + settings.unloadPadding;
            foreach (var kv in chunks)
                if (DistanceToChunk(p, kv.Key) > limit) scratch.Add(kv.Key);
            foreach (var coord in scratch)
            {
                var c = chunks[coord];
                chunks.Remove(coord);
                c.unloaded = true;
                if (c.go != null)
                {
                    ReleaseCapsules(c);
                    c.collider.sharedMesh = null;
                    c.filter.sharedMesh = null;
                    c.go.SetActive(false);
                    chunkPool.Push(c.go);
                }
                DestroyChunkMeshes(c);
            }
        }

        static void DestroyChunkMeshes(Chunk c)
        {
            for (int i = 0; i < LodCount; i++)
            {
                if (c.lods[i] != null) Kill(c.lods[i]);
                c.lods[i] = null;
            }
        }

        // ------------------------------------------------------------------ vegetation rendering
        void LateUpdate()
        {
            if (!Playing) return;
            DrawVegetation(viewerCamera, ViewerXZ(), null);
        }

        // Edit mode: draw for each Scene/Game view camera as it renders.
        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (Playing || !initialized || cam == null) return;
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            DrawVegetation(cam, new Vector2(cam.transform.position.x, cam.transform.position.z), cam);
        }

        void DrawVegetation(Camera cullCamera, Vector2 p, Camera target)
        {
            VisibleVegetationInstances = 0;
            if (!initialized || !drawVegetation || settings == null || settings.vegetationMaterial == null || cullCamera == null) return;
            GeometryUtility.CalculateFrustumPlanes(cullCamera, frustum);

            foreach (var c in chunks.Values)
            {
                if (c.unloaded || c.veg == null || c.lod < 0) continue;
                var b = c.veg.bounds;
                b.Expand(20f); // stereo cameras see a bit more than the center eye
                if (!GeometryUtility.TestPlanesAABB(frustum, b)) continue;
                float dist = DistanceToChunk(p, c.coord);
                var rp = new RenderParams(settings.vegetationMaterial)
                {
                    camera = target,
                    shadowCastingMode = ShadowCastingMode.Off,
                    receiveShadows = true,
                    layer = gameObject.layer,
                    worldBounds = c.veg.bounds,
                    lightProbeUsage = LightProbeUsage.Off,
                    motionVectorMode = MotionVectorGenerationMode.ForceNoMotion
                };
                for (int li = 0; li < rules.Length; li++)
                {
                    if (dist > rules[li].drawDistance) continue;
                    var baseMatrices = c.veg.matrices[li];
                    if (baseMatrices.Length == 0) continue;
                    var parts = visuals[li].parts;
                    for (int pi = 0; pi < parts.Length; pi++)
                    {
                        var part = parts[pi];
                        if (part.mesh == null || part.material == null) continue;
                        var m = part.identity ? baseMatrices : PartMatrices(c, li, pi, part.local);
                        rp.material = part.material;
                        for (int start = 0; start < m.Length; start += 1023)
                        {
                            int count = Mathf.Min(1023, m.Length - start);
                            Graphics.RenderMeshInstanced(rp, part.mesh, part.subMesh, m, count, start);
                            if (pi == 0) VisibleVegetationInstances += count;
                        }
                    }
                }
            }
        }

        /// <summary>Instance matrices for a prefab part that sits off the prefab's pivot (cached per chunk).</summary>
        Matrix4x4[] PartMatrices(Chunk c, int layer, int part, Matrix4x4 local)
        {
            c.partMatrices ??= new Matrix4x4[rules.Length][][];
            c.partMatrices[layer] ??= new Matrix4x4[visuals[layer].parts.Length][];
            var cached = c.partMatrices[layer][part];
            if (cached != null) return cached;
            var src = c.veg.matrices[layer];
            cached = new Matrix4x4[src.Length];
            for (int i = 0; i < src.Length; i++) cached[i] = src[i] * local;
            c.partMatrices[layer][part] = cached;
            return cached;
        }

        void OnGUI()
        {
            if (!showStats || !Playing) return;
            GUI.Label(new Rect(10, 10, 700, 22),
                $"{(Endless ? "Endless" : "Baked")}  chunks {chunks.Count}  building {PendingCount}  vegetation {VisibleVegetationInstances}  " +
                $"pos {ViewerXZ():0}");
        }
    }
}
