using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>One square of building walls at one floor height, ready to lay over the map.</summary>
    internal sealed class WallTile
    {
        public int TileX, TileZ, Level;
        public float MinX, MinZ;
        public Texture2D Texture;
        public bool Ready, Failed;
        public float Progress;

        public void Destroy()
        {
            if (Texture != null) UnityEngine.Object.Destroy(Texture);
            Texture = null;
        }
    }

    /// <summary>
    /// Floor plans that show only walls, like an evacuation plan. For each 0.25 m spot under a roof it asks the
    /// game's physics whether something solid stands there at hip height and at head height; only things that are
    /// solid at both (walls, not tables or crates) are drawn, and doors (not on the wall layers) are left open.
    /// Physics checks have to run on the game thread, so they are spread over frames within a small budget; sorting
    /// and colouring run on a worker thread. Results are saved in BepInEx/cache/FieldTablet/interiors, separately
    /// from the saved surface maps, so each spot is only worked out once.
    /// </summary>
    internal static class WallPlan
    {
        public const float TileSize = 48f;
        public const int Pixels = 192;          // 0.25 m per pixel
        public const float LevelStep = 0.5f;    // floor heights are snapped to this
        private const int CellPixels = 8;       // 2 m cells: one quick check skips empty rooms
        private const float BudgetMs = 2f;
        private const float LowCheck = 1.1f, HighCheck = 1.9f; // above the floor: hip and head height
        private const float RoofClearance = 2.2f;              // map surface this far above the floor = a roof over you
        private const int FileVersion = 1;

        private const byte Empty = 0, FloorFill = 1, WallLine = 2;
        private const byte FlagRoof = 1, FlagNear = 2, FlagSolid = 4, FlagRejected = 8;

        private static readonly Color32 FloorColor = new Color32(232, 228, 216, 232);
        private static readonly Color32 WallColor = new Color32(30, 32, 36, 255);
        private static readonly Color32 Clear = new Color32(30, 32, 36, 0); // wall colour so filtered edges darken, not whiten

        private static string Folder(string location) => Path.Combine(BepInEx.Paths.CachePath, "FieldTablet", "interiors", location);

        private static string FileOf(string location, WallTile tile) =>
            Path.Combine(Folder(location), $"{tile.TileX}_{tile.TileZ}_{tile.Level}_w{FileVersion}.bin");

        /// <summary>Loads the saved tile, or works it out and saves it. <paramref name="paused"/> holds the work (tablet closed).</summary>
        public static IEnumerator LoadOrBuild(WallTile tile, MapData surface, string location, Func<bool> paused)
        {
            byte[] classes = null;
            Color32[] pixels = null;
            if (Settings.CacheMaps.Value)
            {
                var read = Task.Run(() =>
                {
                    try
                    {
                        string path = FileOf(location, tile);
                        if (!File.Exists(path)) return;
                        var data = Unzip(File.ReadAllBytes(path));
                        if (data.Length != Pixels * Pixels) return;
                        classes = data;
                        pixels = Shade(data);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning("Saved building walls could not be read, working them out again: " + ex.Message);
                        classes = null;
                        pixels = null;
                    }
                });
                while (!read.IsCompleted) yield return null;
            }

            if (pixels == null)
            {
                var flags = new byte[Pixels * Pixels];
                var probe = Probe(tile, surface, flags, paused);
                while (probe.MoveNext()) yield return probe.Current;

                Exception error = null;
                var sort = Task.Run(() =>
                {
                    try
                    {
                        classes = Classify(flags);
                        pixels = Shade(classes);
                    }
                    catch (Exception ex) { error = ex; }
                });
                while (!sort.IsCompleted) yield return null;
                if (error != null) throw error;

                if (Settings.CacheMaps.Value) Save(location, tile, classes);
            }

            tile.Texture = MapShader.Upload(Pixels, Pixels, pixels);
            tile.Texture.name = "FieldTabletWalls";
            tile.Progress = 1f;
            tile.Ready = true;
        }

        private static IEnumerator Probe(WallTile tile, MapData surface, byte[] flags, Func<bool> paused)
        {
            const int n = Pixels;
            const float step = TileSize / n;
            float floorY = tile.Level * LevelStep;
            MarkRoofs(tile, surface, floorY, flags);

            int mask = MapBuilder.GroundRayMask();
            var pixelHalf = new Vector3(step / 2f, 0.12f, step / 2f);
            var cellHalf = new Vector3(CellPixels * step / 2f, 0.12f, CellPixels * step / 2f);
            const int cells = n / CellPixels;
            var watch = new Stopwatch();
            int checks = 0;

            int c = 0;
            while (c < cells * cells)
            {
                if (paused())
                {
                    yield return null;
                    continue;
                }
                watch.Restart();
                while (c < cells * cells && watch.Elapsed.TotalMilliseconds < BudgetMs)
                {
                    int x0 = c % cells * CellPixels, z0 = c / cells * CellPixels;
                    c++;

                    int roofAt = -1;
                    bool near = false;
                    for (int dz = 0; dz < CellPixels; dz++)
                    {
                        for (int dx = 0; dx < CellPixels; dx++)
                        {
                            int i = (z0 + dz) * n + x0 + dx;
                            if ((flags[i] & FlagNear) != 0) near = true;
                            if (roofAt < 0 && (flags[i] & FlagRoof) != 0) roofAt = i;
                        }
                    }
                    if (!near) continue;

                    // The map surface is above you here, but is it a roof or a tree? One ray up tells.
                    if (roofAt >= 0 && !IsRoof(new Vector3(tile.MinX + (roofAt % n + 0.5f) * step, floorY + 1f, tile.MinZ + (roofAt / n + 0.5f) * step), mask))
                    {
                        Reject(flags, x0, z0);
                        continue;
                    }

                    var cellCenter = new Vector3(tile.MinX + (x0 + CellPixels / 2f) * step, floorY + LowCheck, tile.MinZ + (z0 + CellPixels / 2f) * step);
                    checks++;
                    if (!Physics.CheckBox(cellCenter, cellHalf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) continue;

                    for (int dz = 0; dz < CellPixels; dz++)
                    {
                        for (int dx = 0; dx < CellPixels; dx++)
                        {
                            int i = (z0 + dz) * n + x0 + dx;
                            if ((flags[i] & FlagNear) == 0) continue;
                            var low = new Vector3(tile.MinX + (x0 + dx + 0.5f) * step, floorY + LowCheck, tile.MinZ + (z0 + dz + 0.5f) * step);
                            checks++;
                            if (!Physics.CheckBox(low, pixelHalf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) continue;
                            checks++;
                            var high = new Vector3(low.x, floorY + HighCheck, low.z);
                            if (Physics.CheckBox(high, pixelHalf, Quaternion.identity, mask, QueryTriggerInteraction.Ignore)) flags[i] |= FlagSolid;
                        }
                    }
                }
                tile.Progress = (float)c / (cells * cells) * 0.95f;
                yield return null;
            }
            Plugin.Log.LogInfo($"Building walls worked out for one area ({checks} checks).");
        }

        /// <summary>Marks pixels where the saved map's surface is well above this floor (roofed), and a 1 m band around them.</summary>
        private static void MarkRoofs(WallTile tile, MapData surface, float floorY, byte[] flags)
        {
            const int n = Pixels;
            const float step = TileSize / n;
            var heights = surface.Heights;
            if (heights == null) return;
            for (int z = 0; z < n; z++)
            {
                int sy = (int)((tile.MinZ + (z + 0.5f) * step - surface.MinZ) / surface.SizeZ * surface.Height);
                if (sy < 0 || sy >= surface.Height) continue;
                for (int x = 0; x < n; x++)
                {
                    int sx = (int)((tile.MinX + (x + 0.5f) * step - surface.MinX) / surface.SizeX * surface.Width);
                    if (sx < 0 || sx >= surface.Width) continue;
                    float h = heights[sy * surface.Width + sx];
                    if (!float.IsNaN(h) && h > floorY + RoofClearance) flags[z * n + x] = FlagRoof;
                }
            }

            // Outer walls can stand just outside the roof line seen from above.
            const int band = 4;
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    if ((flags[z * n + x] & FlagRoof) == 0) continue;
                    for (int dz = -band; dz <= band; dz++)
                    {
                        int zz = z + dz;
                        if (zz < 0 || zz >= n) continue;
                        for (int dx = -band; dx <= band; dx++)
                        {
                            int xx = x + dx;
                            if (xx >= 0 && xx < n) flags[zz * n + xx] |= FlagNear;
                        }
                    }
                }
            }
        }

        internal static bool IsRoof(Vector3 from, int mask)
        {
            bool backfaces = Physics.queriesHitBackfaces;
            RaycastHit hit;
            bool hitSomething;
            try
            {
                // Many roofs are one-sided meshes facing up; let this one ray see them from below.
                Physics.queriesHitBackfaces = true;
                hitSomething = Physics.Raycast(from, Vector3.up, out hit, 80f, mask, QueryTriggerInteraction.Ignore);
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
            }
            if (!hitSomething || hit.collider == null || hit.collider is TerrainCollider) return false;
            return !Surface.IsVegetation(SurfaceProbe.NameChain(hit.collider));
        }

        private static void Reject(byte[] flags, int x0, int z0)
        {
            for (int dz = 0; dz < CellPixels; dz++)
            {
                for (int dx = 0; dx < CellPixels; dx++) flags[(z0 + dz) * Pixels + x0 + dx] |= FlagRejected;
            }
        }

        /// <summary>
        /// Turns probe results into floor and wall pixels. Solid areas thicker than ~1.75 m both ways (rock, a hill,
        /// a building whose floor is lower than yours) keep only their outline, so they don't become black blobs.
        /// </summary>
        private static byte[] Classify(byte[] flags)
        {
            const int n = Pixels;
            const int thick = 7;
            var solid = new bool[n * n];
            for (int i = 0; i < solid.Length; i++) solid[i] = (flags[i] & FlagSolid) != 0 && (flags[i] & FlagRejected) == 0;

            var runX = new int[n * n];
            var runZ = new int[n * n];
            for (int z = 0; z < n; z++)
            {
                int x = 0;
                while (x < n)
                {
                    if (!solid[z * n + x]) { x++; continue; }
                    int start = x;
                    while (x < n && solid[z * n + x]) x++;
                    for (int k = start; k < x; k++) runX[z * n + k] = x - start;
                }
            }
            for (int x = 0; x < n; x++)
            {
                int z = 0;
                while (z < n)
                {
                    if (!solid[z * n + x]) { z++; continue; }
                    int start = z;
                    while (z < n && solid[z * n + x]) z++;
                    for (int k = start; k < z; k++) runZ[k * n + x] = z - start;
                }
            }

            var wall = new bool[n * n];
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    if (!solid[i]) continue;
                    wall[i] = runX[i] < thick || runZ[i] < thick || HasOpenNeighbour(solid, x, z);
                }
            }

            var classes = new byte[n * n];
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    // Walls two pixels wide (0.5 m) so thin walls still read when zoomed out.
                    bool isWall = wall[i] || (x > 0 && wall[i - 1]) || (z > 0 && wall[i - n]);
                    if (isWall) classes[i] = WallLine;
                    else if ((flags[i] & FlagRoof) != 0 && (flags[i] & FlagRejected) == 0) classes[i] = FloorFill;
                    else classes[i] = Empty;
                }
            }
            return classes;
        }

        private static bool HasOpenNeighbour(bool[] solid, int x, int z)
        {
            const int n = Pixels;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx, zz = z + dz;
                    if (xx < 0 || zz < 0 || xx >= n || zz >= n) continue;
                    if (!solid[zz * n + xx]) return true;
                }
            }
            return false;
        }

        private static Color32[] Shade(byte[] classes)
        {
            var pixels = new Color32[classes.Length];
            for (int i = 0; i < classes.Length; i++)
            {
                pixels[i] = classes[i] == WallLine ? WallColor : classes[i] == FloorFill ? FloorColor : Clear;
            }
            return pixels;
        }

        private static void Save(string location, WallTile tile, byte[] classes)
        {
            string path = FileOf(location, tile);
            Task.Run(() =>
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var file = File.Create(path))
                    using (var zip = new GZipStream(file, CompressionMode.Compress))
                    {
                        zip.Write(classes, 0, classes.Length);
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning("Could not save building walls: " + ex.Message);
                }
            });
        }

        private static byte[] Unzip(byte[] data)
        {
            using (var input = new MemoryStream(data))
            using (var zip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                zip.CopyTo(output);
                return output.ToArray();
            }
        }
    }
}
