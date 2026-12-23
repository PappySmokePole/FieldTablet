using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Text.Json;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace FieldTablet
{
    /// <summary>
    /// Saved surface maps in BepInEx/cache/FieldTablet: a PNG, the height grid (.hgt, raw floats) and the area (.json).
    /// Files are read and written on worker threads; only the PNG decode runs on the game thread.
    /// </summary>
    internal static class MapCache
    {
        private const int FormatVersion = 3;

        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private class BoundsFile
        {
#pragma warning disable IDE1006, CS0649 // JSON field names
            public float minX, minZ, sizeX, sizeZ, topY;
            public int width, height, version;
#pragma warning restore IDE1006, CS0649
        }

        private static string Directory => Path.Combine(BepInEx.Paths.CachePath, "FieldTablet");

        private static string Key(string location, int resolution) => $"{location}_{resolution}_v{FormatVersion}";

        /// <summary>Loads a saved map; calls <paramref name="done"/> with null when there is none or it can't be read.</summary>
        public static IEnumerator Load(string location, int resolution, int textureTurn, Action<MapData> done)
        {
            if (!Settings.CacheMaps.Value)
            {
                done(null);
                yield break;
            }

            string key = Key(location, resolution);
            BoundsFile bounds = null;
            float[] heights = null;
            byte[] png = null;
            string error = null;

            var read = Task.Run(() =>
            {
                try
                {
                    string pngPath = Path.Combine(Directory, key + ".png");
                    string jsonPath = Path.Combine(Directory, key + ".json");
                    string heightPath = Path.Combine(Directory, key + ".hgt");
                    if (!File.Exists(pngPath) || !File.Exists(jsonPath) || !File.Exists(heightPath)) return;

                    var b = JsonSerializer.Deserialize<BoundsFile>(File.ReadAllText(jsonPath), Json);
                    if (b == null || b.version != FormatVersion) return;
                    byte[] raw = File.ReadAllBytes(heightPath);
                    if (raw.Length != b.width * b.height * sizeof(float)) return;

                    heights = new float[b.width * b.height];
                    Buffer.BlockCopy(raw, 0, heights, 0, raw.Length);
                    png = File.ReadAllBytes(pngPath);
                    bounds = b;
                    DeleteOutdated(location);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    bounds = null;
                }
            });
            while (!read.IsCompleted) yield return null;

            if (bounds == null || png == null || heights == null)
            {
                if (error != null) Plugin.Log.LogWarning("Saved map could not be read, drawing it again: " + error);
                done(null);
                yield break;
            }

            var watch = Stopwatch.StartNew();
            MapData map = null;
            try
            {
                bool turn = (textureTurn & 1) == 1;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (ImageConversion.LoadImage(texture, (Il2CppStructArray<byte>)png, !turn))
                {
                    if (turn)
                    {
                        // Factory and Labs: the saved picture follows the world axes; turn it north-up once here.
                        var turned = MapShader.Upload(texture.width, texture.height, texture.GetPixels32(), textureTurn);
                        UnityEngine.Object.Destroy(texture);
                        texture = turned;
                    }
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    map = new MapData
                    {
                        Texture = texture,
                        MinX = bounds.minX,
                        MinZ = bounds.minZ,
                        SizeX = bounds.sizeX,
                        SizeZ = bounds.sizeZ,
                        Width = bounds.width,
                        Height = bounds.height,
                        Heights = heights,
                        TextureTurn = turn ? textureTurn : 0,
                        Ready = true,
                        Progress = 1f,
                    };
                }
                else
                {
                    UnityEngine.Object.Destroy(texture);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Saved map could not be decoded: " + ex.Message);
            }
            Plugin.Log.LogInfo($"Saved map for {location} {(map != null ? "loaded" : "unusable")} ({watch.ElapsedMilliseconds} ms).");
            done(map);
        }

        public static void SaveInBackground(string location, int resolution, MapData map, Color32[] pixels, float topY)
        {
            if (!Settings.CacheMaps.Value) return;

            string key = Key(location, resolution);
            float[] heights = map.Heights;
            var bounds = new BoundsFile
            {
                minX = map.MinX,
                minZ = map.MinZ,
                sizeX = map.SizeX,
                sizeZ = map.SizeZ,
                topY = topY,
                width = map.Width,
                height = map.Height,
                version = FormatVersion,
            };
            Task.Run(() =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Directory);
                    byte[] png = Png.Encode(pixels, bounds.width, bounds.height);
                    var raw = new byte[heights.Length * sizeof(float)];
                    Buffer.BlockCopy(heights, 0, raw, 0, raw.Length);
                    File.WriteAllBytes(Path.Combine(Directory, key + ".png"), png);
                    File.WriteAllBytes(Path.Combine(Directory, key + ".hgt"), raw);
                    File.WriteAllText(Path.Combine(Directory, key + ".json"), JsonSerializer.Serialize(bounds, Json));
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not save the map: " + ex.Message);
                }
            });
        }

        /// <summary>Removes saved maps of this location from older format versions.</summary>
        private static void DeleteOutdated(string location)
        {
            string current = $"_v{FormatVersion}.";
            foreach (var file in System.IO.Directory.GetFiles(Directory, location + "_*"))
            {
                if (Path.GetFileName(file).Contains(current)) continue;
                try { File.Delete(file); } catch { /* in use or read-only: harmless */ }
            }
        }
    }
}
