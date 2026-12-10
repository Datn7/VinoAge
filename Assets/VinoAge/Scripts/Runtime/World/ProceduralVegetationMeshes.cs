using System.Collections.Generic;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>
    /// Low-poly, flat-shaded placeholder vegetation built from simple shapes.
    /// Vertex color = albedo, vertex alpha = wind sway weight (0 at the root).
    /// Replace any shape with your own model via VegetationLayer.shape = Custom.
    /// </summary>
    public static class ProceduralVegetationMeshes
    {
        static readonly Dictionary<VegetationShape, Mesh> cache = new Dictionary<VegetationShape, Mesh>();

        public static Mesh Get(VegetationShape shape)
        {
            if (cache.TryGetValue(shape, out var m) && m != null) return m;
            var b = new Builder(shape.GetHashCode() + 7);
            switch (shape)
            {
                case VegetationShape.PineTree: Pine(b); break;
                case VegetationShape.BroadleafTree: Broadleaf(b); break;
                case VegetationShape.Bush: Bush(b); break;
                case VegetationShape.Rock: Rock(b); break;
                case VegetationShape.GrassClump: Grass(b); break;
                case VegetationShape.Grapevine: Grapevine(b); break;
                default: Rock(b); break;
            }
            m = b.ToMesh("VinoAge " + shape);
            cache[shape] = m;
            return m;
        }

        static readonly Color Bark = new Color(0.33f, 0.22f, 0.14f);
        static readonly Color PineGreen = new Color(0.13f, 0.28f, 0.16f);
        static readonly Color LeafGreen = new Color(0.27f, 0.45f, 0.17f);
        static readonly Color BushGreen = new Color(0.24f, 0.4f, 0.16f);
        static readonly Color RockGrey = new Color(0.5f, 0.48f, 0.46f);
        static readonly Color GrassBase = new Color(0.25f, 0.42f, 0.14f);
        static readonly Color GrassTip = new Color(0.55f, 0.66f, 0.3f);
        static readonly Color VineLeaf = new Color(0.32f, 0.5f, 0.18f);
        static readonly Color Grape = new Color(0.3f, 0.06f, 0.2f);
        static readonly Color Post = new Color(0.4f, 0.3f, 0.2f);

        static void Pine(Builder b)
        {
            b.Prism(Vector3.zero, 0.16f, 0.12f, 1.4f, 6, Bark, 4.8f);
            b.Cone(new Vector3(0, 1.0f, 0), 1.5f, 1.9f, 7, PineGreen, 4.8f);
            b.Cone(new Vector3(0, 2.1f, 0), 1.15f, 1.7f, 7, PineGreen * 1.1f, 4.8f);
            b.Cone(new Vector3(0, 3.1f, 0), 0.75f, 1.6f, 7, PineGreen * 1.2f, 4.8f);
        }

        static void Broadleaf(Builder b)
        {
            b.Prism(Vector3.zero, 0.22f, 0.15f, 2.0f, 6, Bark, 4.6f);
            b.Blob(new Vector3(0, 2.8f, 0), new Vector3(1.6f, 1.2f, 1.6f), 4, 7, LeafGreen, 4.6f, 0.15f);
            b.Blob(new Vector3(0.7f, 3.4f, 0.3f), new Vector3(1.0f, 0.9f, 1.0f), 3, 6, LeafGreen * 1.1f, 4.6f, 0.15f);
            b.Blob(new Vector3(-0.6f, 3.3f, -0.4f), new Vector3(1.0f, 0.8f, 1.0f), 3, 6, LeafGreen * 0.95f, 4.6f, 0.15f);
        }

        static void Bush(Builder b)
        {
            b.Blob(new Vector3(0, 0.45f, 0), new Vector3(0.8f, 0.55f, 0.8f), 3, 6, BushGreen, 1.2f, 0.2f);
            b.Blob(new Vector3(0.35f, 0.6f, 0.2f), new Vector3(0.5f, 0.45f, 0.5f), 3, 5, BushGreen * 1.15f, 1.2f, 0.2f);
        }

        static void Rock(Builder b)
        {
            b.Blob(new Vector3(0, 0.25f, 0), new Vector3(0.9f, 0.6f, 0.75f), 4, 7, RockGrey, 0f, 0.3f);
        }

        static void Grass(Builder b)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.047f + 0.3f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                var side = Vector3.Cross(Vector3.up, dir) * 0.045f;
                var root = dir * 0.08f;
                var tip = root + dir * 0.18f + Vector3.up * (0.4f + 0.1f * (i % 3));
                b.DoubleTri(root - side, root + side, tip, GrassBase, GrassTip, 0.5f);
            }
        }

        static void Grapevine(Builder b)
        {
            b.Prism(Vector3.zero, 0.05f, 0.05f, 1.45f, 4, Post, 0f);
            b.Blob(new Vector3(0, 1.05f, 0), new Vector3(0.75f, 0.45f, 0.3f), 3, 6, VineLeaf, 1.6f, 0.15f);
            b.Blob(new Vector3(0.35f, 0.9f, 0.05f), new Vector3(0.4f, 0.3f, 0.25f), 2, 5, VineLeaf * 1.1f, 1.6f, 0.15f);
            b.Blob(new Vector3(-0.2f, 0.78f, 0.2f), new Vector3(0.09f, 0.14f, 0.09f), 2, 4, Grape, 1.6f, 0f);
            b.Blob(new Vector3(0.25f, 0.75f, 0.2f), new Vector3(0.09f, 0.14f, 0.09f), 2, 4, Grape, 1.6f, 0f);
            b.Blob(new Vector3(0.05f, 0.8f, -0.2f), new Vector3(0.08f, 0.12f, 0.08f), 2, 4, Grape, 1.6f, 0f);
        }

        /// <summary>Triangle-soup builder (unshared vertices → flat shading).</summary>
        sealed class Builder
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Color> c = new List<Color>();
            readonly System.Random rng;

            public Builder(int seed) => rng = new System.Random(seed);

            float Sway(Vector3 p, float swayHeight) => swayHeight <= 0 ? 0 : Mathf.Clamp01(p.y / swayHeight) * Mathf.Clamp01(p.y / swayHeight);

            void Tri(Vector3 a, Vector3 b2, Vector3 c2, Color col, float swayHeight)
            {
                foreach (var p in new[] { a, b2, c2 })
                {
                    v.Add(p);
                    var cc = col;
                    cc.a = Sway(p, swayHeight);
                    c.Add(cc);
                }
            }

            public void DoubleTri(Vector3 a, Vector3 b2, Vector3 tip, Color baseCol, Color tipCol, float swayHeight)
            {
                void Add(Vector3 p, Color col) { v.Add(p); col.a = Mathf.Clamp01(p.y / swayHeight); c.Add(col); }
                Add(a, baseCol); Add(tip, tipCol); Add(b2, baseCol);
                Add(a, baseCol); Add(b2, baseCol); Add(tip, tipCol);
            }

            static Vector3 Ring(float radius, int i, int sides, float y) =>
                new Vector3(Mathf.Cos(i * Mathf.PI * 2f / sides) * radius, y, Mathf.Sin(i * Mathf.PI * 2f / sides) * radius);

            public void Prism(Vector3 basePos, float r0, float r1, float height, int sides, Color col, float sway)
            {
                for (int i = 0; i < sides; i++)
                {
                    var b0 = basePos + Ring(r0, i, sides, 0); var b1 = basePos + Ring(r0, i + 1, sides, 0);
                    var t0 = basePos + Ring(r1, i, sides, height); var t1 = basePos + Ring(r1, i + 1, sides, height);
                    Tri(b0, t0, t1, col, sway);
                    Tri(b0, t1, b1, col, sway);
                }
            }

            public void Cone(Vector3 basePos, float radius, float height, int sides, Color col, float sway)
            {
                var apex = basePos + Vector3.up * height;
                for (int i = 0; i < sides; i++)
                {
                    var p0 = basePos + Ring(radius, i, sides, 0);
                    var p1 = basePos + Ring(radius, i + 1, sides, 0);
                    Tri(p0, apex, p1, col, sway);
                    Tri(basePos, p0, p1, col * 0.7f, sway);
                }
            }

            public void Blob(Vector3 center, Vector3 radius, int rings, int segments, Color col, float sway, float jitter)
            {
                var grid = new Vector3[rings + 1, segments];
                for (int j = 0; j <= rings; j++)
                {
                    float lat = -Mathf.PI / 2 + Mathf.PI * j / rings;
                    for (int i = 0; i < segments; i++)
                    {
                        float lon = i * Mathf.PI * 2f / segments;
                        var dir = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                        float k = 1f + ((float)rng.NextDouble() - 0.5f) * 2f * jitter;
                        grid[j, i] = center + Vector3.Scale(dir, radius) * k;
                    }
                }
                for (int j = 0; j < rings; j++)
                for (int i = 0; i < segments; i++)
                {
                    int i1 = (i + 1) % segments;
                    float shade = 0.85f + 0.3f * j / rings; // darker underneath
                    Tri(grid[j, i], grid[j + 1, i], grid[j + 1, i1], col * shade, sway);
                    Tri(grid[j, i], grid[j + 1, i1], grid[j, i1], col * shade, sway);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(v);
                m.SetColors(c);
                var idx = new int[v.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = i;
                m.SetTriangles(idx, 0);
                m.RecalculateNormals();
                m.RecalculateBounds();
                m.UploadMeshData(true);
                return m;
            }
        }
    }
}
