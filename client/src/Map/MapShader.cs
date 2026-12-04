using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>Turns heights + surface classes into map colours: hill shading, contour lines, building outlines, tree canopies.</summary>
    internal static class MapShader
    {
        public static readonly Vector3 LightDirection = new Vector3(-0.45f, 0.75f, 0.5f).normalized;

        private static readonly Color Background = new Color(0.055f, 0.075f, 0.075f, 1f);
        private static readonly Color Canopy = new Color(0.18f, 0.33f, 0.19f);
        private static readonly Color Ink = new Color(0.08f, 0.09f, 0.09f);

        // Indexed by Surface class.
        private static readonly Color[] Palette =
        {
            new Color(0.055f, 0.075f, 0.075f), // None
            new Color(0.42f, 0.52f, 0.34f),    // Grass
            new Color(0.60f, 0.52f, 0.38f),    // Dirt
            new Color(0.33f, 0.33f, 0.35f),    // Road
            new Color(0.62f, 0.62f, 0.60f),    // Paved
            new Color(0.56f, 0.54f, 0.52f),    // Rock
            new Color(0.80f, 0.76f, 0.68f),    // Structure
            new Color(0.22f, 0.42f, 0.58f),    // Water
            new Color(0.90f, 0.92f, 0.94f),    // Snow
        };

        /// <summary>Runs on a worker thread: only plain arrays, no Unity objects.</summary>
        public static Color32[] Shade(int w, int h, float sizeX, float sizeZ, float[] heights, byte[] light, byte[] surfaces, List<Vector3> canopies)
        {
            HeightRange(heights, out float low, out float high);
            float metersPerPixel = Mathf.Max(sizeX / w, sizeZ / h);
            float edgeStep = Mathf.Max(1.4f, metersPerPixel * 1.2f); // height jump that counts as a wall edge
            float minorContour = metersPerPixel <= 1.5f ? 5f : 10f;
            const float majorContour = 25f;

            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float height = heights[i];
                    if (float.IsNaN(height))
                    {
                        pixels[i] = Background;
                        continue;
                    }

                    byte surface = surfaces[i];
                    var color = Palette[surface == 0 || surface >= Palette.Length ? Surface.Grass : surface];
                    color *= 0.86f + 0.24f * Mathf.Clamp01((height - low) / (high - low)); // higher = lighter
                    color *= 0.66f + 0.40f * (light[i] / 255f);                            // hill shading

                    float steepest = 0f;
                    bool crossesMinor = false, crossesMajor = false, surfaceEdge = false;
                    for (int n = 0; n < 4; n++)
                    {
                        int nx = x + (n == 0 ? 1 : n == 1 ? -1 : 0);
                        int ny = y + (n == 2 ? 1 : n == 3 ? -1 : 0);
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        int ni = ny * w + nx;
                        float neighbour = heights[ni];
                        if (float.IsNaN(neighbour))
                        {
                            steepest = 99f;
                            continue;
                        }
                        steepest = Mathf.Max(steepest, Mathf.Abs(neighbour - height));
                        crossesMinor |= Mathf.FloorToInt(neighbour / minorContour) != Mathf.FloorToInt(height / minorContour);
                        crossesMajor |= Mathf.FloorToInt(neighbour / majorContour) != Mathf.FloorToInt(height / majorContour);
                        byte other = surfaces[ni];
                        surfaceEdge |= other != surface && (!Surface.IsGround(other) || !Surface.IsGround(surface));
                    }

                    if (steepest > edgeStep) color = Color.Lerp(color, Ink, 0.8f);
                    else if (surfaceEdge && (surface == Surface.Road || surface == Surface.Water || surface == Surface.Paved)) color = Color.Lerp(color, Ink, 0.35f);
                    else if (Surface.IsGround(surface) && crossesMajor) color *= 0.78f;
                    else if (Surface.IsGround(surface) && crossesMinor) color *= 0.9f;

                    color.a = 1f;
                    pixels[i] = color;
                }
            }

            if (canopies != null) PaintCanopies(w, h, heights, surfaces, canopies, pixels);
            return pixels;
        }

        /// <summary>Robust height range (ignores the lowest and highest 2%).</summary>
        private static void HeightRange(float[] heights, out float low, out float high)
        {
            var sample = new List<float>(heights.Length / 16 + 1);
            for (int i = 0; i < heights.Length; i += 16)
            {
                if (!float.IsNaN(heights[i])) sample.Add(heights[i]);
            }
            sample.Sort();
            low = sample.Count > 0 ? sample[(int)(sample.Count * 0.02f)] : 0f;
            high = sample.Count > 0 ? sample[(int)(sample.Count * 0.98f)] : 1f;
            if (high - low < 4f) high = low + 4f;
        }

        private static void PaintCanopies(int w, int h, float[] heights, byte[] surfaces, List<Vector3> canopies, Color32[] pixels)
        {
            foreach (var tree in canopies)
            {
                float radius = Mathf.Max(0.9f, tree.y);
                int x0 = Mathf.Max(0, (int)(tree.x - radius - 1f)), x1 = Mathf.Min(w - 1, (int)(tree.x + radius + 1f));
                int y0 = Mathf.Max(0, (int)(tree.z - radius - 1f)), y1 = Mathf.Min(h - 1, (int)(tree.z + radius + 1f));
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - tree.x, dy = y - tree.z;
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;
                        if (d > 1f) continue;
                        int i = y * w + x;
                        if (float.IsNaN(heights[i]) || surfaces[i] == Surface.Structure || surfaces[i] == Surface.Water) continue;

                        float cover = Mathf.Clamp01((1f - d) * 3f) * 0.85f;
                        float litSide = 1f + 0.18f * (-dx + dy) / radius;
                        var blended = Color.Lerp(pixels[i], Canopy * litSide, cover);
                        blended.a = 1f;
                        pixels[i] = blended;
                    }
                }
            }
        }

        // ---------- floor plans (inside buildings) ----------

        /// <summary>Marks a wall pixel in the surfaces array of a floor drawing.</summary>
        public const byte PlanWall = 250;

        private static readonly Color32 PlanFloor = new Color32(214, 209, 196, 255);
        private static readonly Color32 PlanRaised = new Color32(168, 164, 154, 255);  // furniture, racks, counters
        private static readonly Color32 PlanLower = new Color32(138, 134, 126, 255);   // stairs down, pits, lower rooms
        private static readonly Color32 PlanWallInk = new Color32(34, 37, 37, 255);

        private const byte KindNone = 0, KindFloor = 1, KindRaised = 2, KindLower = 3, KindWall = 4;

        /// <summary>
        /// Runs on a worker thread. A plain floor plan: one floor colour, dark walls, furniture and lower areas as flat
        /// blocks. No materials or lighting, so it reads cleanly. Single stray wall pixels are dropped and one-pixel
        /// gaps in walls are closed.
        /// </summary>
        public static Color32[] ShadePlan(int w, int h, float[] heights, byte[] surfaces, float top)
        {
            float floor = MostCommonHeight(heights, surfaces, top - 4f, top);
            var kind = new byte[w * h];
            for (int i = 0; i < kind.Length; i++)
            {
                if (surfaces[i] == PlanWall) kind[i] = KindWall;
                else if (float.IsNaN(heights[i])) kind[i] = KindNone;
                else if (heights[i] > floor + 0.35f) kind[i] = KindRaised;
                else if (heights[i] < floor - 0.35f) kind[i] = KindLower;
                else kind[i] = KindFloor;
            }

            var clean = (byte[])kind.Clone();
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    bool l = kind[i - 1] == KindWall, r = kind[i + 1] == KindWall, d = kind[i - w] == KindWall, u = kind[i + w] == KindWall;
                    if (kind[i] == KindWall && !l && !r && !d && !u) clean[i] = KindFloor;
                    else if (kind[i] != KindWall && kind[i] != KindNone && ((l && r) || (d && u))) clean[i] = KindWall;
                }
            }

            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++)
            {
                switch (clean[i])
                {
                    case KindFloor: pixels[i] = PlanFloor; break;
                    case KindRaised: pixels[i] = PlanRaised; break;
                    case KindLower: pixels[i] = PlanLower; break;
                    case KindWall: pixels[i] = PlanWallInk; break;
                    default: pixels[i] = default; break; // see-through: the normal map shows
                }
            }

            // A dark rim where the building meets the outdoors, so its outline reads even without a wall there.
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    if (clean[i] == KindNone || clean[i] == KindWall) continue;
                    if (clean[i - 1] == KindNone || clean[i + 1] == KindNone || clean[i - w] == KindNone || clean[i + w] == KindNone)
                    {
                        pixels[i] = PlanWallInk;
                    }
                }
            }
            return pixels;
        }

        /// <summary>The floor you're on: the height most of the drawing's ground is at (20 cm steps).</summary>
        private static float MostCommonHeight(float[] heights, byte[] surfaces, float low, float high)
        {
            const float bin = 0.2f;
            int bins = Mathf.Max(1, Mathf.CeilToInt((high - low) / bin));
            var counts = new int[bins];
            for (int i = 0; i < heights.Length; i++)
            {
                float v = heights[i];
                if (float.IsNaN(v) || surfaces[i] == PlanWall || v < low || v >= high) continue;
                counts[Mathf.Min(bins - 1, (int)((v - low) / bin))]++;
            }
            int best = 0;
            for (int b = 1; b < bins; b++) if (counts[b] > counts[best]) best = b;
            return low + (best + 0.5f) * bin;
        }

        public static Texture2D Upload(int w, int h, Color32[] pixels)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "FieldTabletMap",
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true); // frees the CPU copy
            return texture;
        }
    }
}
