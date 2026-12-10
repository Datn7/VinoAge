using UnityEngine;

namespace VinoAge.World
{
    /// <summary>Biome weights at a point. Plain struct, safe to use from worker threads.</summary>
    public struct BiomeWeights
    {
        public float shore, meadow, vineyard, forest, highland, snow;

        public float For(BiomeMask mask)
        {
            float w = 0;
            if ((mask & BiomeMask.Shore) != 0) w += shore;
            if ((mask & BiomeMask.Meadow) != 0) w += meadow;
            if ((mask & BiomeMask.Vineyard) != 0) w += vineyard;
            if ((mask & BiomeMask.Forest) != 0) w += forest;
            if ((mask & BiomeMask.Highland) != 0) w += highland;
            if ((mask & BiomeMask.Snow) != 0) w += snow;
            return w;
        }
    }

    /// <summary>Thread-safe copy of the biome parameters from WorldSettings.</summary>
    public sealed class BiomePalette
    {
        public Color underwater, shore, meadow, vineyard, forest, highland, cliff, snow;
        public float waterLevel, snowLine, highlandLine, cliffSlope, colorNoise;
        public int seed;

        public static BiomePalette From(WorldSettings s) => new BiomePalette
        {
            underwater = s.underwater, shore = s.shore, meadow = s.meadow, vineyard = s.vineyard,
            forest = s.forest, highland = s.highland, cliff = s.cliff, snow = s.snow,
            waterLevel = s.waterLevel, snowLine = s.snowLine, highlandLine = s.highlandLine,
            cliffSlope = s.cliffSlope, colorNoise = s.colorNoise, seed = s.seed
        };

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        /// <param name="h">normalized height 0..1</param>
        /// <param name="slope">degrees</param>
        /// <param name="moisture">0..1</param>
        public BiomeWeights Weights(float h, float slope, float moisture)
        {
            var w = new BiomeWeights();
            float aboveWater = h - waterLevel;
            w.shore = 1f - Smooth(0.005f, 0.035f, aboveWater);
            w.snow = Smooth(snowLine - 0.03f, snowLine + 0.03f, h);
            w.highland = Mathf.Max(Smooth(highlandLine - 0.05f, highlandLine + 0.05f, h),
                                   Smooth(cliffSlope - 12f, cliffSlope, slope)) * (1f - w.snow);
            float lowland = Mathf.Clamp01(1f - w.shore - w.snow - w.highland);
            float forest = Smooth(0.5f, 0.62f, moisture);
            float vine = Smooth(0.45f, 0.35f, moisture) * (1f - Smooth(0.3f, 0.42f, h));
            float meadow = Mathf.Max(0f, 1f - forest - vine);
            float sum = forest + vine + meadow;
            w.forest = lowland * forest / sum;
            w.vineyard = lowland * vine / sum;
            w.meadow = lowland * meadow / sum;
            return w;
        }

        public Color32 VertexColor(float h, float slope, float moisture, int gx, int gz)
        {
            Color c;
            if (h < waterLevel)
            {
                c = underwater;
            }
            else
            {
                var w = Weights(h, slope, moisture);
                c = shore * w.shore + meadow * w.meadow + vineyard * w.vineyard + forest * w.forest +
                    highland * w.highland + snow * w.snow;
                float cliffT = Smooth(cliffSlope - 6f, cliffSlope + 8f, slope) * (1f - w.snow * 0.5f);
                c = Color.Lerp(c, cliff, cliffT);
            }
            float n = (Noise2D.Hash01(gx, gz, seed) - 0.5f) * 2f * colorNoise;
            c.r = Mathf.Clamp01(c.r + n);
            c.g = Mathf.Clamp01(c.g + n);
            c.b = Mathf.Clamp01(c.b + n * 0.6f);
            var c32 = (Color32)c;
            c32.a = 0; // no wind sway on terrain
            return c32;
        }
    }
}
