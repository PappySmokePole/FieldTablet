using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>A colour in plain C#: Unity's own Color operators can't be used on a worker thread in the 5.0 game.</summary>
    internal readonly struct Rgb
    {
        public readonly float R, G, B;

        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }

        public static Rgb operator *(Rgb c, float k) => new Rgb(c.R * k, c.G * k, c.B * k);

        public static Rgb Lerp(Rgb a, Rgb b, float t) => new Rgb(Mathf.Lerp(a.R, b.R, t), Mathf.Lerp(a.G, b.G, t), Mathf.Lerp(a.B, b.B, t));

        public static implicit operator Rgb(Color32 c) => new Rgb(c.r / 255f, c.g / 255f, c.b / 255f);

        public static implicit operator Color32(Rgb c) => new Color32 { r = ToByte(c.R), g = ToByte(c.G), b = ToByte(c.B), a = 255 };

        private static byte ToByte(float v) => (byte)(Mathf.Clamp01(v) * 255f + 0.5f);
    }

    /// <summary>Turns heights + surface classes into map colours: hill shading, contour lines, building outlines, tree canopies.</summary>
    internal static class MapShader
    {
        public static readonly Vector3 LightDirection = new Vector3(-0.45f, 0.75f, 0.5f).normalized;

        private static readonly Rgb Background = new Rgb(0.055f, 0.075f, 0.075f);
        private static readonly Rgb Canopy = new Rgb(0.18f, 0.33f, 0.19f);
        private static readonly Rgb Ink = new Rgb(0.08f, 0.09f, 0.09f);

        // Indexed by Surface class.
        private static readonly Rgb[] Palette =
        {
            new Rgb(0.055f, 0.075f, 0.075f), // None
            new Rgb(0.42f, 0.52f, 0.34f),    // Grass
            new Rgb(0.60f, 0.52f, 0.38f),    // Dirt
            new Rgb(0.33f, 0.33f, 0.35f),    // Road
            new Rgb(0.62f, 0.62f, 0.60f),    // Paved
            new Rgb(0.56f, 0.54f, 0.52f),    // Rock
            new Rgb(0.80f, 0.76f, 0.68f),    // Structure
            new Rgb(0.22f, 0.42f, 0.58f),    // Water
            new Rgb(0.90f, 0.92f, 0.94f),    // Snow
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

                    if (steepest > edgeStep) color = Rgb.Lerp(color, Ink, 0.8f);
                    else if (surfaceEdge && (surface == Surface.Road || surface == Surface.Water || surface == Surface.Paved)) color = Rgb.Lerp(color, Ink, 0.35f);
                    else if (Surface.IsGround(surface) && crossesMajor) color *= 0.78f;
                    else if (Surface.IsGround(surface) && crossesMinor) color *= 0.9f;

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
                        var blended = Rgb.Lerp(pixels[i], Canopy * litSide, cover);
                        pixels[i] = blended;
                    }
                }
            }
        }

        /// <summary>Makes the GPU texture. <paramref name="turn"/> quarter turns are baked in (only Factory and Labs need it).</summary>
        public static Texture2D Upload(int w, int h, Color32[] pixels, int turn = 0)
        {
            if ((turn & 1) == 1)
            {
                pixels = TurnPixels(w, h, pixels, turn);
                (w, h) = (h, w);
            }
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

        /// <summary>A copy of the pixels turned by a quarter turn (1 or 3), the same way the map view turns.</summary>
        public static Color32[] TurnPixels(int w, int h, Color32[] pixels, int turn)
        {
            var turned = new Color32[pixels.Length];
            int outW = h;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i, j;
                    if ((turn & 3) == 1) { i = h - 1 - y; j = x; }
                    else { i = y; j = w - 1 - x; }
                    turned[j * outW + i] = pixels[row + x];
                }
            }
            return turned;
        }
    }
}
