using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>Thread-safe copy of one vegetation layer's rules.</summary>
    public sealed class VegetationRule
    {
        public float density, maxSlope, alignToNormal, drawDistance, rowSpacing, plantSpacing;
        public float colliderRadius, colliderHeight;
        public Vector2 heightRange, scaleRange;
        public BiomeMask biomes;
        public bool rows, collider, enabled;

        public static VegetationRule From(VegetationLayer l) => new VegetationRule
        {
            density = l.density, maxSlope = l.maxSlope, alignToNormal = l.alignToNormal, drawDistance = l.drawDistance,
            rowSpacing = Mathf.Max(0.5f, l.rowSpacing), plantSpacing = Mathf.Max(0.3f, l.plantSpacing),
            colliderRadius = l.colliderRadius, colliderHeight = l.colliderHeight, heightRange = l.heightRange,
            scaleRange = l.scaleRange, biomes = l.biomes, rows = l.rows, collider = l.collider, enabled = l.enabled
        };
    }

    /// <summary>Instances for one chunk: per layer, world matrices plus collider spots.</summary>
    public sealed class VegetationChunk
    {
        public Matrix4x4[][] matrices;   // [layer][instance]
        public List<Vector4>[] colliders; // [layer] (x, y, z, scale)
        public Bounds bounds;
    }

    /// <summary>
    /// Deterministic placement (same seed → same trees everywhere, also on a future server).
    /// Pure math: runs on worker threads when a chunk streams in.
    /// </summary>
    public static class VegetationScatter
    {
        public static VegetationChunk Build(ChunkData c, VegetationRule[] rules, Vector3 origin, float chunkSize,
            float spacing, float heightScale, BiomePalette palette, int seed)
        {
            var result = new VegetationChunk
            {
                matrices = new Matrix4x4[rules.Length][],
                colliders = new List<Vector4>[rules.Length]
            };
            float maxTop = 0;
            var list = new List<Matrix4x4>(256);

            for (int li = 0; li < rules.Length; li++)
            {
                var r = rules[li];
                list.Clear();
                result.colliders[li] = new List<Vector4>();
                if (!r.enabled)
                {
                    result.matrices[li] = new Matrix4x4[0];
                    continue;
                }
                var rng = new System.Random(Hash(seed, c.cx, c.cz, li));

                if (r.rows)
                {
                    // rows aligned to the world grid so they continue across chunks
                    int k0 = Mathf.CeilToInt(origin.z / r.rowSpacing);
                    int k1 = Mathf.FloorToInt((origin.z + chunkSize - 0.001f) / r.rowSpacing);
                    for (int k = k0; k <= k1; k++)
                    {
                        float lz = k * r.rowSpacing - origin.z;
                        int j0 = Mathf.CeilToInt(origin.x / r.plantSpacing);
                        int j1 = Mathf.FloorToInt((origin.x + chunkSize - 0.001f) / r.plantSpacing);
                        for (int j = j0; j <= j1; j++)
                        {
                            float lx = j * r.plantSpacing - origin.x;
                            if (rng.NextDouble() < 0.06) continue; // a few gaps look natural
                            TryPlace(c, r, palette, lx, lz, origin, spacing, heightScale, rng, 0.55f, li, list, result, ref maxTop);
                        }
                    }
                }
                else
                {
                    int count = Mathf.RoundToInt(r.density * chunkSize * chunkSize / 10000f);
                    for (int i = 0; i < count; i++)
                    {
                        float lx = (float)rng.NextDouble() * chunkSize;
                        float lz = (float)rng.NextDouble() * chunkSize;
                        TryPlace(c, r, palette, lx, lz, origin, spacing, heightScale, rng, -1f, li, list, result, ref maxTop);
                    }
                }
                result.matrices[li] = list.ToArray();
            }

            var b = new Bounds();
            b.SetMinMax(origin + new Vector3(0, -5, 0), origin + new Vector3(chunkSize, maxTop + 15f, chunkSize));
            b.min = new Vector3(b.min.x, Mathf.Min(origin.y, 0) - 5, b.min.z);
            result.bounds = b;
            return result;
        }

        static void TryPlace(ChunkData c, VegetationRule r, BiomePalette palette, float lx, float lz, Vector3 origin,
            float spacing, float heightScale, System.Random rng, float fixedThreshold, int layer,
            List<Matrix4x4> list, VegetationChunk result, ref float maxTop)
        {
            float sx = lx / spacing, sz = lz / spacing;
            float h01 = c.SampleHeight01(sx, sz);
            if (h01 < palette.waterLevel + 0.004f) return;
            if (h01 < r.heightRange.x || h01 > r.heightRange.y) return;

            float hl = c.SampleHeight01(sx - 0.5f, sz) * heightScale, hr = c.SampleHeight01(sx + 0.5f, sz) * heightScale;
            float hd = c.SampleHeight01(sx, sz - 0.5f) * heightScale, hu = c.SampleHeight01(sx, sz + 0.5f) * heightScale;
            var normal = new Vector3(hl - hr, spacing, hd - hu).normalized;
            float slope = Mathf.Acos(Mathf.Clamp(normal.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (slope > r.maxSlope) return;
            if (c.clearings != null && r.collider)
            {
                float wx = origin.x + lx, wz = origin.z + lz;
                foreach (var cl in c.clearings)
                    if ((wx - cl.x) * (wx - cl.x) + (wz - cl.y) * (wz - cl.y) < cl.z * cl.z) return; // keep plazas open
            }

            float moisture = c.Moisture01(Mathf.Clamp(Mathf.RoundToInt(sx), 0, c.resolution),
                Mathf.Clamp(Mathf.RoundToInt(sz), 0, c.resolution));
            float weight = palette.Weights(h01, slope, moisture).For(r.biomes);
            double roll = rng.NextDouble();
            if (fixedThreshold >= 0 ? weight < fixedThreshold : roll > weight) return;

            float scale = Mathf.Lerp(r.scaleRange.x, r.scaleRange.y, (float)rng.NextDouble());
            float yaw = (float)rng.NextDouble() * 360f;
            var tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), r.alignToNormal);
            var rot = tilt * Quaternion.Euler(0, r.rows ? (yaw > 180 ? 0 : 180) : yaw, 0);
            var pos = origin + new Vector3(lx, h01 * heightScale - 0.1f * scale, lz);
            list.Add(Matrix4x4.TRS(pos, rot, Vector3.one * scale));
            if (r.collider) result.colliders[layer].Add(new Vector4(pos.x, pos.y, pos.z, scale));
            maxTop = Mathf.Max(maxTop, pos.y - origin.y + 8f * scale);
        }

        static int Hash(int seed, int x, int z, int layer)
        {
            unchecked
            {
                int h = seed;
                h = h * 31 + x * 73856093;
                h = h * 31 + z * 19349663;
                h = h * 31 + layer * 83492791;
                return h;
            }
        }
    }
}
