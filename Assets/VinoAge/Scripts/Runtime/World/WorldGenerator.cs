using System;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>Whole-world height + moisture grid (normalized 0..1). Produced by the generator.</summary>
    public sealed class WorldHeightfield
    {
        public int width, depth;     // samples
        public float spacing;        // meters between samples
        public float[] height;       // 0..1
        public float[] moisture;     // 0..1

        public float H(int x, int z)
        {
            x = Mathf.Clamp(x, 0, width - 1);
            z = Mathf.Clamp(z, 0, depth - 1);
            return height[z * width + x];
        }

        public float M(int x, int z)
        {
            x = Mathf.Clamp(x, 0, width - 1);
            z = Mathf.Clamp(z, 0, depth - 1);
            return moisture[z * width + x];
        }
    }

    /// <summary>
    /// Deterministic world generation: domain-warped continents + ridged mountains + hills,
    /// mountain border, hydraulic erosion, gameplay flatten zones, moisture.
    /// </summary>
    public static class WorldGenerator
    {
        public static WorldHeightfield Generate(WorldSettings s, Action<string, float> progress = null)
        {
            int w = s.chunksX * s.chunkResolution + 1;
            int d = s.chunksZ * s.chunkResolution + 1;
            var f = new WorldHeightfield
            {
                width = w, depth = d, spacing = s.Spacing,
                height = new float[w * d], moisture = new float[w * d]
            };

            var shape = new Noise2D(s.seed);
            var warpA = new Noise2D(s.seed + 101);
            var warpB = new Noise2D(s.seed + 202);
            var ridge = new Noise2D(s.seed + 303);
            var hills = new Noise2D(s.seed + 404);
            var wet = new Noise2D(s.seed + 505);

            float min = float.MaxValue, max = float.MinValue;
            for (int z = 0; z < d; z++)
            {
                if ((z & 31) == 0) progress?.Invoke("Shaping terrain", 0.4f * z / d);
                for (int x = 0; x < w; x++)
                {
                    float px = x * f.spacing, pz = z * f.spacing;
                    float wx = px + warpA.Fbm(px / 400f, pz / 400f, 3) * s.warpStrength;
                    float wz = pz + warpB.Fbm(px / 400f, pz / 400f, 3) * s.warpStrength;

                    float continent = shape.Fbm(wx / s.continentScale, wz / s.continentScale, 4) * 0.5f + 0.5f;
                    float mountainMask = Smooth(0.42f, 0.72f, continent);
                    float mountains = ridge.Ridged(wx / s.mountainScale, wz / s.mountainScale, 5) * mountainMask;
                    float hill = hills.Fbm(wx / s.hillScale, wz / s.hillScale, 3);
                    float detail = hills.Fbm(px / 18f, pz / 18f, 2);

                    float h = continent * 0.45f + mountains * s.mountainStrength + hill * s.hillStrength +
                              detail * s.detailStrength;

                    f.height[z * w + x] = h;
                    if (h < min) min = h;
                    if (h > max) max = h;
                }
            }

            // Normalize the interior on its own, then raise the border on top of it, so the map edge
            // never squashes the playable land below the water line.
            progress?.Invoke("Normalizing", 0.42f);
            // Water coverage: the lowest X% of the interior maps below the water level,
            // everything else is land shaped by the height curve.
            var sorted = new float[Mathf.Min(f.height.Length, 65536)];
            var srng = new System.Random(s.seed);
            for (int i = 0; i < sorted.Length; i++) sorted[i] = f.height[srng.Next(f.height.Length)];
            Array.Sort(sorted);
            float shore = sorted[Mathf.Clamp((int)(s.waterCoverage * sorted.Length), 0, sorted.Length - 1)];
            float wl = s.waterLevel;
            for (int z = 0; z < d; z++)
            for (int x = 0; x < w; x++)
            {
                int i = z * w + x;
                float v = f.height[i];
                float h = v <= shore
                    ? wl * Mathf.Clamp01((v - min) / Mathf.Max(1e-5f, shore - min))
                    : wl + (1f - wl) * s.heightCurve.Evaluate(Mathf.Clamp01((v - shore) / Mathf.Max(1e-5f, max - shore)));
                float ex = Mathf.Min(x, w - 1 - x) / (float)(w - 1);
                float ez = Mathf.Min(z, d - 1 - z) / (float)(d - 1);
                float edge = (1f - Smooth(0f, s.borderWidth, Mathf.Min(ex, ez))) * Mathf.Clamp01(s.borderMountains);
                float wall = 0.5f + 0.5f * ridge.Ridged(x * f.spacing / 120f, z * f.spacing / 120f, 3);
                f.height[i] = Mathf.Clamp01(Mathf.Lerp(h, Mathf.Max(h, wall), edge));
            }

            if (s.erosion && s.erosionDroplets > 0)
                HydraulicErosion.Run(f, s.erosionDroplets, s.seed, s.erosionStrength, s.depositStrength,
                    p => progress?.Invoke("Eroding", 0.45f + 0.4f * p));

            progress?.Invoke("Flattening gameplay zones", 0.87f);
            foreach (var zone in s.flattenZones)
                Flatten(f, zone, s.waterLevel + 0.03f);

            progress?.Invoke("Climate", 0.92f);
            for (int z = 0; z < d; z++)
            for (int x = 0; x < w; x++)
            {
                int i = z * w + x;
                float m = wet.Fbm(x * f.spacing / s.moistureScale, z * f.spacing / s.moistureScale, 3) * 0.5f + 0.5f;
                m += (s.waterLevel + 0.12f - f.height[i]) * 0.9f; // wetter near water
                f.moisture[i] = Mathf.Clamp01(m);
            }
            return f;
        }

        static void Flatten(WorldHeightfield f, FlattenZone zone, float minHeight)
        {
            float outer = zone.radius + zone.falloff;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((zone.center.x - outer) / f.spacing));
            int x1 = Mathf.Min(f.width - 1, Mathf.CeilToInt((zone.center.x + outer) / f.spacing));
            int z0 = Mathf.Max(0, Mathf.FloorToInt((zone.center.y - outer) / f.spacing));
            int z1 = Mathf.Min(f.depth - 1, Mathf.CeilToInt((zone.center.y + outer) / f.spacing));
            float target = zone.height;
            if (zone.useAverageHeight)
            {
                float sum = 0;
                int n = 0;
                for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    if (Vector2.Distance(new Vector2(x * f.spacing, z * f.spacing), zone.center) > zone.radius) continue;
                    sum += f.height[z * f.width + x];
                    n++;
                }
                target = n > 0 ? sum / n : zone.height;
            }
            target = Mathf.Max(target, minHeight);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float dist = Vector2.Distance(new Vector2(x * f.spacing, z * f.spacing), zone.center);
                float t = 1f - Smooth(zone.radius, outer, dist);
                int i = z * f.width + x;
                f.height[i] = Mathf.Lerp(f.height[i], target, t);
            }
            zone.resolvedHeight = target;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }

    /// <summary>Particle-based hydraulic erosion (water droplets carve valleys, deposit sediment).</summary>
    public static class HydraulicErosion
    {
        const int Radius = 3;
        const float Inertia = 0.05f;
        const float CapacityFactor = 4f;
        const float MinCapacity = 0.01f;
        const float Evaporate = 0.01f;
        const float Gravity = 4f;
        const int Lifetime = 30;

        public static void Run(WorldHeightfield f, int droplets, int seed, float erodeSpeed, float depositSpeed,
            Action<float> progress)
        {
            int w = f.width, d = f.depth;
            var map = f.height;
            var rng = new System.Random(seed + 999);

            // precomputed brush
            var offX = new System.Collections.Generic.List<int>();
            var offZ = new System.Collections.Generic.List<int>();
            var weights = new System.Collections.Generic.List<float>();
            float wsum = 0;
            for (int z = -Radius; z <= Radius; z++)
            for (int x = -Radius; x <= Radius; x++)
            {
                float dist = Mathf.Sqrt(x * x + z * z);
                if (dist > Radius) continue;
                float wt = 1f - dist / Radius;
                offX.Add(x);
                offZ.Add(z);
                weights.Add(wt);
                wsum += wt;
            }
            for (int i = 0; i < weights.Count; i++) weights[i] /= wsum;

            for (int n = 0; n < droplets; n++)
            {
                if ((n & 4095) == 0) progress?.Invoke(n / (float)droplets);
                float px = (float)rng.NextDouble() * (w - 2), pz = (float)rng.NextDouble() * (d - 2);
                float dx = 0, dz = 0, speed = 1, water = 1, sediment = 0;

                for (int life = 0; life < Lifetime; life++)
                {
                    int nx = (int)px, nz = (int)pz;
                    float cx = px - nx, cz = pz - nz;
                    HeightAndGradient(map, w, px, pz, out float h, out float gx, out float gz);

                    dx = dx * Inertia - gx * (1 - Inertia);
                    dz = dz * Inertia - gz * (1 - Inertia);
                    float len = Mathf.Sqrt(dx * dx + dz * dz);
                    if (len < 1e-6f) break;
                    dx /= len;
                    dz /= len;
                    px += dx;
                    pz += dz;
                    if (px < 0 || px >= w - 1 || pz < 0 || pz >= d - 1) break;

                    HeightAndGradient(map, w, px, pz, out float newH, out _, out _);
                    float deltaH = newH - h;
                    float capacity = Mathf.Max(-deltaH * speed * water * CapacityFactor, MinCapacity);

                    if (sediment > capacity || deltaH > 0)
                    {
                        float amount = deltaH > 0 ? Mathf.Min(deltaH, sediment) : (sediment - capacity) * depositSpeed;
                        sediment -= amount;
                        int i0 = nz * w + nx;
                        map[i0] += amount * (1 - cx) * (1 - cz);
                        map[i0 + 1] += amount * cx * (1 - cz);
                        map[i0 + w] += amount * (1 - cx) * cz;
                        map[i0 + w + 1] += amount * cx * cz;
                    }
                    else
                    {
                        float amount = Mathf.Min((capacity - sediment) * erodeSpeed, -deltaH);
                        for (int b = 0; b < weights.Count; b++)
                        {
                            int bx = nx + offX[b], bz = nz + offZ[b];
                            if (bx < 0 || bx >= w || bz < 0 || bz >= d) continue;
                            int bi = bz * w + bx;
                            float e = amount * weights[b];
                            float take = map[bi] < e ? map[bi] : e;
                            map[bi] -= take;
                            sediment += take;
                        }
                    }

                    speed = Mathf.Sqrt(Mathf.Max(0f, speed * speed + deltaH * Gravity));
                    water *= 1 - Evaporate;
                }
            }
            for (int i = 0; i < map.Length; i++) map[i] = Mathf.Clamp01(map[i]);
        }

        static void HeightAndGradient(float[] map, int w, float px, float pz, out float h, out float gx, out float gz)
        {
            int x = (int)px, z = (int)pz;
            float u = px - x, v = pz - z;
            int i = z * w + x;
            float nw = map[i], ne = map[i + 1], sw = map[i + w], se = map[i + w + 1];
            gx = (ne - nw) * (1 - v) + (se - sw) * v;
            gz = (sw - nw) * (1 - u) + (se - ne) * u;
            h = nw * (1 - u) * (1 - v) + ne * u * (1 - v) + sw * (1 - u) * v + se * u * v;
        }
    }
}
