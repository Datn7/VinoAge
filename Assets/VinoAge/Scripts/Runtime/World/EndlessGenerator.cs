using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.World
{
    public enum SettlementKind { Town, Village, Hamlet, Monastery, Watchtower, WineCellar, Outpost }

    /// <summary>A procedurally placed settlement (flattened ground, vineyards around it, a name, a gatekeeper).</summary>
    public sealed class Settlement
    {
        public string name;          // root name, e.g. "Okrostani"
        public string displayName;   // e.g. "Monastery of Okrostani"
        public string keeperName;    // the gatekeeper NPC living here
        public SettlementKind kind;
        public Vector2 center;
        public float radius, falloff, height01;
        public bool isSpawn;
        public int hash;             // stable per settlement (colors, NPC looks...)

        public override string ToString() => displayName ?? name;
    }

    public enum RegionKind { Lowland, Forest, Mountains, Lake }

    /// <summary>
    /// A monster area in the wild, away from settlements. Level rises with distance from the
    /// starting town, so travelling further out means tougher hunts.
    /// </summary>
    public sealed class HuntingGround
    {
        public string name;          // e.g. "Gnarlroot Hollow"
        public Vector2 center;
        public float radius;
        public int minLevel, maxLevel;
        public RegionKind terrain;
        public int hash;
        /// <summary>Name of the raid boss lairing here, or null.</summary>
        public string raidBoss;

        public string LevelLabel => minLevel == maxLevel ? $"Lv {minLevel}" : $"Lv {minLevel}–{maxLevel}";
        public override string ToString() => name;
    }

    /// <summary>A large named area (several km), e.g. "Thornspine Range".</summary>
    public struct Region
    {
        public string name;
        public RegionKind kind;
        public Vector2 center;
    }

    /// <summary>
    /// Endless world: every height / moisture value is a pure function of (seed, world X/Z),
    /// so any chunk anywhere can be generated on demand on a worker thread, and a future server
    /// with the same seed gets the exact same ground. Nothing is baked.
    ///
    /// Pipeline per sample: domain warp → continents → ridged mountains (masked) → hills/detail
    /// → water-coverage remap (calibrated once per seed) → height curve → rivers + valleys
    /// → settlements flattened to their local average → moisture (wetter near water, drier in villages).
    ///
    /// Construct on the main thread (it snapshots the settings), then use from any thread.
    /// </summary>
    public sealed class EndlessGenerator
    {
        readonly Noise2D shape, warpA, warpB, ridge, hills, wet, river, regionNoise, peaks, massif;
        readonly float rangeLo, rangeHi, massifVariation, peakCoverage, peakSpacing, peakScale, peakStrength;
        readonly int seed;
        readonly float warpStrength, continentScale, mountainScale, mountainStrength, hillScale, hillStrength,
            detailStrength, regionScale, waterLevel, moistureScale, highlandLine, riverScale, riverWidth, riverStrength;
        readonly float heightScale;
        readonly float settlementSpacing, settlementChance, settlementRadius, settlementFalloff, vineyardRing;
        readonly float[] curve = new float[257];
        readonly float vMin, vShore, vTop;
        readonly Settlement spawn;
        readonly List<Settlement> fixedZones = new List<Settlement>();
        readonly ConcurrentDictionary<long, Settlement> cellCache = new ConcurrentDictionary<long, Settlement>();
        readonly ConcurrentDictionary<long, Region> regionCache = new ConcurrentDictionary<long, Region>();
        readonly ConcurrentDictionary<long, HuntingGround> huntCache = new ConcurrentDictionary<long, HuntingGround>();
        readonly bool huntingEnabled;
        readonly float huntingSpacing, huntingChance, huntRadiusMin, huntRadiusMax, levelDistance;
        static readonly Settlement None = new Settlement();
        static readonly HuntingGround NoGround = new HuntingGround();

        public readonly int resolution;
        public readonly float chunkSize, spacing;

        public Settlement Spawn => spawn;

        public EndlessGenerator(WorldSettings s)
        {
            seed = s.seed;
            shape = new Noise2D(seed);
            warpA = new Noise2D(seed + 101);
            warpB = new Noise2D(seed + 202);
            ridge = new Noise2D(seed + 303);
            hills = new Noise2D(seed + 404);
            wet = new Noise2D(seed + 505);
            river = new Noise2D(seed + 606);
            regionNoise = new Noise2D(seed + 707);
            peaks = new Noise2D(seed + 808);
            massif = new Noise2D(seed + 909);
            // coverage 0.5 ≈ the original thresholds (0.46..0.70)
            rangeLo = Mathf.Lerp(0.62f, 0.3f, s.mountainCoverage);
            rangeHi = rangeLo + 0.22f;
            massifVariation = s.massifVariation;
            peakCoverage = s.peakCoverage;
            peakSpacing = Mathf.Max(100f, s.peakSpacing);
            peakScale = Mathf.Max(20f, s.peakScale);
            peakStrength = s.peakStrength;

            warpStrength = s.warpStrength;
            continentScale = Mathf.Max(1f, s.continentScale);
            mountainScale = Mathf.Max(1f, s.mountainScale);
            mountainStrength = s.mountainStrength;
            regionScale = Mathf.Max(100f, s.regionScale);
            hillScale = Mathf.Max(1f, s.hillScale);
            hillStrength = s.hillStrength;
            detailStrength = s.detailStrength;
            waterLevel = s.waterLevel;
            moistureScale = Mathf.Max(1f, s.moistureScale);
            highlandLine = s.highlandLine;
            riverScale = Mathf.Max(1f, s.riverScale);
            riverWidth = s.riverWidth;
            riverStrength = s.rivers ? 1f : 0f;
            settlementSpacing = Mathf.Max(100f, s.settlementSpacing);
            settlementChance = s.settlementChance;
            settlementRadius = s.settlementRadius;
            settlementFalloff = s.settlementFalloff;
            heightScale = s.heightScale;
            vineyardRing = s.vineyardRing;
            huntingEnabled = s.huntingGrounds;
            huntingSpacing = Mathf.Max(150f, s.huntingSpacing);
            huntingChance = s.huntingChance;
            huntRadiusMin = Mathf.Max(10f, s.huntingRadius.x);
            huntRadiusMax = Mathf.Max(huntRadiusMin, s.huntingRadius.y);
            levelDistance = Mathf.Max(500f, s.levelDistance);
            resolution = Mathf.Max(2, s.chunkResolution);
            chunkSize = s.chunkSize;
            spacing = s.Spacing;

            // AnimationCurve is main-thread only: bake it into a lookup table.
            for (int i = 0; i <= 256; i++) curve[i] = Mathf.Clamp01(s.heightCurve.Evaluate(i / 256f));

            // Calibrate the water-coverage remap from a deterministic sample of a large area,
            // so "Water Coverage" means the same thing as in baked worlds.
            const int N = 6000;
            var vals = new float[N];
            var rng = new System.Random(seed ^ 0x5EED);
            float area = Mathf.Max(continentScale, regionScale) * 12f;
            for (int i = 0; i < N; i++)
                vals[i] = RawValue((float)(rng.NextDouble() * 2 - 1) * area, (float)(rng.NextDouble() * 2 - 1) * area);
            Array.Sort(vals);
            vMin = vals[(int)(N * 0.002f)];
            vShore = vals[Mathf.Clamp((int)(s.waterCoverage * N), 1, N - 2)];
            vTop = vals[(int)(N * 0.997f)];

            spawn = MakeSettlement(string.IsNullOrEmpty(s.spawnName) ? "Qvevri Crossing" : s.spawnName,
                FindSpawn(s.spawnPoint), s.settlementRadius + 10f, s.settlementFalloff, true, true);
            Name(spawn, SettlementKind.Town, 1);
            spawn.displayName = spawn.name;
            foreach (var z in s.flattenZones)
            {
                if (z.name.StartsWith("Spawn")) continue; // the endless world has its own starting town
                if (!z.useAverageHeight)
                {
                    var fixedZone = new Settlement { name = z.name, center = z.center, radius = z.radius, falloff = z.falloff,
                        height01 = Mathf.Max(z.height, waterLevel + 0.03f) };
                    Name(fixedZone, SettlementKind.Village, z.name.GetHashCode());
                    fixedZone.displayName = z.name;
                    fixedZones.Add(fixedZone);
                    continue;
                }
                var fz = MakeSettlement(z.name, z.center, z.radius, z.falloff, false, true);
                Name(fz, SettlementKind.Village, z.name.GetHashCode());
                fz.displayName = z.name;
                fixedZones.Add(fz);
            }
        }

        // ------------------------------------------------------------------ height
        float RawValue(float px, float pz) => RawValue(px, pz, out _);

        float RawValue(float px, float pz, out float mountainMask)
        {
            float wx = px + warpA.Fbm(px / 400f, pz / 400f, 3) * warpStrength;
            float wz = pz + warpB.Fbm(px / 400f, pz / 400f, 3) * warpStrength;
            // Regions (several km): broad lowlands vs. mountain ranges. Gives the endless world
            // a large-scale structure instead of uniform noise.
            float region = regionNoise.Fbm(wx / regionScale, wz / regionScale, 3) * 0.5f + 0.5f;
            float continent = shape.Fbm(wx / continentScale, wz / continentScale, 4) * 0.5f + 0.5f;
            float rangeMask = Smooth(rangeLo, rangeHi, region * 0.75f + continent * 0.25f);
            float mountains = 0f;
            if (rangeMask > 0.001f)
            {
                // Ridges blended with smooth noise: there is no erosion pass in endless mode,
                // so pure ridged noise would leave knife-edge crests and wall-like faces.
                float mx = wx / mountainScale, mz = wz / mountainScale;
                float sharp = ridge.Ridged(mx, mz, 4);
                float soft = ridge.Fbm(mx * 0.7f + 31.7f, mz * 0.7f - 12.3f, 3) * 0.5f + 0.5f;
                // massifs: over a few km some ranges tower, others stay low and rolling
                float big = massif.Fbm(wx / (regionScale * 0.45f), wz / (regionScale * 0.45f), 2) * 0.5f + 0.5f;
                float height = Mathf.Lerp(1f, 0.45f + 1.25f * Smooth(0.2f, 0.8f, big), massifVariation);
                // the core of a range climbs higher than its foothills
                float core = 0.55f + 0.45f * Smooth(0.3f, 1f, rangeMask);
                mountains = Mathf.Lerp(soft, sharp, 0.55f) * rangeMask * height * core;
            }

            // Standalone mountains outside the ranges: buttes, lone peaks and small clusters,
            // from knolls to proper mountains depending on how strongly the field peaks.
            float peakMask = 0f;
            if (peakCoverage > 0f && peakStrength > 0f)
            {
                float field = peaks.Fbm(wx / peakSpacing, wz / peakSpacing, 2) * 0.5f + 0.5f;
                float t0 = 1f - peakCoverage * 0.6f; // more coverage → lower threshold
                peakMask = Smooth(t0, t0 + 0.18f, field) * (1f - rangeMask);
                if (peakMask > 0.001f)
                {
                    float px2 = wx / peakScale, pz2 = wz / peakScale;
                    float sharp = peaks.Ridged(px2 + 17.3f, pz2 - 9.1f, 3);
                    float soft = peaks.Fbm(px2 * 0.6f - 4.2f, pz2 * 0.6f + 8.8f, 2) * 0.5f + 0.5f;
                    float size = Smooth(t0, 1f, field); // how far the field peaks = how big the mountain
                    mountains += Mathf.Lerp(soft, sharp, 0.5f) * peakMask * peakStrength * (0.35f + 0.9f * size);
                }
            }
            mountainMask = Mathf.Max(rangeMask, peakMask);
            float hill = hills.Fbm(wx / hillScale, wz / hillScale, 3) * (0.5f + mountainMask);
            float detail = hills.Fbm(px / 18f, pz / 18f, 2);
            return region * 0.5f + continent * 0.22f + mountains * mountainStrength + hill * hillStrength + detail * detailStrength;
        }

        float Curve(float t)
        {
            // soft knee instead of a hard clamp: peaks above the calibrated top keep rising, never flat-topped
            if (t > 0.8f) t = 0.8f + 0.2f * (1f - Mathf.Exp(-(t - 0.8f) / 0.2f));
            t = Mathf.Clamp01(t) * 256f;
            int i = Mathf.Min((int)t, 255);
            return Mathf.Lerp(curve[i], curve[i + 1], t - i);
        }

        /// <summary>Terrain before settlements: 0..1, plus how strongly a river runs here (0..1).</summary>
        public float NaturalHeight(float px, float pz, out float riverness)
        {
            float v = RawValue(px, pz, out float mountainMask);
            float wl = waterLevel;
            float h = v <= vShore
                ? wl * Mathf.Clamp01((v - vMin) / Mathf.Max(1e-5f, vShore - vMin))
                : wl + (1f - wl) * Curve((v - vShore) / Mathf.Max(1e-5f, vTop - vShore));

            riverness = 0f;
            if (riverStrength > 0f && h > wl)
            {
                // Rivers follow the zero-crossings of a warped noise: long winding lines that
                // branch and join. A wide valley eases the land down, a narrow channel cuts below water.
                float rx = px + warpB.Fbm(px / 300f, pz / 300f, 2) * 120f;
                float rz = pz + warpA.Fbm(px / 300f, pz / 300f, 2) * 120f;
                float r = Mathf.Abs(river.Fbm(rx / riverScale, rz / riverScale, 3));
                // Rivers die out where mountain ranges begin. The mask is smooth over kilometres;
                // fading by height instead would cut vertical walls where a river meets a slope.
                float fade = 1f - Smooth(0.05f, 0.45f, mountainMask);
                float valley = (1f - Smooth(riverWidth, riverWidth * 5f, r)) * fade;
                float channel = (1f - Smooth(riverWidth * 0.35f, riverWidth, r)) * fade;
                float floor = Mathf.Min(h, wl + 0.025f);
                h = Mathf.Lerp(h, Mathf.Lerp(h, floor, 0.8f), valley);
                h = Mathf.Lerp(h, Mathf.Min(h, wl - 0.012f), channel);
                riverness = valley;
            }
            return Mathf.Clamp01(h);
        }

        /// <summary>Final ground height (0..1) at a world position, settlements included.</summary>
        public float Height01(float px, float pz)
        {
            float h = NaturalHeight(px, pz, out _);
            ApplySettlements(px, pz, ref h, out _);
            return h;
        }

        public float HeightMeters(float px, float pz, float heightScale) => Height01(px, pz) * heightScale;

        // ------------------------------------------------------------------ settlements
        /// <summary>
        /// Flatten target = average ground inside the radius. The blend widens where the
        /// surroundings differ a lot, so a plaza never leaves a cliff. Returns null when the
        /// spot is too rough to be worth flattening (unless forced).
        /// </summary>
        Settlement MakeSettlement(string name, Vector2 c, float radius, float falloff, bool isSpawn, bool force = false)
        {
            float sum = 0;
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 8f;
                float rr = i == 8 ? 0f : radius * 0.7f;
                sum += NaturalHeight(c.x + Mathf.Cos(a) * rr, c.y + Mathf.Sin(a) * rr, out _);
            }
            float target = Mathf.Max(sum / 9f, waterLevel + 0.03f);
            float maxDelta = 0;
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                float rr = radius + falloff;
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(NaturalHeight(c.x + Mathf.Cos(a) * rr, c.y + Mathf.Sin(a) * rr, out _) - target));
            }
            if (!force && maxDelta > 0.14f) return null;
            // keep the blend slope gentle: ~1 m rise per 2.5 m (in normalized units, heightScale-free)
            float needed = maxDelta * heightScale * 2.5f;
            falloff = Mathf.Clamp(Mathf.Max(falloff, needed), falloff, falloff * 4f);
            return new Settlement
            {
                name = name, center = c, radius = radius, falloff = falloff, isSpawn = isSpawn, height01 = target
            };
        }

        /// <summary>Nearest pleasant lowland spot to the requested spawn (spiral search).</summary>
        Vector2 FindSpawn(Vector2 wanted)
        {
            const float step = 48f;
            Vector2 best = wanted;
            float bestScore = float.MaxValue;
            for (int ring = 0; ring <= 40; ring++)
            {
                int count = ring == 0 ? 1 : ring * 8;
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / count;
                    var p = wanted + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * ring * step;
                    float h = NaturalHeight(p.x, p.y, out float riv);
                    if (h < waterLevel + 0.03f || h > highlandLine * 0.85f || riv > 0.3f) continue;
                    float rough = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        float b = k * Mathf.PI / 4f;
                        rough = Mathf.Max(rough, Mathf.Abs(NaturalHeight(p.x + Mathf.Cos(b) * 70f, p.y + Mathf.Sin(b) * 70f, out _) - h));
                    }
                    float score = rough + ring * 0.0015f;
                    if (score < bestScore) { bestScore = score; best = p; }
                }
                if (bestScore < 0.025f) break; // flat enough, and as close as possible
            }
            return best;
        }

        /// <summary>Settlement in a grid cell, or null. Deterministic and cached.</summary>
        public Settlement SettlementInCell(int ix, int iz)
        {
            long key = ((long)ix << 32) ^ (uint)iz;
            var s = cellCache.GetOrAdd(key, _ =>
            {
                if (settlementChance <= 0f || Noise2D.Hash01(ix, iz, seed + 7) > settlementChance) return None;
                float jx = Noise2D.Hash01(ix, iz, seed + 8), jz = Noise2D.Hash01(ix, iz, seed + 9);
                var c = new Vector2((ix + 0.2f + 0.6f * jx) * settlementSpacing, (iz + 0.2f + 0.6f * jz) * settlementSpacing);
                if ((c - spawn.center).sqrMagnitude < settlementSpacing * settlementSpacing * 0.25f) return None;
                float h = NaturalHeight(c.x, c.y, out float riv);
                if (h < waterLevel + 0.015f || h > highlandLine || riv > 0.6f) return None; // no villages in lakes/peaks/rivers
                var kind = KindFor(Noise2D.Hash01(ix, iz, seed + 14));
                float size = (0.75f + 0.6f * Noise2D.Hash01(ix, iz, seed + 10)) * KindSize(kind);
                var st = MakeSettlement(SettlementName(ix, iz), c, settlementRadius * size, settlementFalloff * size, false);
                if (st == null) return None;
                Name(st, kind, ix * 7349 + iz * 31337);
                return st;
            });
            return ReferenceEquals(s, None) ? null : s;
        }

        /// <summary>All settlements whose influence touches the rectangle (min..max, world meters).</summary>
        public void SettlementsNear(Vector2 min, Vector2 max, List<Settlement> into)
        {
            float reach = settlementRadius * 1.4f + settlementFalloff * 5.6f + settlementRadius * vineyardRing;
            int x0 = Mathf.FloorToInt((min.x - reach) / settlementSpacing), x1 = Mathf.FloorToInt((max.x + reach) / settlementSpacing);
            int z0 = Mathf.FloorToInt((min.y - reach) / settlementSpacing), z1 = Mathf.FloorToInt((max.y + reach) / settlementSpacing);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var s = SettlementInCell(x, z);
                if (s != null) into.Add(s);
            }
            into.Add(spawn);
            into.AddRange(fixedZones);
        }

        void ApplySettlements(float px, float pz, ref float h, out float village)
        {
            var list = new List<Settlement>(4);
            var p = new Vector2(px, pz);
            SettlementsNear(p, p, list);
            ApplySettlements(list, px, pz, ref h, out village);
        }

        void ApplySettlements(List<Settlement> list, float px, float pz, ref float h, out float village)
        {
            village = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                float dx = px - s.center.x, dz = pz - s.center.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float outer = s.radius + s.falloff;
                if (d < outer) h = Mathf.Lerp(h, s.height01, 1f - Smooth(s.radius, outer, d));
                float ring = s.radius * (1f + vineyardRing);
                if (d < ring + s.falloff) village = Mathf.Max(village, 1f - Smooth(ring, ring + s.falloff, d));
                if (d < s.radius) village = Mathf.Max(village, 1f + (1f - Smooth(s.radius * 0.6f, s.radius, d))); // >1 = open plaza
            }
        }

        // ------------------------------------------------------------------ names
        // Invented, Georgian-flavoured place names (not real towns).
        static readonly string[] RootA = { "Tsi", "Ar", "Va", "Dze", "La", "Okro", "Mtsva", "Te", "Ghvi", "Kal", "Sa", "Ze",
            "Akha", "Bo", "Cha", "Di", "Er", "Ia", "Jva", "Ki", "Lo", "Ma", "Na", "Ru", "Shi", "Ude", "Gve", "Pha" };
        static readonly string[] RootB = { "nari", "daneli", "zeli", "lami", "gveti", "stani", "rani", "trisi", "nisi", "mani",
            "rebi", "veli", "ltsi", "diani", "lvari", "tsani", "neti", "risi", "khevi", "kari", "uri", "ghala", "tsminda" };
        static readonly string[] Keepers = { "Tamar", "Levan", "Nodar", "Eteri", "Zurab", "Manana", "Gela", "Ketevan", "Revaz",
            "Lali", "Shota", "Medea", "Irakli", "Nana", "Otar", "Rusudan", "Badri", "Tsiala", "Giorgi", "Mzia", "Vakhtang", "Dali" };

        static SettlementKind KindFor(float r) =>
            r < 0.38f ? SettlementKind.Village :
            r < 0.58f ? SettlementKind.Hamlet :
            r < 0.70f ? SettlementKind.WineCellar :
            r < 0.80f ? SettlementKind.Monastery :
            r < 0.90f ? SettlementKind.Watchtower : SettlementKind.Outpost;

        static float KindSize(SettlementKind k) =>
            k == SettlementKind.Village ? 1.15f : k == SettlementKind.Hamlet || k == SettlementKind.Watchtower ? 0.7f : 0.9f;

        string SettlementName(int ix, int iz)
        {
            int a = (int)(Noise2D.Hash01(ix, iz, seed + 11) * RootA.Length) % RootA.Length;
            int b = (int)(Noise2D.Hash01(ix, iz, seed + 12) * RootB.Length) % RootB.Length;
            return RootA[a] + RootB[b];
        }

        void Name(Settlement st, SettlementKind kind, int hash)
        {
            st.kind = kind;
            st.hash = hash ^ seed;
            st.displayName = kind switch
            {
                SettlementKind.Hamlet => st.name + " Hamlet",
                SettlementKind.Monastery => "Monastery of " + st.name,
                SettlementKind.Watchtower => st.name + " Watchtower",
                SettlementKind.WineCellar => "Old Marani of " + st.name,
                SettlementKind.Outpost => st.name + " Outpost",
                _ => st.name
            };
            int k = (int)(Noise2D.Hash01(hash, 5, seed + 15) * Keepers.Length) % Keepers.Length;
            st.keeperName = Keepers[k];
        }

        public static string KindLabel(SettlementKind k) => k switch
        {
            SettlementKind.Town => "Town",
            SettlementKind.WineCellar => "Wine cellar",
            _ => k.ToString()
        };

        // ------------------------------------------------------------------ regions
        static readonly string[] MountAdj = { "Thornspine", "Greyfang", "Ashen", "Cloudrest", "Ironcrown", "Eaglehold", "Frostvine", "Shadowstep" };
        static readonly string[] MountNoun = { "Range", "Peaks", "Heights", "Crags" };
        static readonly string[] LakeAdj = { "Mistwater", "Stillmere", "Silverglass", "Reedwater", "Moonlit", "Blackwine" };
        static readonly string[] LakeNoun = { "Lake", "Mere", "Waters" };
        static readonly string[] WoodAdj = { "Ashwood", "Duskleaf", "Oldroot", "Whisperpine", "Ravenwood", "Mossgate" };
        static readonly string[] WoodNoun = { "Forest", "Woods", "Thicket" };
        static readonly string[] LowAdj = { "Amber", "Saperavi", "Golden", "Crimson", "Sunlit", "Old Vine", "Harvest", "Rkatsiteli", "Honeyed", "Qvevri" };
        static readonly string[] LowNoun = { "Vale", "Hills", "Fields", "Terraces", "Valley", "Downs" };

        static string Pick(string[] arr, float r) => arr[Mathf.Min(arr.Length - 1, (int)(r * arr.Length))];

        /// <summary>The named region containing a world position (nearest jittered region centre).</summary>
        public Region RegionAt(float px, float pz)
        {
            float cell = regionScale * 0.8f;
            int cx = Mathf.FloorToInt(px / cell), cz = Mathf.FloorToInt(pz / cell);
            float best = float.MaxValue;
            int bx = cx, bz = cz;
            Vector2 bc = default;
            for (int z = cz - 1; z <= cz + 1; z++)
            for (int x = cx - 1; x <= cx + 1; x++)
            {
                var c = new Vector2((x + 0.15f + 0.7f * Noise2D.Hash01(x, z, seed + 21)) * cell,
                    (z + 0.15f + 0.7f * Noise2D.Hash01(x, z, seed + 22)) * cell);
                float d = (c - new Vector2(px, pz)).sqrMagnitude;
                if (d < best) { best = d; bx = x; bz = z; bc = c; }
            }
            long key = ((long)bx << 32) ^ (uint)bz;
            return regionCache.GetOrAdd(key, regionKey =>
            {
                RawValue(bc.x, bc.y, out float mask);
                float h = NaturalHeight(bc.x, bc.y, out _);
                float m = wet.Fbm(bc.x / moistureScale, bc.y / moistureScale, 3) * 0.5f + 0.5f;
                float r1 = Noise2D.Hash01(bx, bz, seed + 23), r2 = Noise2D.Hash01(bx, bz, seed + 24);
                var reg = new Region { center = bc };
                if (mask > 0.45f) { reg.kind = RegionKind.Mountains; reg.name = Pick(MountAdj, r1) + " " + Pick(MountNoun, r2); }
                else if (h < waterLevel) { reg.kind = RegionKind.Lake; reg.name = Pick(LakeAdj, r1) + " " + Pick(LakeNoun, r2); }
                else if (m > 0.56f)
                {
                    reg.kind = RegionKind.Forest;
                    var adj = Pick(WoodAdj, r1);
                    var noun = Pick(WoodNoun, r2);
                    if (adj.EndsWith("wood") && noun == "Woods") noun = "Forest"; // no "Ashwood Woods"
                    reg.name = adj + " " + noun;
                }
                else { reg.kind = RegionKind.Lowland; reg.name = Pick(LowAdj, r1) + " " + Pick(LowNoun, r2); }
                return reg;
            });
        }

        /// <summary>The settlement whose grounds contain a position, or null.</summary>
        public Settlement SettlementAt(float px, float pz)
        {
            var list = new List<Settlement>(4);
            var p = new Vector2(px, pz);
            SettlementsNear(p, p, list);
            foreach (var st in list)
                if ((st.center - p).sqrMagnitude < (st.radius + st.falloff) * (st.radius + st.falloff)) return st;
            return null;
        }

        /// <summary>Settlements within range of a point, nearest first (teleport destinations, maps).</summary>
        public List<Settlement> SettlementsWithin(Vector2 p, float range)
        {
            var list = new List<Settlement>();
            SettlementsNear(p - Vector2.one * range, p + Vector2.one * range, list);
            var unique = new List<Settlement>();
            foreach (var st in list)
                if (!unique.Contains(st) && (st.center - p).sqrMagnitude <= range * range) unique.Add(st);
            unique.Sort((a, b) => (a.center - p).sqrMagnitude.CompareTo((b.center - p).sqrMagnitude));
            return unique;
        }

        // ------------------------------------------------------------------ hunting grounds
        static readonly string[] HuntAdj = { "Gnarlroot", "Bloodvine", "Howling", "Sourgrape", "Bramble", "Withered", "Feral",
            "Crow's", "Thornback", "Forsaken", "Rotvine", "Tusker's", "Grimleaf", "Wolfsbane", "Blighted", "Shrieking",
            "Hollowvine", "Gravemoss", "Redfang", "Vinegar", "Murkroot", "Ironbark", "Dregs", "Ashgrape", "Blackthorn",
            "Wailing", "Cinder", "Bonevine", "Sallow", "Grimtusk", "Wildgrape", "Hag's" };
        static readonly string[] BossEpithets = { "Vine-Devourer", "Rot-Mother", "Gravekeeper", "Thornking", "Wine-Drowned",
            "Stoneheart", "Old Hunger", "Ashen Devi", "Grape-Thief", "Cellar Wyrm", "Hollow Crown", "Blight-Shepherd" };
        static readonly string[] HuntForest = { "Hollow", "Thicket", "Glade", "Den", "Grove", "Tangle" };
        static readonly string[] HuntMount = { "Ravine", "Crags", "Gorge", "Pass", "Scree", "Cliffs" };
        static readonly string[] HuntLow = { "Barrows", "Gully", "Ruins", "Wilds", "Burrows", "Old Press" };
        static readonly string[] HuntLake = { "Marsh", "Shallows", "Fen", "Bog" };

        /// <summary>Monster level a hunting ground at this distance from the starting town starts at.</summary>
        public int LevelAtDistance(float meters)
        {
            float t = Mathf.Clamp01((meters - 250f) / (levelDistance - 250f));
            return Mathf.Clamp(1 + Mathf.RoundToInt(t * 89f), 1, 90);
        }

        /// <summary>Hunting ground in a grid cell, or null. Deterministic and cached.</summary>
        public HuntingGround HuntingGroundInCell(int ix, int iz)
        {
            if (!huntingEnabled) return null;
            long key = ((long)ix << 32) ^ (uint)iz;
            var g = huntCache.GetOrAdd(key, cellKey =>
            {
                if (Noise2D.Hash01(ix, iz, seed + 41) > huntingChance) return NoGround;
                float jx = Noise2D.Hash01(ix, iz, seed + 42), jz = Noise2D.Hash01(ix, iz, seed + 43);
                // grid shifted half a cell against the settlement grid, so hunts sit between villages
                var c = new Vector2((ix + 0.5f + 0.25f + 0.5f * jx) * huntingSpacing, (iz + 0.5f + 0.25f + 0.5f * jz) * huntingSpacing);
                float radius = Mathf.Lerp(huntRadiusMin, huntRadiusMax, Noise2D.Hash01(ix, iz, seed + 44));
                if ((c - spawn.center).magnitude < spawn.radius * (1f + vineyardRing) + spawn.falloff + radius + 60f) return NoGround;
                float h = NaturalHeight(c.x, c.y, out float riv);
                if (h < waterLevel + 0.01f || riv > 0.5f) return NoGround;
                // keep clear of settlements and their vineyards
                var near = new List<Settlement>();
                SettlementsNear(c - Vector2.one * radius, c + Vector2.one * radius, near);
                foreach (var st in near)
                    if ((st.center - c).magnitude < st.radius * (1f + vineyardRing) + st.falloff + radius) return NoGround;
                // mostly dry land inside the ring
                int wetCount = 0;
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    if (NaturalHeight(c.x + Mathf.Cos(a) * radius * 0.7f, c.y + Mathf.Sin(a) * radius * 0.7f, out _) < waterLevel) wetCount++;
                }
                if (wetCount > 2) return NoGround;

                var region = RegionAt(c.x, c.y);
                int lvl = LevelAtDistance((c - spawn.center).magnitude) + Mathf.RoundToInt((Noise2D.Hash01(ix, iz, seed + 45) - 0.5f) * 4f);
                lvl = Mathf.Clamp(lvl, 1, 90);
                var nouns = region.kind == RegionKind.Mountains ? HuntMount : region.kind == RegionKind.Forest ? HuntForest
                    : region.kind == RegionKind.Lake ? HuntLake : HuntLow;
                // lattice pick instead of a hash: neighbouring cells never share an adjective
                int s1 = (int)(Noise2D.Hash01(1, 2, seed + 46) * 997), s2 = (int)(Noise2D.Hash01(3, 4, seed + 47) * 997);
                int adj = Mod(ix * 5 + iz * 11 + s1, HuntAdj.Length);
                int noun = Mod(ix * 2 + iz * 3 + s2 + adj / 3, nouns.Length);
                var ground = new HuntingGround
                {
                    name = HuntAdj[adj] + " " + nouns[noun],
                    center = c, radius = radius, terrain = region.kind,
                    minLevel = lvl, maxLevel = Mathf.Min(95, lvl + 4 + (lvl > 60 ? 2 : 0)),
                    hash = (ix * 92821 + iz * 68917) ^ seed
                };
                // roughly one ground in five (past the newbie fields) is the lair of a named raid boss
                if (lvl >= 8 && Noise2D.Hash01(ix, iz, seed + 48) < 0.22f)
                {
                    int a = (int)(Noise2D.Hash01(ix, iz, seed + 49) * RootA.Length) % RootA.Length;
                    int b = (int)(Noise2D.Hash01(ix, iz, seed + 50) * RootB.Length) % RootB.Length;
                    ground.raidBoss = RootA[a] + RootB[b] + " the " + Pick(BossEpithets, Noise2D.Hash01(ix, iz, seed + 51));
                }
                return ground;
            });
            return ReferenceEquals(g, NoGround) ? null : g;
        }

        /// <summary>Hunting grounds within range of a point, nearest first.</summary>
        public List<HuntingGround> HuntingGroundsWithin(Vector2 p, float range)
        {
            var result = new List<HuntingGround>();
            if (!huntingEnabled) return result;
            int x0 = Mathf.FloorToInt((p.x - range) / huntingSpacing) - 1, x1 = Mathf.FloorToInt((p.x + range) / huntingSpacing);
            int z0 = Mathf.FloorToInt((p.y - range) / huntingSpacing) - 1, z1 = Mathf.FloorToInt((p.y + range) / huntingSpacing);
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var g = HuntingGroundInCell(x, z);
                if (g != null && (g.center - p).sqrMagnitude <= range * range) result.Add(g);
            }
            result.Sort((a, b) => (a.center - p).sqrMagnitude.CompareTo((b.center - p).sqrMagnitude));
            return result;
        }

        /// <summary>The hunting ground containing a position (with a small margin), or null.</summary>
        public HuntingGround HuntingGroundAt(float px, float pz, float margin = 10f)
        {
            var p = new Vector2(px, pz);
            foreach (var g in HuntingGroundsWithin(p, huntRadiusMax + margin))
                if ((g.center - p).magnitude < g.radius + margin) return g;
            return null;
        }

        // ------------------------------------------------------------------ chunks
        /// <summary>Generate one chunk's samples (same layout as a baked chunk file). Thread-safe.</summary>
        public ChunkData BuildChunk(int cx, int cz)
        {
            int border = WorldSettings.Border;
            int stride = resolution + 1 + 2 * border;
            var c = new ChunkData
            {
                cx = cx, cz = cz, resolution = resolution, border = border, stride = stride,
                height01 = new float[stride * stride], moisture = new byte[stride * stride]
            };
            float ox = cx * chunkSize, oz = cz * chunkSize;
            var near = new List<Settlement>(8);
            SettlementsNear(new Vector2(ox - spacing, oz - spacing), new Vector2(ox + chunkSize + spacing, oz + chunkSize + spacing), near);
            var clear = new List<Vector3>();
            foreach (var st in near)
            {
                float r = st.radius * 0.85f;
                if (st.center.x + r < ox || st.center.x - r > ox + chunkSize || st.center.y + r < oz || st.center.y - r > oz + chunkSize) continue;
                clear.Add(new Vector3(st.center.x, st.center.y, r));
            }
            c.clearings = clear.Count > 0 ? clear.ToArray() : null;

            for (int z = 0; z < stride; z++)
            for (int x = 0; x < stride; x++)
            {
                float px = ox + (x - border) * spacing, pz = oz + (z - border) * spacing;
                float h = NaturalHeight(px, pz, out float riv);
                ApplySettlements(near, px, pz, ref h, out float village);
                int i = z * stride + x;
                c.height01[i] = h;
                c.moisture[i] = (byte)Mathf.RoundToInt(Moisture(px, pz, h, riv, village) * 255f);
            }
            return c;
        }

        float Moisture(float px, float pz, float h, float riverness, float village)
        {
            float m = wet.Fbm(px / moistureScale, pz / moistureScale, 3) * 0.5f + 0.5f;
            m += (waterLevel + 0.12f - h) * 0.9f;    // wetter near water
            m += riverness * 0.25f;                  // green river valleys
            m = Mathf.Lerp(m, 0.36f, Mathf.Min(village, 1f) * 0.85f); // dry, cultivated land → vineyards around settlements
            if (village > 1f) m = Mathf.Lerp(m, 0.48f, village - 1f); // the settlement itself stays open meadow
            return Mathf.Clamp01(m);
        }

        /// <summary>Height + moisture with a pre-fetched settlement list (fast path for maps).</summary>
        public void Sample(float px, float pz, List<Settlement> near, out float h, out float moisture)
        {
            h = NaturalHeight(px, pz, out float riv);
            ApplySettlements(near, px, pz, ref h, out float village);
            moisture = Moisture(px, pz, h, riv, village);
        }

        public float MoistureAt(float px, float pz)
        {
            float h = NaturalHeight(px, pz, out float riv);
            ApplySettlements(px, pz, ref h, out float village);
            return Moisture(px, pz, h, riv, village);
        }

        static int Mod(int a, int n) => ((a % n) + n) % n;

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }
    }
}
