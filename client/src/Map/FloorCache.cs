using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace FieldTablet
{
    /// <summary>
    /// Saved floor drawings (the floor you were on inside a building) in BepInEx/cache/FieldTablet/floors.
    /// They live in their own folder with their own format version, so nothing here ever touches the saved surface
    /// maps and a surface map change never deletes floor drawings. Each drawing is a PNG plus a small .bin with its
    /// area and the ground height under every pixel (16-bit, centimetres below the drawing's start height).
    /// </summary>
    internal static class FloorCache
    {
        private const int FormatVersion = 2;
        private const int Magic = 0x46544C46; // "FLTF"
        private const ushort NoGround = ushort.MaxValue;

        private static string Directory => Path.Combine(BepInEx.Paths.CachePath, "FieldTablet", "floors");

        public static string Key(string location, int tileX, int tileZ, int floor, int pixels) =>
            $"{location}_{tileX}_{tileZ}_{floor}_{pixels}_f{FormatVersion}";

        /// <summary>Calls <paramref name="done"/> with the saved drawing, or null when there is none or it can't be read.</summary>
        public static IEnumerator Load(string key, Action<MapData> done)
        {
            if (!Settings.CacheMaps.Value)
            {
                done(null);
                yield break;
            }

            MapData map = null;
            byte[] png = null;
            var read = Task.Run(() =>
            {
                try
                {
                    string pngPath = Path.Combine(Directory, key + ".png");
                    string binPath = Path.Combine(Directory, key + ".bin");
                    if (!File.Exists(pngPath) || !File.Exists(binPath)) return;
                    map = ReadBin(File.ReadAllBytes(binPath));
                    if (map != null) png = File.ReadAllBytes(pngPath);
                }
                catch
                {
                    map = null; // unreadable: it simply gets drawn again
                }
            });
            while (!read.IsCompleted) yield return null;

            if (map == null || png == null)
            {
                done(null);
                yield break;
            }

            Texture2D texture = null;
            try
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (texture.LoadImage(png, true) && texture.width == map.Width && texture.height == map.Height)
                {
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    map.Texture = texture;
                    map.Ready = true;
                    map.Progress = 1f;
                }
                else
                {
                    UnityEngine.Object.Destroy(texture);
                    map = null;
                }
            }
            catch
            {
                if (texture != null) UnityEngine.Object.Destroy(texture);
                map = null;
            }
            done(map);
        }

        public static void SaveInBackground(string key, MapData map, Color32[] pixels)
        {
            if (!Settings.CacheMaps.Value || pixels == null || map.Heights == null || !map.Ceiling.HasValue) return;

            int width = map.Width, height = map.Height;
            float minX = map.MinX, minZ = map.MinZ, sizeX = map.SizeX, sizeZ = map.SizeZ, top = map.Ceiling.Value;
            float[] heights = map.Heights;
            Task.Run(() =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Directory);
                    byte[] png = ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8A8_UNorm, (uint)width, (uint)height);
                    using (var stream = new MemoryStream(32 + heights.Length * 2))
                    using (var writer = new BinaryWriter(stream))
                    {
                        writer.Write(Magic);
                        writer.Write(FormatVersion);
                        writer.Write(minX);
                        writer.Write(minZ);
                        writer.Write(sizeX);
                        writer.Write(sizeZ);
                        writer.Write(top);
                        writer.Write(width);
                        writer.Write(height);
                        foreach (float h in heights)
                        {
                            writer.Write(float.IsNaN(h) ? NoGround : (ushort)Mathf.Clamp(Mathf.RoundToInt((top - h) * 100f), 0, NoGround - 1));
                        }
                        writer.Flush();
                        File.WriteAllBytes(Path.Combine(Directory, key + ".png"), png);
                        File.WriteAllBytes(Path.Combine(Directory, key + ".bin"), stream.ToArray());
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not save a floor drawing: " + ex.Message);
                }
            });
        }

        private static MapData ReadBin(byte[] data)
        {
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                if (data.Length < 36 || reader.ReadInt32() != Magic || reader.ReadInt32() != FormatVersion) return null;
                var map = new MapData
                {
                    MinX = reader.ReadSingle(),
                    MinZ = reader.ReadSingle(),
                    SizeX = reader.ReadSingle(),
                    SizeZ = reader.ReadSingle(),
                    Ceiling = reader.ReadSingle(),
                    Width = reader.ReadInt32(),
                    Height = reader.ReadInt32(),
                    Transparent = true,
                };
                int count = map.Width * map.Height;
                if (map.Width <= 0 || map.Height <= 0 || data.Length != 36 + count * 2) return null;
                float top = map.Ceiling.Value;
                var heights = new float[count];
                for (int i = 0; i < count; i++)
                {
                    ushort v = reader.ReadUInt16();
                    heights[i] = v == NoGround ? float.NaN : top - v / 100f;
                }
                map.Heights = heights;
                return map;
            }
        }
    }
}
