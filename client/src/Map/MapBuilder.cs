using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Draws a top-down map by casting a ray straight down for every pixel. Raycasts must run on the game thread,
    /// so they are spread over frames within a small time budget; colouring then runs on a worker thread and only
    /// the final texture upload happens on the game thread. Surface maps are saved to disk (see <see cref="MapCache"/>),
    /// so this only runs the first time you play a map.
    /// </summary>
    internal static class MapBuilder
    {
        private const int RaysPerCheck = 64; // rays between stopwatch checks

        /// <param name="map">Size and area to draw; filled in as it goes. <see cref="MapData.Ready"/> when done.</param>
        /// <param name="topY">Height the downward rays start from (above the highest roof).</param>
        /// <param name="cacheLocation">Map id to save under, or null to not save (floor maps).</param>
        /// <param name="cacheResolution">Map detail setting the saved map was made with.</param>
        public static IEnumerator Build(MapData map, float topY, string cacheLocation, int cacheResolution)
        {
            int w = map.Width, h = map.Height, total = w * h;
            var heights = new float[total];
            var light = new byte[total];
            var surfaces = new byte[total];

            int mask = GroundRayMask();
            int waterLayer = LayerMask.NameToLayer("Water");
            int waterMask = waterLayer >= 0 ? 1 << waterLayer : 0;
            float startY = map.Ceiling ?? topY;
            float maxDistance = map.Depth ?? (map.Ceiling.HasValue ? 80f : topY + 400f);
            float stepX = map.SizeX / w, stepZ = map.SizeZ / h;
            var sun = MapShader.LightDirection;
            var probe = new SurfaceProbe { CollectCanopies = !map.Ceiling.HasValue };
            var watch = new Stopwatch();
            bool[] covered = map.Cover != null ? CoveredPixels(map, startY) : null;
            var wallBox = new Vector3(stepX * 0.5f, 0.05f, stepZ * 0.5f);

            int i = 0;
            while (i < total)
            {
                watch.Restart();
                float budgetMs = Mathf.Max(0.5f, Mathf.Min(Settings.MapBuildMsPerFrame.Value, map.BudgetCapMs));
                while (i < total && watch.Elapsed.TotalMilliseconds < budgetMs)
                {
                    int end = Mathf.Min(total, i + RaysPerCheck);
                    for (; i < end; i++)
                    {
                        var origin = new Vector3(map.MinX + (i % w + 0.5f) * stepX, startY, map.MinZ + (i / w + 0.5f) * stepZ);
                        if (covered != null)
                        {
                            if (!covered[i])
                            {
                                heights[i] = float.NaN; // outdoors: the normal map shows here
                                continue;
                            }
                            if (Physics.CheckBox(origin, wallBox, Quaternion.identity, mask, QueryTriggerInteraction.Ignore))
                            {
                                heights[i] = startY; // a wall (or a tall rack) passes through this height
                                light[i] = 200;
                                surfaces[i] = MapShader.PlanWall;
                                continue;
                            }
                        }
                        if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, maxDistance, mask, QueryTriggerInteraction.Ignore))
                        {
                            heights[i] = float.NaN;
                            continue;
                        }

                        heights[i] = hit.point.y;
                        light[i] = (byte)(Mathf.Clamp01(Vector3.Dot(hit.normal, sun)) * 255f);
                        byte surface = probe.Classify(hit);

                        // Water volumes are triggers above the river bed: show the water, not the bottom.
                        if (waterMask != 0 && IsWaterCandidate(surface)
                            && Physics.Raycast(origin, Vector3.down, out RaycastHit water, hit.distance + 0.05f, waterMask, QueryTriggerInteraction.Collide)
                            && water.point.y > hit.point.y + 0.15f)
                        {
                            surface = Surface.Water;
                            heights[i] = water.point.y;
                            light[i] = 200;
                        }
                        surfaces[i] = surface;
                    }
                }
                map.Progress = (float)i / total * 0.95f;
                yield return null;
            }

            var canopies = new List<Vector3>();
            if (!map.Ceiling.HasValue)
            {
                probe.AddTerrainTrees();
                foreach (var tree in probe.Canopies)
                {
                    // Convert to pixel space; y carries the radius.
                    float px = (tree.x - map.MinX) / stepX - 0.5f;
                    float pz = (tree.z - map.MinZ) / stepZ - 0.5f;
                    if (px < -10f || pz < -10f || px > w + 10 || pz > h + 10) continue;
                    canopies.Add(new Vector3(px, tree.y / Mathf.Max(stepX, stepZ), pz));
                }
            }

            Color32[] pixels = null;
            Exception shadeError = null;
            bool transparent = map.Transparent;
            bool plan = map.Cover != null;
            float planTop = startY;
            var shading = Task.Run(() =>
            {
                try
                {
                    pixels = plan
                        ? MapShader.ShadePlan(w, h, heights, surfaces, planTop)
                        : MapShader.Shade(w, h, map.SizeX, map.SizeZ, heights, light, surfaces, canopies);
                    if (transparent)
                    {
                        for (int p = 0; p < pixels.Length; p++) if (float.IsNaN(heights[p])) pixels[p] = default;
                    }
                }
                catch (Exception ex) { shadeError = ex; }
            });
            while (!shading.IsCompleted) yield return null;

            if (shadeError != null || pixels == null)
            {
                map.Failed = true;
                Plugin.Log.LogError("Could not draw the map: " + (shadeError?.ToString() ?? "no pixels"));
                yield break;
            }

            var upload = Stopwatch.StartNew();
            map.Texture = MapShader.Upload(w, h, pixels);
            map.Heights = heights;
            map.Progress = 1f;
            map.Ready = true;
            Plugin.Log.LogInfo($"Map drawn ({w}x{h}, {canopies.Count} trees; texture upload {upload.ElapsedMilliseconds} ms).");

            var onDrawn = map.OnDrawn;
            map.OnDrawn = null;
            onDrawn?.Invoke(pixels);

            if (cacheLocation != null && !map.Ceiling.HasValue)
            {
                MapCache.SaveInBackground(cacheLocation, cacheResolution, map, pixels, topY);
            }
        }

        /// <summary>Pixels whose normal-map height is above the start height: under a roof at this height.</summary>
        private static bool[] CoveredPixels(MapData map, float startY)
        {
            var cover = map.Cover;
            var covered = new bool[map.Width * map.Height];
            if (cover.Heights == null || cover.Width <= 0 || cover.Height <= 0) return covered;
            float stepX = map.SizeX / map.Width, stepZ = map.SizeZ / map.Height;
            for (int i = 0; i < covered.Length; i++)
            {
                float x = map.MinX + (i % map.Width + 0.5f) * stepX;
                float z = map.MinZ + (i / map.Width + 0.5f) * stepZ;
                int cx = (int)((x - cover.MinX) / cover.SizeX * cover.Width);
                int cz = (int)((z - cover.MinZ) / cover.SizeZ * cover.Height);
                if (cx < 0 || cz < 0 || cx >= cover.Width || cz >= cover.Height) continue;
                float top = cover.Heights[cz * cover.Width + cx];
                covered[i] = !float.IsNaN(top) && top > startY + 0.3f;
            }
            return covered;
        }

        private static bool IsWaterCandidate(byte s) =>
            s == Surface.Grass || s == Surface.Dirt || s == Surface.Rock || s == Surface.Water;

        /// <summary>Layers that count as ground or walls for the map (not foliage triggers, players, etc.).</summary>
        internal static int GroundRayMask()
        {
            int mask = 0;
            foreach (var name in new[] { "HighPolyCollider", "LowPolyCollider", "Terrain", "TerrainLowPoly" })
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0) mask |= 1 << layer;
            }
            return mask != 0 ? mask : ~(1 << 2); // everything except Ignore Raycast
        }
    }
}
