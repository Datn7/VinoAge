using System;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.World
{
    [Flags]
    public enum BiomeMask
    {
        None = 0,
        Shore = 1,
        Meadow = 2,
        Vineyard = 4,
        Forest = 8,
        Highland = 16,
        Snow = 32,
        All = 63
    }

    public enum WorldMode
    {
        [Tooltip("Endless: generated around the player at runtime, no size limit, nothing to bake.")]
        Endless,
        [Tooltip("Baked: fixed-size map generated once in the editor (supports hydraulic erosion).")]
        Baked
    }

    public enum VegetationShape { PineTree, BroadleafTree, Bush, Rock, GrassClump, Grapevine, Custom }

    [Serializable]
    public class FlattenZone
    {
        public string name = "Zone";
        [Tooltip("World X/Z in meters.")]
        public Vector2 center;
        public float radius = 40f;
        public float falloff = 30f;
        [Tooltip("Flatten to the average terrain height inside the radius (blends in). Off = use Height.")]
        public bool useAverageHeight = true;
        [Range(0, 1)] public float height = 0.25f;
        [HideInInspector] public float resolvedHeight = -1f;

        /// <summary>Normalized height the zone ended up at after the last generation.</summary>
        public float FinalHeight => resolvedHeight >= 0 ? resolvedHeight : height;
    }

    [Serializable]
    public class MonsterType
    {
        public string name = "Monster";
        [Tooltip("Visual only: feet at the pivot, facing +Z, with colliders as hit boxes (a capsule is added if none).")]
        public GameObject prefab;
        [Range(1, 95)] public int minLevel = 1;
        [Range(1, 95)] public int maxLevel = 20;
        [Tooltip("Attacks players who come close. Passive monsters only fight back.")]
        public bool aggressive;
        public float scale = 1f;
        public float hpMultiplier = 1f;
        public float xpMultiplier = 1f;
        public float moveSpeed = 3f;
        [Tooltip("Height of the name / HP label above the feet.")]
        public float labelHeight = 2.2f;
        public Color hitColor = new Color(1f, 0.85f, 0.5f);
        [Tooltip("Relative chance among the types that fit a hunting ground.")]
        public float weight = 1f;
    }

    [Serializable]
    public class VegetationLayer
    {
        public string name = "Layer";
        public bool enabled = true;
        public VegetationShape shape;
        [Tooltip("Your model. Its meshes/materials are drawn GPU-instanced (LOD0 if it has a LODGroup); " +
                 "its colliders are used near the player. Empty = built-in placeholder shape.")]
        public GameObject prefab;
        [Tooltip("Legacy: used when Shape = Custom and no prefab is set.")]
        public Mesh customMesh;
        [Tooltip("Instances per hectare (100 x 100 m) where the biome fully matches.")]
        public float density = 100f;
        public BiomeMask biomes = BiomeMask.Meadow;
        [Tooltip("Allowed normalized height range (0 = lowest, 1 = highest).")]
        public Vector2 heightRange = new Vector2(0f, 1f);
        [Range(0, 90)] public float maxSlope = 30f;
        public Vector2 scaleRange = new Vector2(0.8f, 1.2f);
        [Range(0, 1)] public float alignToNormal = 0f;
        public float drawDistance = 150f;
        [Header("Rows (vineyards)")]
        public bool rows;
        public float rowSpacing = 3.2f;
        public float plantSpacing = 1.6f;
        [Header("Collision")]
        public bool collider;
        public float colliderRadius = 0.3f;
        public float colliderHeight = 4f;
    }

    /// <summary>
    /// Everything that defines a world: shape, erosion, biomes, vegetation and streaming.
    /// Edit in VinoAge > Terrain Generator, then Bake.
    /// </summary>
    [CreateAssetMenu(menuName = "VinoAge/World Settings", fileName = "WorldSettings")]
    public class WorldSettings : ScriptableObject
    {
        public const int FileVersion = 1;
        public const int Border = 1;

        [Header("Identity")]
        public string worldId = "Kakheti";
        public int seed = 1337;
        [Tooltip("Endless = generated live around the player (dynamic, infinite). Baked = fixed map.")]
        public WorldMode mode = WorldMode.Endless;

        [Header("Endless world")]
        [Tooltip("Where new players appear (world X/Z). A settlement is always flattened here.")]
        public Vector2 spawnPoint = Vector2.zero;
        [Tooltip("Name of the starting town.")]
        public string spawnName = "Qvevri Crossing";
        [Tooltip("Size (m) of the big regions: wide lowlands vs. mountain ranges.")]
        public float regionScale = 3200f;
        public bool rivers = true;
        [Tooltip("Larger = longer rivers, further apart.")]
        public float riverScale = 1100f;
        [Range(0.005f, 0.12f)] public float riverWidth = 0.035f;
        [Tooltip("Grid size (m) for random settlements. One village at most per cell.")]
        public float settlementSpacing = 650f;
        [Range(0, 1)] public float settlementChance = 0.55f;
        public float settlementRadius = 40f;
        public float settlementFalloff = 45f;
        [Tooltip("Vineyard belt around villages, in village radii.")]
        [Range(0, 6)] public float vineyardRing = 2.5f;

        [Header("Hunting grounds (endless world)")]
        public bool huntingGrounds = true;
        [Tooltip("Grid size (m) for hunting grounds. One at most per cell, never inside a settlement.")]
        public float huntingSpacing = 560f;
        [Range(0, 1)] public float huntingChance = 0.65f;
        [Tooltip("Min / max radius (m) of a hunting ground.")]
        public Vector2 huntingRadius = new Vector2(35f, 60f);
        [Tooltip("Distance (m) from the starting town where monsters reach level ~90.")]
        public float levelDistance = 7000f;
        [Tooltip("Monster types. A hunting ground uses the types whose level range overlaps its own.")]
        public List<MonsterType> monsters = new List<MonsterType>();

        [Header("Size (chunk size/resolution apply to both modes)")]
        [Min(1)] public int chunksX = 16;
        [Min(1)] public int chunksZ = 16;
        [Tooltip("Meters per chunk side.")]
        public float chunkSize = 64f;
        [Tooltip("Quads per chunk side at full detail (power of two). 32 @ 64 m = 2 m spacing.")]
        public int chunkResolution = 32;

        [Header("Shape")]
        [Tooltip("Height (m) of the tallest peaks.")]
        public float heightScale = 340f;
        public float continentScale = 700f;
        public float mountainScale = 260f;
        [Range(0, 1.5f)] public float mountainStrength = 0.85f;
        [Tooltip("Endless: how much of the world belongs to big mountain ranges.")]
        [Range(0, 1)] public float mountainCoverage = 0.62f;
        [Tooltip("Endless: some ranges rise into towering massifs, others stay modest.")]
        [Range(0, 1)] public float massifVariation = 0.6f;
        [Tooltip("Endless: share of the lowlands where standalone mountains (small to large) rise.")]
        [Range(0, 1)] public float peakCoverage = 0.35f;
        [Tooltip("Endless: spacing (m) of the field that places standalone mountains.")]
        public float peakSpacing = 1100f;
        [Tooltip("Endless: footprint (m) of standalone mountain shapes.")]
        public float peakScale = 190f;
        [Range(0, 1.5f)] public float peakStrength = 0.5f;
        public float hillScale = 90f;
        [Range(0, 0.5f)] public float hillStrength = 0.12f;
        [Range(0, 0.05f)] public float detailStrength = 0.008f;
        [Tooltip("Domain warp in meters: bends features so they look less like noise.")]
        public float warpStrength = 60f;
        [Tooltip("Raises mountains along the world edge (natural map border).")]
        [Range(0, 1)] public float borderMountains = 0.85f;
        [Range(0.01f, 0.4f)] public float borderWidth = 0.12f;
        public AnimationCurve heightCurve = new AnimationCurve(
            new Keyframe(0, 0), new Keyframe(0.35f, 0.2f), new Keyframe(0.7f, 0.55f), new Keyframe(1, 1));

        [Header("Erosion (hydraulic, baked mode only)")]
        public bool erosion = true;
        public int erosionDroplets = 70000;
        [Range(0, 1)] public float erosionStrength = 0.3f;
        [Range(0, 1)] public float depositStrength = 0.3f;

        [Header("Water & climate")]
        [Range(0, 1)] public float waterLevel = 0.14f;
        [Tooltip("Fraction of the interior that ends up under water (lakes, coast).")]
        [Range(0, 0.6f)] public float waterCoverage = 0.12f;
        public float moistureScale = 420f;

        [Header("Gameplay zones (flattened)")]
        public List<FlattenZone> flattenZones = new List<FlattenZone>();

        [Header("Biome colors")]
        public Color underwater = new Color(0.30f, 0.27f, 0.20f);
        public Color shore = new Color(0.76f, 0.68f, 0.48f);
        public Color meadow = new Color(0.36f, 0.52f, 0.20f);
        public Color vineyard = new Color(0.55f, 0.52f, 0.24f);
        public Color forest = new Color(0.18f, 0.33f, 0.14f);
        public Color highland = new Color(0.45f, 0.42f, 0.40f);
        public Color cliff = new Color(0.36f, 0.33f, 0.32f);
        public Color snow = new Color(0.92f, 0.93f, 0.96f);
        [Range(0, 1)] public float snowLine = 0.7f;
        [Range(0, 1)] public float highlandLine = 0.5f;
        [Range(10, 70)] public float cliffSlope = 38f;
        [Range(0, 0.3f)] public float colorNoise = 0.08f;

        [Header("Vegetation")]
        public List<VegetationLayer> vegetation = new List<VegetationLayer>();

        [Header("Streaming & LOD")]
        [Tooltip("Chunks within this distance (m) are loaded. Fog should end before it.")]
        public float loadRadius = 320f;
        public float unloadPadding = 64f;
        [Tooltip("Distance (m) where LOD 1, 2, 3 start. Each LOD halves the resolution.")]
        public float[] lodDistances = { 80f, 160f, 250f };
        [Tooltip("Physics colliders only near the player.")]
        public float colliderRadius = 96f;
        public int maxMeshUploadsPerFrame = 3;
        public int maxConcurrentLoads = 4;
        public bool terrainCastsShadows = false;
        [Tooltip("Endless mode: a coarse far-terrain mesh out to this distance (m) so mountains show on the horizon. 0 = off.")]
        public float horizonDistance = 3000f;
        [Tooltip("Grid cells per side of the horizon mesh.")]
        [Range(32, 160)] public int horizonResolution = 96;

        [Header("Rendering (assigned by the generator)")]
        public Material terrainMaterial;
        public Material vegetationMaterial;
        public Material waterMaterial;

        public float WorldSizeX => chunksX * chunkSize;
        public float WorldSizeZ => chunksZ * chunkSize;
        public float Spacing => chunkSize / chunkResolution;
        public float WaterHeight => waterLevel * heightScale;
        public string ResourcesFolder => "Worlds/" + worldId;
        public string ChunkResourcePath(int cx, int cz) => $"{ResourcesFolder}/c_{cx}_{cz}";

        /// <summary>Raised when the asset is edited (inspector, undo). Streamers regenerate live.</summary>
        public static event Action<WorldSettings> Changed;
        public void NotifyChanged() => Changed?.Invoke(this);
        void OnValidate() => Changed?.Invoke(this);

        public void ResetToDefaults()
        {
            flattenZones = new List<FlattenZone>
            {
                new FlattenZone { name = "Spawn Plaza", center = new Vector2(WorldSizeX * 0.5f, WorldSizeZ * 0.5f), radius = 45, falloff = 40, height = 0.3f },
                new FlattenZone { name = "Vineyard Village", center = new Vector2(WorldSizeX * 0.3f, WorldSizeZ * 0.62f), radius = 60, falloff = 50, height = 0.26f },
            };
            vegetation = new List<VegetationLayer>
            {
                new VegetationLayer { name = "Pines", shape = VegetationShape.PineTree, density = 160, biomes = BiomeMask.Forest | BiomeMask.Highland,
                    heightRange = new Vector2(0.18f, 0.8f), maxSlope = 32, scaleRange = new Vector2(0.8f, 1.4f), drawDistance = 200,
                    collider = true, colliderRadius = 0.35f, colliderHeight = 5f },
                new VegetationLayer { name = "Oaks", shape = VegetationShape.BroadleafTree, density = 45, biomes = BiomeMask.Meadow | BiomeMask.Forest,
                    heightRange = new Vector2(0.15f, 0.55f), maxSlope = 25, scaleRange = new Vector2(0.9f, 1.5f), drawDistance = 200,
                    collider = true, colliderRadius = 0.4f, colliderHeight = 4f },
                new VegetationLayer { name = "Grapevines", shape = VegetationShape.Grapevine, density = 1, biomes = BiomeMask.Vineyard,
                    heightRange = new Vector2(0.15f, 0.45f), maxSlope = 18, scaleRange = new Vector2(0.9f, 1.1f), drawDistance = 120,
                    rows = true, rowSpacing = 3.2f, plantSpacing = 1.6f },
                new VegetationLayer { name = "Bushes", shape = VegetationShape.Bush, density = 120, biomes = BiomeMask.Meadow | BiomeMask.Forest | BiomeMask.Shore,
                    heightRange = new Vector2(0.14f, 0.6f), maxSlope = 35, scaleRange = new Vector2(0.6f, 1.3f), drawDistance = 120 },
                new VegetationLayer { name = "Rocks", shape = VegetationShape.Rock, density = 70, biomes = BiomeMask.Highland | BiomeMask.Snow | BiomeMask.Meadow,
                    heightRange = new Vector2(0.1f, 1f), maxSlope = 60, scaleRange = new Vector2(0.5f, 2.2f), alignToNormal = 0.6f, drawDistance = 150,
                    collider = true, colliderRadius = 0.6f, colliderHeight = 1.2f },
                new VegetationLayer { name = "Grass", shape = VegetationShape.GrassClump, density = 2600, biomes = BiomeMask.Meadow | BiomeMask.Vineyard | BiomeMask.Forest,
                    heightRange = new Vector2(0.14f, 0.6f), maxSlope = 30, scaleRange = new Vector2(0.7f, 1.3f), alignToNormal = 0.8f, drawDistance = 35 },
            };
        }
    }
}
