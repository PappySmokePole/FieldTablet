using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FieldTablet
{
    /// <summary>
    /// Same functions as Unity's Mathf, in plain C#. On the 5.0 (IL2CPP) game every Unity Mathf call goes through the
    /// game's runtime: far too slow for millions of map pixels, and not allowed on worker threads. This class sits in
    /// our namespace, so all code here uses it instead of Unity's.
    /// </summary>
    internal static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;

        public static float Abs(float v) => Math.Abs(v);
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float Sqrt(float v) => MathF.Sqrt(v);
        public static float Sin(float v) => MathF.Sin(v);
        public static float Cos(float v) => MathF.Cos(v);
        public static float Atan2(float y, float x) => MathF.Atan2(y, x);
        public static float Repeat(float t, float length) => Clamp(t - MathF.Floor(t / length) * length, 0f, length);
        public static int RoundToInt(float v) => (int)MathF.Round(v);
        public static int FloorToInt(float v) => (int)MathF.Floor(v);
        public static float Ceil(float v) => MathF.Ceiling(v);
        public static int CeilToInt(float v) => (int)MathF.Ceiling(v);
        public static bool Approximately(float a, float b) => Abs(b - a) < Max(1E-06f * Max(Abs(a), Abs(b)), float.Epsilon * 8f);
        public static float MoveTowards(float current, float target, float maxDelta) =>
            Abs(target - current) <= maxDelta ? target : current + Math.Sign(target - current) * maxDelta;
    }

    /// <summary>Writes a PNG on a worker thread (Unity's encoder may only be used on the game thread).</summary>
    internal static class Png
    {
        private static readonly uint[] CrcTable = MakeCrcTable();

        /// <param name="pixels">Rows from the bottom up, as Unity textures store them.</param>
        public static byte[] Encode(UnityEngine.Color32[] pixels, int width, int height)
        {
            using var file = new MemoryStream();
            file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });

            var header = new byte[13];
            PutInt(header, 0, width);
            PutInt(header, 4, height);
            header[8] = 8; // bits per channel
            header[9] = 6; // RGBA
            Chunk(file, "IHDR", header);

            using (var data = new MemoryStream())
            {
                using (var zip = new ZLibStream(data, CompressionLevel.Fastest, true))
                {
                    var row = new byte[1 + width * 4];
                    row[0] = 1; // filter: difference to the pixel on the left
                    for (int y = height - 1; y >= 0; y--)
                    {
                        byte r = 0, g = 0, b = 0, a = 0;
                        for (int x = 0, o = 1; x < width; x++, o += 4)
                        {
                            var p = pixels[y * width + x];
                            row[o] = (byte)(p.r - r);
                            row[o + 1] = (byte)(p.g - g);
                            row[o + 2] = (byte)(p.b - b);
                            row[o + 3] = (byte)(p.a - a);
                            r = p.r; g = p.g; b = p.b; a = p.a;
                        }
                        zip.Write(row);
                    }
                }
                Chunk(file, "IDAT", data.ToArray());
            }
            Chunk(file, "IEND", Array.Empty<byte>());
            return file.ToArray();
        }

        private static void Chunk(Stream file, string type, byte[] data)
        {
            var number = new byte[4];
            PutInt(number, 0, data.Length);
            file.Write(number);
            var name = Encoding.ASCII.GetBytes(type);
            file.Write(name);
            file.Write(data);
            PutInt(number, 0, (int)~Crc(Crc(0xFFFFFFFF, name), data));
            file.Write(number);
        }

        private static uint Crc(uint crc, byte[] data)
        {
            foreach (byte b in data) crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        private static void PutInt(byte[] into, int at, int value)
        {
            into[at] = (byte)(value >> 24);
            into[at + 1] = (byte)(value >> 16);
            into[at + 2] = (byte)(value >> 8);
            into[at + 3] = (byte)value;
        }
    }
}
