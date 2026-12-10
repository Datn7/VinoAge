using System;

namespace VinoAge.World
{
    /// <summary>Seeded, thread-safe 2D Perlin noise with fBm and ridged variants.</summary>
    public sealed class Noise2D
    {
        readonly int[] perm = new int[512];

        static readonly float[] GradX = { 1, -1, 1, -1, 1, -1, 0, 0, 0.7071f, -0.7071f, 0.7071f, -0.7071f };
        static readonly float[] GradY = { 0, 0, 1, -1, 1, 1, 1, -1, 0.7071f, 0.7071f, -0.7071f, -0.7071f };

        public Noise2D(int seed)
        {
            var p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            var rng = new Random(seed);
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (p[i], p[j]) = (p[j], p[i]);
            }
            for (int i = 0; i < 512; i++) perm[i] = p[i & 255];
        }

        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        float Grad(int hash, float x, float y)
        {
            int h = hash % 12;
            return GradX[h] * x + GradY[h] * y;
        }

        /// <summary>Roughly -1..1.</summary>
        public float Perlin(float x, float y)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float xf = x - xi, yf = y - yi;
            xi &= 255;
            yi &= 255;
            float u = Fade(xf), v = Fade(yf);
            int aa = perm[perm[xi] + yi], ab = perm[perm[xi] + yi + 1];
            int ba = perm[perm[xi + 1] + yi], bb = perm[perm[xi + 1] + yi + 1];
            float x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u);
            float x2 = Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u);
            return Lerp(x1, x2, v) * 1.4142f;
        }

        /// <summary>Fractal sum, roughly -1..1.</summary>
        public float Fbm(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Perlin(x, y) * amp;
                norm += amp;
                amp *= gain;
                x = x * lacunarity + 17.3f;
                y = y * lacunarity + 41.7f;
            }
            return sum / norm;
        }

        /// <summary>Ridged multifractal, 0..1 (sharp mountain crests).</summary>
        public float Ridged(float x, float y, int octaves, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0, amp = 0.5f, norm = 0, weight = 1;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Math.Abs(Perlin(x, y));
                n *= n * weight;
                weight = Math.Min(1f, Math.Max(0f, n * 2f));
                sum += n * amp;
                norm += amp;
                amp *= gain;
                x = x * lacunarity + 9.1f;
                y = y * lacunarity + 23.9f;
            }
            return sum / norm;
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        /// <summary>Deterministic integer hash → 0..1 (for per-vertex/per-instance randomness).</summary>
        public static float Hash01(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
