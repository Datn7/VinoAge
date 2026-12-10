using UnityEngine;

namespace VinoAge.World
{
    /// <summary>Raw mesh arrays, built off the main thread and uploaded later.</summary>
    public sealed class MeshArrays
    {
        public Vector3[] vertices;
        public Vector3[] normals;
        public Color32[] colors;
        public int[] indices;
        public Bounds bounds;

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(vertices);
            m.SetNormals(normals);
            m.SetColors(colors);
            m.SetTriangles(indices, 0, false);
            m.bounds = bounds;
            return m;
        }
    }

    /// <summary>
    /// Builds a chunk's terrain mesh at a given LOD (step = 1, 2, 4, 8 samples).
    /// Normals come from full-resolution neighbours (incl. the border), so lighting matches
    /// across chunk edges and LODs. Edges get a vertical "skirt" that hides LOD seams.
    /// Pure C#: safe to run on worker threads.
    /// </summary>
    public static class ChunkMeshBuilder
    {
        public static MeshArrays Build(ChunkData c, int step, float spacing, float heightScale, BiomePalette palette)
        {
            int res = c.resolution;
            step = Mathf.Clamp(step, 1, res / 2);
            int n = res / step + 1;
            int gridCount = n * n;
            int edgeCount = 4 * (n - 1);
            int vCount = gridCount + edgeCount;

            var verts = new Vector3[vCount];
            var normals = new Vector3[vCount];
            var colors = new Color32[vCount];
            float minY = float.MaxValue, maxY = float.MinValue;

            for (int gz = 0; gz < n; gz++)
            for (int gx = 0; gx < n; gx++)
            {
                int lx = gx * step, lz = gz * step;
                float h01 = c.Height01(lx, lz);
                float y = h01 * heightScale;
                int i = gz * n + gx;
                verts[i] = new Vector3(lx * spacing, y, lz * spacing);

                float hl = c.Height01(lx - 1, lz) * heightScale, hr = c.Height01(lx + 1, lz) * heightScale;
                float hd = c.Height01(lx, lz - 1) * heightScale, hu = c.Height01(lx, lz + 1) * heightScale;
                var nrm = new Vector3(hl - hr, 2f * spacing, hd - hu).normalized;
                normals[i] = nrm;

                float slope = Mathf.Acos(Mathf.Clamp(nrm.y, -1f, 1f)) * Mathf.Rad2Deg;
                colors[i] = palette.VertexColor(h01, slope, c.Moisture01(lx, lz),
                    c.cx * res + lx, c.cz * res + lz);
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            // --- grid triangles
            int skirtQuads = edgeCount;
            var idx = new int[(n - 1) * (n - 1) * 6 + skirtQuads * 12];
            int t = 0;
            for (int z = 0; z < n - 1; z++)
            for (int x = 0; x < n - 1; x++)
            {
                int v00 = z * n + x, v10 = v00 + 1, v01 = v00 + n, v11 = v01 + 1;
                idx[t++] = v00; idx[t++] = v01; idx[t++] = v11;
                idx[t++] = v00; idx[t++] = v11; idx[t++] = v10;
            }

            // --- skirts: walk the border loop once, drop a copy of each vertex below it
            // Far LODs can sit at the edge of the streamed area, where a cut through a mountain must
            // reach down to the (lower, coarser) horizon mesh: give them deep skirts.
            float skirt = spacing * step * 2f + 1f + (step >= 4 ? heightScale * 0.3f : 0f);
            var loop = new int[edgeCount];
            int k = 0;
            for (int x = 0; x < n - 1; x++) loop[k++] = x;                         // bottom edge →
            for (int z = 0; z < n - 1; z++) loop[k++] = z * n + (n - 1);           // right edge ↑
            for (int x = n - 1; x > 0; x--) loop[k++] = (n - 1) * n + x;           // top edge ←
            for (int z = n - 1; z > 0; z--) loop[k++] = z * n;                     // left edge ↓

            int sBase = gridCount;
            for (int e = 0; e < edgeCount; e++)
            {
                int src = loop[e];
                verts[sBase + e] = verts[src] - new Vector3(0, skirt, 0);
                normals[sBase + e] = normals[src];
                colors[sBase + e] = colors[src];
            }
            for (int e = 0; e < edgeCount; e++)
            {
                int a = loop[e], b = loop[(e + 1) % edgeCount];
                int sa = sBase + e, sb = sBase + (e + 1) % edgeCount;
                // both windings: skirts must never show a hole from either side
                idx[t++] = a; idx[t++] = b; idx[t++] = sb;
                idx[t++] = a; idx[t++] = sb; idx[t++] = sa;
                idx[t++] = a; idx[t++] = sb; idx[t++] = b;
                idx[t++] = a; idx[t++] = sa; idx[t++] = sb;
            }

            float size = res * spacing;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(0, minY - skirt, 0), new Vector3(size, maxY, size));

            if (t != idx.Length) System.Array.Resize(ref idx, t);
            return new MeshArrays { vertices = verts, normals = normals, colors = colors, indices = idx, bounds = bounds };
        }
    }
}
