using System;
using System.IO;
using UnityEngine;

namespace VinoAge.World
{
    /// <summary>
    /// One chunk's baked samples: (res + 1 + 2*border)^2 heights (16-bit) and moisture (8-bit).
    /// The 1-sample border lets normals match perfectly across chunk seams.
    /// File layout: "VACH" | version | res | border | ushort heights[] | byte moisture[]
    /// </summary>
    public sealed class ChunkData
    {
        const int Magic = 0x48434156; // "VACH"

        public int cx, cz;
        public int resolution;   // quads per side
        public int border;
        public int stride;       // samples per row (res + 1 + 2*border)
        public float[] height01; // normalized 0..1
        public byte[] moisture;
        /// <summary>Open plazas (world x, z, radius) where no trees, rocks or bushes grow.</summary>
        public Vector3[] clearings;

        public float Height01(int lx, int lz) => height01[(lz + border) * stride + lx + border];
        public float Moisture01(int lx, int lz) => moisture[(lz + border) * stride + lx + border] / 255f;

        /// <summary>Bilinear normalized height at local sample coords (0..res).</summary>
        public float SampleHeight01(float lx, float lz)
        {
            lx = Mathf.Clamp(lx, 0, resolution);
            lz = Mathf.Clamp(lz, 0, resolution);
            int x = Mathf.Min((int)lx, resolution - 1), z = Mathf.Min((int)lz, resolution - 1);
            float u = lx - x, v = lz - z;
            float a = Height01(x, z), b = Height01(x + 1, z), c = Height01(x, z + 1), d = Height01(x + 1, z + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        public static byte[] Encode(WorldHeightfield f, int cx, int cz, int res, int border)
        {
            int stride = res + 1 + 2 * border;
            using var ms = new MemoryStream(16 + stride * stride * 3);
            using var bw = new BinaryWriter(ms);
            bw.Write(Magic);
            bw.Write(WorldSettings.FileVersion);
            bw.Write(res);
            bw.Write(border);
            int gx0 = cx * res - border, gz0 = cz * res - border;
            for (int z = 0; z < stride; z++)
            for (int x = 0; x < stride; x++)
                bw.Write((ushort)Mathf.RoundToInt(f.H(gx0 + x, gz0 + z) * 65535f));
            for (int z = 0; z < stride; z++)
            for (int x = 0; x < stride; x++)
                bw.Write((byte)Mathf.RoundToInt(f.M(gx0 + x, gz0 + z) * 255f));
            return ms.ToArray();
        }

        /// <summary>Thread-safe decode.</summary>
        public static ChunkData Decode(byte[] bytes, int cx, int cz)
        {
            using var br = new BinaryReader(new MemoryStream(bytes));
            if (br.ReadInt32() != Magic) throw new InvalidDataException("Not a VinoAge chunk file");
            int version = br.ReadInt32();
            if (version != WorldSettings.FileVersion) throw new InvalidDataException($"Chunk version {version} unsupported");
            var c = new ChunkData { cx = cx, cz = cz, resolution = br.ReadInt32(), border = br.ReadInt32() };
            c.stride = c.resolution + 1 + 2 * c.border;
            int n = c.stride * c.stride;
            c.height01 = new float[n];
            for (int i = 0; i < n; i++) c.height01[i] = br.ReadUInt16() / 65535f;
            c.moisture = br.ReadBytes(n);
            return c;
        }
    }
}
