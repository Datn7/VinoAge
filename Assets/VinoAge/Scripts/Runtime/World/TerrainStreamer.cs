using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace VinoAge.World
{
    /// <summary>
    /// Streams the baked world around the viewer:
    ///  • async load of chunk files (Resources) → decode + vegetation scatter on worker threads
    ///  • 4 LODs picked by distance (with hysteresis), meshes built on worker threads,
    ///    uploaded on the main thread under a per-frame budget (no hitches)
    ///  • skirts hide LOD seams; one shared material (SRP Batcher)
    ///  • mesh colliders (baked on worker threads) + tree/rock capsules only near the player
    ///  • vegetation drawn with GPU instancing, culled per chunk by frustum + distance
    ///  • chunks far away are unloaded and their objects pooled
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TerrainStreamer : MonoBehaviour
    {
        public WorldSettings settings;
        [Tooltip("What the world streams around. Defaults to the main camera.")]
        public Transform viewer;
        [Tooltip("Optional: placed on the ground at start (e.g. the XR Origin).")]
        public Transform snapToGround;
        public bool drawVegetation = true;
        public bool showStats;

        public static TerrainStreamer Instance { get; private set; }

        public int LoadedChunkCount => chunks.Count;
        public int VisibleVegetationInstances { get; private set; }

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
            public Vector3 origin;
            public bool unloaded;
        }

        readonly Dictionary<Vector2Int, Chunk> chunks = new Dictionary<Vector2Int, Chunk>();
        readonly Dictionary<Vector2Int, ResourceRequest> requests = new Dictionary<Vector2Int, ResourceRequest>();
        readonly HashSet<Vector2Int> decoding = new HashSet<Vector2Int>();
        readonly ConcurrentQueue<Action> mainThread = new ConcurrentQueue<Action>();
        readonly Queue<Action> uploads = new Queue<Action>();
        readonly Stack<GameObject> chunkPool = new Stack<GameObject>();
        readonly Stack<GameObject> capsulePool = new Stack<GameObject>();
        readonly List<Vector2Int> scratch = new List<Vector2Int>();
        readonly Plane[] frustum = new Plane[6];

        BiomePalette palette;
        VegetationRule[] rules;
        Mesh[] vegMeshes;
        Transform chunkRoot, colliderRoot;
        Camera viewerCamera;

        // ------------------------------------------------------------------ lifecycle
        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var c in chunks.Values) DestroyChunkMeshes(c);
        }

        void Start()
        {
            if (settings == null) { Debug.LogError("[VinoAge] TerrainStreamer has no WorldSettings."); enabled = false; return; }
            if (viewer == null && Camera.main != null) viewer = Camera.main.transform;
            viewerCamera = viewer != null ? viewer.GetComponent<Camera>() : null;
            if (viewerCamera == null) viewerCamera = Camera.main;

            palette = BiomePalette.From(settings);
            rules = new VegetationRule[settings.vegetation.Count];
            vegMeshes = new Mesh[rules.Length];
            for (int i = 0; i < rules.Length; i++)
            {
                var layer = settings.vegetation[i];
                rules[i] = VegetationRule.From(layer);
                vegMeshes[i] = layer.shape == VegetationShape.Custom && layer.customMesh != null
                    ? layer.customMesh
                    : ProceduralVegetationMeshes.Get(layer.shape);
            }
            if (settings.vegetationMaterial != null) settings.vegetationMaterial.enableInstancing = true;

            chunkRoot = new GameObject("Chunks").transform;
            chunkRoot.SetParent(transform, false);
            colliderRoot = new GameObject("Vegetation Colliders").transform;
            colliderRoot.SetParent(transform, false);

            // Load the ground under the player synchronously so nobody falls through on frame 1.
            var p = ViewerXZ();
            foreach (var coord in CoordsInRadius(p, settings.chunkSize * 1.2f)) LoadImmediate(coord);

            if (snapToGround != null && TryGetHeight(snapToGround.position, out float h))
            {
                var cc = snapToGround.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                snapToGround.position = new Vector3(snapToGround.position.x, h + 0.05f, snapToGround.position.z);
                if (cc != null) cc.enabled = true;
            }
        }

        Vector2 ViewerXZ()
        {
            var t = viewer != null ? viewer : transform;
            return new Vector2(t.position.x, t.position.z);
        }

        // ------------------------------------------------------------------ public API
        /// <summary>Ground height (meters) at a world position, if that chunk is loaded.</summary>
        public bool TryGetHeight(Vector3 worldPos, out float height)
        {
            height = 0;
            var coord = new Vector2Int(Mathf.FloorToInt(worldPos.x / settings.chunkSize),
                Mathf.FloorToInt(worldPos.z / settings.chunkSize));
            if (!chunks.TryGetValue(coord, out var c) || c.data == null) return false;
            float lx = (worldPos.x - c.origin.x) / settings.Spacing, lz = (worldPos.z - c.origin.z) / settings.Spacing;
            height = c.data.SampleHeight01(lx, lz) * settings.heightScale;
            return true;
        }

        // ------------------------------------------------------------------ update loop
        void Update()
        {
            while (mainThread.TryDequeue(out var a)) a();
            for (int i = 0; i < settings.maxMeshUploadsPerFrame && uploads.Count > 0; i++) uploads.Dequeue()();

            var p = ViewerXZ();
            RequestLoads(p);
            PollRequests();
            UnloadFar(p);
            foreach (var c in chunks.Values) UpdateChunk(c, p);
        }

        IEnumerable<Vector2Int> CoordsInRadius(Vector2 p, float radius)
        {
            float cs = settings.chunkSize;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((p.x - radius) / cs));
            int x1 = Mathf.Min(settings.chunksX - 1, Mathf.FloorToInt((p.x + radius) / cs));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((p.y - radius) / cs));
            int z1 = Mathf.Min(settings.chunksZ - 1, Mathf.FloorToInt((p.y + radius) / cs));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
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
                if (!chunks.ContainsKey(coord) && !requests.ContainsKey(coord) && !decoding.Contains(coord))
                    scratch.Add(coord);
            // nearest first
            scratch.Sort((a, b) => DistanceToChunk(p, a).CompareTo(DistanceToChunk(p, b)));
            foreach (var coord in scratch)
            {
                if (requests.Count + decoding.Count >= settings.maxConcurrentLoads) break;
                var req = Resources.LoadAsync<TextAsset>(settings.ChunkResourcePath(coord.x, coord.y));
                requests.Add(coord, req);
            }
        }

        void PollRequests()
        {
            scratch.Clear();
            foreach (var kv in requests) if (kv.Value.isDone) scratch.Add(kv.Key);
            foreach (var coord in scratch)
            {
                var asset = requests[coord].asset as TextAsset;
                requests.Remove(coord);
                if (asset == null)
                {
                    Debug.LogWarning($"[VinoAge] Missing chunk {coord}. Bake the world in VinoAge > Terrain Generator.");
                    chunks[coord] = new Chunk { coord = coord, unloaded = true }; // don't retry every frame
                    continue;
                }
                var bytes = asset.bytes;
                Resources.UnloadAsset(asset);
                decoding.Add(coord);
                var origin = new Vector3(coord.x * settings.chunkSize, 0, coord.y * settings.chunkSize);
                float cs = settings.chunkSize, sp = settings.Spacing, hs = settings.heightScale;
                int seed = settings.seed;
                var localRules = rules;
                var localPalette = palette;
                Task.Run(() =>
                {
                    try
                    {
                        var data = ChunkData.Decode(bytes, coord.x, coord.y);
                        var veg = VegetationScatter.Build(data, localRules, origin, cs, sp, hs, localPalette, seed);
                        var lod = ChunkMeshBuilder.Build(data, 1 << 2, sp, hs, localPalette); // coarse first
                        mainThread.Enqueue(() => OnChunkDecoded(coord, data, veg, lod, 2));
                    }
                    catch (Exception e)
                    {
                        mainThread.Enqueue(() => { decoding.Remove(coord); Debug.LogException(e); });
                    }
                });
            }
        }

        void OnChunkDecoded(Vector2Int coord, ChunkData data, VegetationChunk veg, MeshArrays firstMesh, int firstLod)
        {
            decoding.Remove(coord);
            if (DistanceToChunk(ViewerXZ(), coord) > settings.loadRadius + settings.unloadPadding) return;
            var c = CreateChunk(coord, data, veg);
            c.building[firstLod] = true;
            uploads.Enqueue(() => FinishLod(c, firstLod, firstMesh));
        }

        void LoadImmediate(Vector2Int coord)
        {
            if (chunks.ContainsKey(coord)) return;
            var asset = Resources.Load<TextAsset>(settings.ChunkResourcePath(coord.x, coord.y));
            if (asset == null)
            {
                Debug.LogWarning($"[VinoAge] Missing chunk {coord}. Bake the world in VinoAge > Terrain Generator.");
                return;
            }
            var data = ChunkData.Decode(asset.bytes, coord.x, coord.y);
            Resources.UnloadAsset(asset);
            var origin = new Vector3(coord.x * settings.chunkSize, 0, coord.y * settings.chunkSize);
            var veg = VegetationScatter.Build(data, rules, origin, settings.chunkSize, settings.Spacing,
                settings.heightScale, palette, settings.seed);
            var c = CreateChunk(coord, data, veg);
            FinishLod(c, 0, ChunkMeshBuilder.Build(data, 1, settings.Spacing, settings.heightScale, palette));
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

            // physics only near the player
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
            int step = 1 << lod;
            float sp = settings.Spacing, hs = settings.heightScale;
            var pal = palette;
            Task.Run(() =>
            {
                try
                {
                    var arrays = ChunkMeshBuilder.Build(data, step, sp, hs, pal);
                    mainThread.Enqueue(() => uploads.Enqueue(() => FinishLod(c, lod, arrays)));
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
            if (lod != 0) mesh.UploadMeshData(true); // free CPU copy; LOD0 stays readable for physics
            c.lods[lod] = mesh;
            if (c.lod < 0 || DesiredLod(DistanceToChunk(ViewerXZ(), c.coord), c.lod) == lod) SetLod(c, lod);
        }

        void BakeCollider(Chunk c)
        {
            c.colliderBaking = true;
            var mesh = c.lods[0];
            var id = mesh.GetEntityId();
            Task.Run(() =>
            {
                try { Physics.BakeMesh(id, false); }
                catch (Exception e) { mainThread.Enqueue(() => Debug.LogException(e)); }
                mainThread.Enqueue(() =>
                {
                    c.colliderBaking = false;
                    if (c.unloaded || mesh == null) return;
                    c.collider.sharedMesh = mesh;
                    c.collider.enabled = true;
                    c.colliderReady = true;
                    SpawnCapsules(c);
                });
            });
        }

        void SpawnCapsules(Chunk c)
        {
            if (c.veg == null) return;
            for (int li = 0; li < rules.Length; li++)
            {
                var r = rules[li];
                if (!r.collider) continue;
                foreach (var s in c.veg.colliders[li])
                {
                    var go = capsulePool.Count > 0 ? capsulePool.Pop() : NewCapsule();
                    go.transform.position = new Vector3(s.x, s.y, s.z);
                    var cap = go.GetComponent<CapsuleCollider>();
                    cap.radius = r.colliderRadius * s.w;
                    cap.height = r.colliderHeight * s.w;
                    cap.center = new Vector3(0, cap.height * 0.5f, 0);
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
            foreach (var go in c.capsules)
            {
                go.SetActive(false);
                capsulePool.Push(go);
            }
            c.capsules.Clear();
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
                if (c.lods[i] != null) Destroy(c.lods[i]);
                c.lods[i] = null;
            }
        }

        // ------------------------------------------------------------------ vegetation rendering
        void LateUpdate()
        {
            VisibleVegetationInstances = 0;
            if (!drawVegetation || settings.vegetationMaterial == null || viewerCamera == null) return;
            GeometryUtility.CalculateFrustumPlanes(viewerCamera, frustum);
            var p = ViewerXZ();

            foreach (var c in chunks.Values)
            {
                if (c.unloaded || c.veg == null || c.lod < 0) continue;
                var b = c.veg.bounds;
                b.Expand(20f); // stereo cameras see a bit more than the center eye
                if (!GeometryUtility.TestPlanesAABB(frustum, b)) continue;
                float dist = DistanceToChunk(p, c.coord);
                var rp = new RenderParams(settings.vegetationMaterial)
                {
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
                    var m = c.veg.matrices[li];
                    for (int start = 0; start < m.Length; start += 1023)
                    {
                        int count = Mathf.Min(1023, m.Length - start);
                        Graphics.RenderMeshInstanced(rp, vegMeshes[li], 0, m, count, start);
                        VisibleVegetationInstances += count;
                    }
                }
            }
        }

        void OnGUI()
        {
            if (!showStats) return;
            int pending = requests.Count + decoding.Count;
            GUI.Label(new Rect(10, 10, 600, 22),
                $"Chunks {chunks.Count}  loading {pending}  uploads {uploads.Count}  vegetation {VisibleVegetationInstances}");
        }
    }
}
