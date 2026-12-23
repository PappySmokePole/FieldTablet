using System;
using System.Collections;
using System.Collections.Generic;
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
        private const int RoofPixels = 4;       // roofs are checked per 1 m spot
        private const float BudgetMs = 2f;
        private const float LowCheck = 1.1f, HighCheck = 1.9f; // above the floor: hip and head height
        private const float RoofClearance = 2.2f;              // map surface this far above the floor = a roof over you
        private const int FileVersion = 2;

        private const byte Empty = 0, FloorFill = 1, WallLine = 2;
        private const byte FlagRoof = 1, FlagNear = 2, FlagSolid = 4;

        private static readonly Color32 FloorColor = new Color32 { r = 232, g = 228, b = 216, a = 232 };
        private static readonly Color32 WallColor = new Color32 { r = 30, g = 32, b = 36, a = 255 };
        private static readonly Color32 Clear = new Color32 { r = 30, g = 32, b = 36, a = 0 }; // wall colour so filtered edges darken, not whiten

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
                        DeleteOutdated(location);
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
            const int roofCells = n / RoofPixels;
            float floorY = tile.Level * LevelStep;
            var candidates = RoofCandidates(tile, surface, floorY);

            int mask = MapBuilder.GroundRayMask();
            var watch = new Stopwatch();
            int checks = 0;

            // 1. Which 1 m spots really are indoors at this floor: a building roof above (not a tree, a car or a hill)
            //    and a floor under you at this height (not underground, not the hall one floor down).
            int r = 0;
            while (r < candidates.Length)
            {
                if (paused())
                {
                    yield return null;
                    continue;
                }
                watch.Restart();
                while (r < candidates.Length && watch.Elapsed.TotalMilliseconds < BudgetMs)
                {
                    int cell = r++;
                    if (!candidates[cell]) continue;
                    int x0 = cell % roofCells * RoofPixels, z0 = cell / roofCells * RoofPixels;
                    var at = new Vector3(tile.MinX + (x0 + RoofPixels / 2f) * step, floorY + 1f, tile.MinZ + (z0 + RoofPixels / 2f) * step);
                    checks += 2;
                    if (!IsRoof(at, mask) || !HasFloor(at, mask)) continue;
                    for (int dz = 0; dz < RoofPixels; dz++)
                    {
                        for (int dx = 0; dx < RoofPixels; dx++) flags[(z0 + dz) * n + x0 + dx] = FlagRoof;
                    }
                }
                tile.Progress = (float)r / candidates.Length * 0.25f;
                yield return null;
            }
            MarkNear(flags);

            // 2. Walls: solid at hip height and at head height.
            var pixelHalf = new Vector3(step / 2f, 0.12f, step / 2f);
            var cellHalf = new Vector3(CellPixels * step / 2f, 0.12f, CellPixels * step / 2f);
            const int cells = n / CellPixels;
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

                    bool near = false;
                    for (int dz = 0; dz < CellPixels && !near; dz++)
                    {
                        for (int dx = 0; dx < CellPixels; dx++)
                        {
                            if ((flags[(z0 + dz) * n + x0 + dx] & FlagNear) != 0)
                            {
                                near = true;
                                break;
                            }
                        }
                    }
                    if (!near) continue;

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
                tile.Progress = 0.25f + (float)c / (cells * cells) * 0.7f;
                yield return null;
            }
            Plugin.Log.LogInfo($"Building walls worked out for one area ({checks} checks).");
        }

        /// <summary>
        /// Quick first pass from the saved map, no physics: 1 m spots where the map surface is well above this floor
        /// and the ground (terrain) is below it. Rules out open ground, roads, cars and hillsides.
        /// </summary>
        private static bool[] RoofCandidates(WallTile tile, MapData surface, float floorY)
        {
            const int cells = Pixels / RoofPixels;
            const float size = TileSize / cells;
            var result = new bool[cells * cells];
            var heights = surface.Heights;
            if (heights == null) return result;
            var terrains = Terrain.activeTerrains;
            for (int z = 0; z < cells; z++)
            {
                float wz = tile.MinZ + (z + 0.5f) * size;
                int sy = (int)((wz - surface.MinZ) / surface.SizeZ * surface.Height);
                if (sy < 0 || sy >= surface.Height) continue;
                for (int x = 0; x < cells; x++)
                {
                    float wx = tile.MinX + (x + 0.5f) * size;
                    int sx = (int)((wx - surface.MinX) / surface.SizeX * surface.Width);
                    if (sx < 0 || sx >= surface.Width) continue;
                    float h = heights[sy * surface.Width + sx];
                    if (float.IsNaN(h) || h < floorY + RoofClearance || h > floorY + 80f) continue;
                    float ground = TerrainY(terrains, wx, wz);
                    if (!float.IsNaN(ground) && (ground > floorY + 0.8f || h - ground < RoofClearance)) continue;
                    result[z * cells + x] = true;
                }
            }
            return result;
        }

        private static float TerrainY(Terrain[] terrains, float x, float z)
        {
            if (terrains == null) return float.NaN;
            foreach (var terrain in terrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                var origin = terrain.transform.position;
                var size = terrain.terrainData.size;
                if (x < origin.x || z < origin.z || x > origin.x + size.x || z > origin.z + size.z) continue;
                return origin.y + terrain.SampleHeight(new Vector3(x, 0f, z));
            }
            return float.NaN;
        }

        /// <summary>Something to stand on at this floor's height (from about 1 m above it down to 0.6 m below).</summary>
        private static bool HasFloor(Vector3 from, int mask) =>
            Physics.Raycast(from, Vector3.down, 1.6f, mask, QueryTriggerInteraction.Ignore);

        /// <summary>Walls are looked for under roofs and half a metre past them (outer walls under the eaves line).</summary>
        private static void MarkNear(byte[] flags)
        {
            const int n = Pixels;
            const int band = 2;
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
            if (!hitSomething || hit.collider == null || hit.collider.TryCast<TerrainCollider>() != null) return false;
            return !Surface.IsVegetation(SurfaceProbe.NameChain(hit.collider));
        }

        /// <summary>
        /// Turns probe results into floor and wall pixels. Solid areas thicker than ~1.75 m both ways (a rock, a
        /// hill) keep only their outline, and small loose bits (lockers, shelves, debris under 2 m) are dropped,
        /// so what's left reads as walls.
        /// </summary>
        private static byte[] Classify(byte[] flags)
        {
            const int n = Pixels;
            const int thick = 7;
            var solid = new bool[n * n];
            for (int i = 0; i < solid.Length; i++) solid[i] = (flags[i] & FlagSolid) != 0;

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
            DropSmallPieces(wall);

            var classes = new byte[n * n];
            for (int z = 0; z < n; z++)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    // Walls two pixels wide (0.5 m) so thin walls still read when zoomed out.
                    bool isWall = wall[i] || (x > 0 && wall[i - 1]) || (z > 0 && wall[i - n]);
                    if (isWall) classes[i] = WallLine;
                    else if ((flags[i] & FlagRoof) != 0) classes[i] = FloorFill;
                    else classes[i] = Empty;
                }
            }
            return classes;
        }

        /// <summary>Removes connected wall pieces that fit in a 2 m box, unless they run off the tile edge.</summary>
        private static void DropSmallPieces(bool[] wall)
        {
            const int n = Pixels;
            const int minExtent = 8;
            var seen = new bool[n * n];
            var stack = new Stack<int>();
            var piece = new List<int>();
            for (int start = 0; start < wall.Length; start++)
            {
                if (!wall[start] || seen[start]) continue;
                piece.Clear();
                seen[start] = true;
                stack.Push(start);
                int minX = n, maxX = -1, minZ = n, maxZ = -1;
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    piece.Add(i);
                    int x = i % n, z = i / n;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (z < minZ) minZ = z;
                    if (z > maxZ) maxZ = z;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, zz = z + dz;
                            if (xx < 0 || zz < 0 || xx >= n || zz >= n) continue;
                            int j = zz * n + xx;
                            if (!wall[j] || seen[j]) continue;
                            seen[j] = true;
                            stack.Push(j);
                        }
                    }
                }
                bool atEdge = minX == 0 || minZ == 0 || maxX == n - 1 || maxZ == n - 1;
                if (atEdge || maxX - minX + 1 >= minExtent || maxZ - minZ + 1 >= minExtent) continue;
                foreach (int i in piece) wall[i] = false;
            }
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

        private static readonly HashSet<string> Tidied = new HashSet<string>();

        /// <summary>Removes this map's wall files from older versions of this feature (only in the interiors folder).</summary>
        private static void DeleteOutdated(string location)
        {
            lock (Tidied)
            {
                if (!Tidied.Add(location)) return;
            }
            string folder = Folder(location);
            if (!Directory.Exists(folder)) return;
            string current = $"_w{FileVersion}.bin";
            foreach (var file in Directory.GetFiles(folder, "*.bin"))
            {
                if (file.EndsWith(current, StringComparison.Ordinal)) continue;
                try { File.Delete(file); } catch { /* in use: harmless */ }
            }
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
