using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Textures, styles and small drawing helpers for the tablet. Everything is generated in code once
    /// (during raid loading, see <see cref="Ensure"/>) so the mod ships without asset files.
    /// </summary>
    internal static class Gfx
    {
        public static Texture2D White, Circle, Ring, Arrow, Diamond, Square, Pin, Flag, Star, Triangle, Cross, Hexagon;
        private static Texture2D _bezel, _panel, _button, _buttonHover, _buttonOn, _field;

        public static GUIStyle Title, Label, Small, Tiny, Header, HeaderWrap, Wrap, DescWrap, ObjWrap, ObjDoneWrap;
        public static GUIStyle Centered, CenterSmall, RightTiny, MapLabel, Count, CountDone;
        public static GUIStyle Btn, BtnOn, Tab, TabOn, MenuItem, TextField, Box, BezelStyle;

        public static readonly Color Accent = new Color(0.36f, 0.86f, 0.70f);
        public static readonly Color Text = new Color(0.86f, 0.90f, 0.88f);
        public static readonly Color Muted = new Color(0.58f, 0.64f, 0.62f);
        public static readonly Color TaskColor = new Color(1.00f, 0.86f, 0.25f);
        public static readonly Color TaskDone = new Color(0.45f, 0.75f, 0.45f);
        public static readonly Color MeColor = new Color(0.30f, 0.85f, 1.00f);
        public static readonly Color WaypointColor = new Color(0.40f, 1.00f, 0.55f);
        public static readonly Color ExtractColor = new Color(0.55f, 0.95f, 0.55f);
        public static readonly Color ScavColor = new Color(1.00f, 0.85f, 0.55f);
        public static readonly Color PmcBotColor = new Color(1.00f, 0.50f, 0.10f);
        public static readonly Color RaiderColor = new Color(1.00f, 0.68f, 0.20f);
        public static readonly Color CultistColor = new Color(0.55f, 0.85f, 0.45f);
        public static readonly Color GoonColor = new Color(0.45f, 0.70f, 1.00f);
        public static readonly Color BossColor = new Color(0.85f, 0.45f, 1.00f);
        public static readonly Color BodyColor = new Color(0.80f, 0.80f, 0.80f, 0.9f);
        public static readonly Color AirdropColor = new Color(1.00f, 0.60f, 0.05f);
        public static readonly Color LinkDown = new Color(1.00f, 0.55f, 0.15f);
        public static readonly Color LinkUp = new Color(0.35f, 0.90f, 0.50f);
        public static readonly Color MapBackground = new Color(0.03f, 0.04f, 0.04f, 1f);
        public static readonly Color MiniBorder = new Color(0.24f, 0.27f, 0.26f, 0.9f);
        public static readonly Color GridLine = new Color(0.7f, 1f, 0.9f, 0.07f);
        public static readonly Color ProgressBack = new Color(0.15f, 0.2f, 0.2f);
        public static readonly Color ItemDot = new Color(0.1f, 0.1f, 0.1f, 0.9f);
        public static readonly Color WaypointRoute = WithAlpha(WaypointColor, 0.45f);
        public static readonly Color Shadow = new Color(0f, 0f, 0f, 0.35f);
        public static readonly Color Row = new Color(0.10f, 0.13f, 0.13f, 1f);
        public static readonly Color RowFocused = new Color(0.14f, 0.22f, 0.20f, 1f);
        public static readonly Color ToolbarBack = new Color(0.04f, 0.05f, 0.05f, 0.82f);
        public static readonly Color BezelDot = new Color(0.2f, 0.25f, 0.25f);

        public static Color WithAlpha(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

        /// <summary>Null: draw with the immediate GUI. Set while the compass or minimap rebuild their kept layer.</summary>
        public static IDrawSink Sink;

        private static readonly Rect FullUv = new Rect(0f, 0f, 1f, 1f);

        /// <summary>A whole texture in a rectangle, tinted.</summary>
        public static void Image(Rect r, Texture texture, Color c) => ImageUv(r, texture, FullUv, c);

        /// <summary>Part of a texture (texture coordinates <paramref name="uv"/>) in a rectangle, tinted.</summary>
        public static void ImageUv(Rect r, Texture texture, Rect uv, Color c)
        {
            if (Sink != null)
            {
                Sink.Image(r, texture, uv, c);
                return;
            }
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTextureWithTexCoords(r, texture, uv);
            GUI.color = old;
        }

        private const float ArrowStep = 5f;
        private static readonly Texture2D[] _arrows = new Texture2D[72];

        private static bool _ready;

        public static void Ensure()
        {
            if (_ready && White != null) return;
            _ready = true;
            MakeTextures();
            MakeStyles();
        }

        // ---------- drawing ----------

        public static void Rect(Rect r, Color c)
        {
            if (Sink != null)
            {
                Sink.Image(r, White, FullUv, c);
                return;
            }
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        /// <summary>A 2-pixel outline around a rectangle.</summary>
        public static void Frame(Rect r, Color c)
        {
            Rect(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, 2f), c);
            Rect(new Rect(r.x - 2f, r.yMax, r.width + 4f, 2f), c);
            Rect(new Rect(r.x - 2f, r.y, 2f, r.height), c);
            Rect(new Rect(r.xMax, r.y, 2f, r.height), c);
        }

        /// <summary>Icon centred on a point, with a soft dark outline so it reads on any map colour.</summary>
        public static void Icon(Texture2D texture, Vector2 center, float size, Color c)
        {
            if (Sink != null)
            {
                Sink.Image(new Rect(center.x - size / 2f - 1.5f, center.y - size / 2f - 1.5f, size + 3f, size + 3f), texture, FullUv, new Color(0f, 0f, 0f, 0.75f * c.a));
                Sink.Image(new Rect(center.x - size / 2f, center.y - size / 2f, size, size), texture, FullUv, c);
                return;
            }
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.75f * c.a);
            GUI.DrawTexture(new Rect(center.x - size / 2f - 1.5f, center.y - size / 2f - 1.5f, size + 3f, size + 3f), texture);
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - size / 2f, center.y - size / 2f, size, size), texture);
            GUI.color = old;
        }

        /// <summary>
        /// The player arrow turned to <paramref name="degrees"/> (0 = north/up, clockwise). The 72 turned copies
        /// (every 5 degrees) are made once at load: IMGUI's rotation helper misplaces icons when the GUI is scaled.
        /// </summary>
        public static Texture2D ArrowAt(float degrees)
        {
            int index = Mathf.RoundToInt(Mathf.Repeat(degrees, 360f) / ArrowStep) % _arrows.Length;
            return _arrows[index];
        }

        public static void ShadowLabel(Rect r, string text, GUIStyle style, Color c)
        {
            if (Sink != null)
            {
                Sink.Text(r, text, style, c);
                return;
            }
            var old = style.normal.textColor;
            style.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, style);
            style.normal.textColor = c;
            GUI.Label(r, text, style);
            style.normal.textColor = old;
        }

        /// <summary>A dotted line (a route to a waypoint).</summary>
        public static void DottedLine(Vector2 a, Vector2 b, float size, Color c)
        {
            var delta = b - a;
            float length = delta.magnitude;
            if (length < 1f) return;
            int dots = Mathf.Min(200, Mathf.CeilToInt(length / 10f));
            for (int i = 0; i <= dots; i++)
            {
                var p = a + delta * ((float)i / dots);
                Image(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), Circle, c);
            }
        }

        // ---------- generated textures ----------

        private static void MakeTextures()
        {
            White = Solid(Color.white);
            Circle = Shape(64, (x, y) => Disc(x, y, 0.92f));
            Ring = Shape(64, (x, y) => Mathf.Clamp01(Disc(x, y, 0.95f) - Disc(x, y, 0.62f)));
            Diamond = Shape(64, (x, y) => Mathf.Clamp01((0.95f - (Mathf.Abs(x) + Mathf.Abs(y))) * 32f));
            Square = Shape(64, (x, y) => Mathf.Clamp01((0.85f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y))) * 32f));
            Arrow = Shape(64, ArrowAlpha);
            for (int i = 0; i < _arrows.Length; i++)
            {
                float radians = i * ArrowStep * Mathf.Deg2Rad, cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
                // Sample the upright arrow at the point turned back the other way, which turns the arrow clockwise.
                _arrows[i] = Shape(64, (x, y) => ArrowAlpha(x * cos - y * sin, x * sin + y * cos));
            }
            Pin = Shape(64, PinAlpha);
            Star = Shape(64, StarAlpha);
            Hexagon = Shape(64, (x, y) => Mathf.Clamp01((0.82f - Mathf.Max(Mathf.Abs(y), Mathf.Abs(x) * 0.866f + Mathf.Abs(y) * 0.5f)) * 32f));
            Triangle = Shape(64, (x, y) => Mathf.Clamp01(Mathf.Min((y + 0.75f) * 32f, ((0.9f - y) * 0.55f - Mathf.Abs(x)) * 32f)));
            Cross = Shape(64, (x, y) => Mathf.Clamp01((0.2f - Mathf.Min(Mathf.Abs(x - y), Mathf.Abs(x + y)) * 0.7071f) * 32f) * Mathf.Clamp01((0.8f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(y))) * 32f));
            Flag = Shape(64, FlagAlpha);
            _bezel = RoundRect(48, 18, new Color(0.10f, 0.11f, 0.11f, 0.98f), new Color(0.24f, 0.27f, 0.26f, 1f), 3);
            _panel = RoundRect(32, 8, new Color(0.07f, 0.09f, 0.09f, 0.94f), new Color(0.20f, 0.26f, 0.25f, 1f), 1);
            _button = RoundRect(24, 5, new Color(0.15f, 0.19f, 0.19f, 1f), new Color(0.26f, 0.33f, 0.32f, 1f), 1);
            _buttonHover = RoundRect(24, 5, new Color(0.19f, 0.25f, 0.25f, 1f), new Color(0.36f, 0.52f, 0.48f, 1f), 1);
            _buttonOn = RoundRect(24, 5, new Color(0.15f, 0.36f, 0.31f, 1f), new Color(0.36f, 0.86f, 0.70f, 1f), 1);
            _field = RoundRect(24, 4, new Color(0.04f, 0.05f, 0.05f, 1f), new Color(0.30f, 0.40f, 0.38f, 1f), 1);
        }

        private static float Disc(float x, float y, float r) => Mathf.Clamp01((r - Mathf.Sqrt(x * x + y * y)) * 32f);

        private static float ArrowAlpha(float x, float y)
        {
            float along = (y + 0.9f) / 1.8f;
            float body = Mathf.Clamp01(((1f - along) * 0.75f - Mathf.Abs(x)) * 32f)
                       * Mathf.Clamp01((0.9f - y) * 32f) * Mathf.Clamp01((y + 0.9f) * 32f);
            float notch = Mathf.Clamp01((-0.45f + Mathf.Abs(x) * 0.9f - y) * 32f);
            return Mathf.Clamp01(body - notch);
        }

        private static float StarAlpha(float x, float y)
        {
            // Five-pointed star: radius swings between the inner and outer points with the angle.
            float r = Mathf.Sqrt(x * x + y * y);
            float angle = Mathf.Atan2(x, y);
            float sector = Mathf.Repeat(angle, Mathf.PI * 2f / 5f) / (Mathf.PI * 2f / 5f); // 0..1 across one point
            float edge = Mathf.Lerp(0.42f, 0.95f, Mathf.Abs(sector * 2f - 1f));
            return Mathf.Clamp01((edge - r) * 24f);
        }

        private static float PinAlpha(float x, float y)
        {
            float head = Disc(x, y - 0.3f, 0.6f);
            float point = Mathf.Clamp01(((y + 0.95f) / 1.25f * 0.55f - Mathf.Abs(x)) * 32f)
                        * Mathf.Clamp01((y + 0.95f) * 32f) * Mathf.Clamp01((0.3f - y) * 32f);
            float hole = Disc(x, y - 0.3f, 0.22f);
            return Mathf.Clamp01(Mathf.Max(head, point) - hole);
        }

        private static float FlagAlpha(float x, float y)
        {
            float pole = Mathf.Clamp01((0.08f - Mathf.Abs(x + 0.6f)) * 32f) * Mathf.Clamp01((0.9f - Mathf.Abs(y)) * 32f);
            float cloth = Mathf.Clamp01((0.7f - x + Mathf.Abs(y - 0.45f) * 0.6f) * 32f)
                        * Mathf.Clamp01((x + 0.55f) * 32f) * Mathf.Clamp01((0.4f - Mathf.Abs(y - 0.45f)) * 32f);
            return Mathf.Max(pole, cloth);
        }

        private static Texture2D NewTexture(int size) => new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };

        private static Texture2D Solid(Color c)
        {
            var texture = NewTexture(2);
            texture.SetPixels(new[] { c, c, c, c });
            texture.Apply();
            return texture;
        }

        /// <summary>White shape with alpha from <paramref name="alpha"/>(x, y), x and y in -1..1 with y up.</summary>
        private static Texture2D Shape(int size, Func<float, float, float> alpha)
        {
            var texture = NewTexture(size);
            var pixels = new Color[size * size];
            for (int row = 0; row < size; row++)
            {
                for (int col = 0; col < size; col++)
                {
                    float x = (col + 0.5f) / size * 2f - 1f;
                    float y = (row + 0.5f) / size * 2f - 1f;
                    pixels[row * size + col] = new Color { r = 1f, g = 1f, b = 1f, a = alpha(x, y) };
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        private static Texture2D RoundRect(int size, int radius, Color fill, Color edge, int edgeWidth)
        {
            var texture = NewTexture(size);
            var pixels = new Color[size * size];
            for (int row = 0; row < size; row++)
            {
                for (int col = 0; col < size; col++)
                {
                    float cx = Mathf.Clamp(col + 0.5f, radius, size - radius);
                    float cy = Mathf.Clamp(row + 0.5f, radius, size - radius);
                    float d = Mathf.Sqrt((col + 0.5f - cx) * (col + 0.5f - cx) + (row + 0.5f - cy) * (row + 0.5f - cy));
                    var c = d > radius - edgeWidth ? edge : fill;
                    c.a *= Mathf.Clamp01(radius - d + 0.5f);
                    pixels[row * size + col] = c;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // ---------- styles ----------

        private static void MakeStyles()
        {
            Title = new GUIStyle { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            Title.normal.textColor = Accent;

            Label = new GUIStyle { fontSize = 15, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            Label.normal.textColor = Text;

            Small = Colored(new GUIStyle(Label) { fontSize = 13 }, Muted);
            Tiny = Colored(new GUIStyle(Label) { fontSize = 11 }, Muted);
            Header = Colored(new GUIStyle(Label) { fontSize = 16, fontStyle = FontStyle.Bold }, Text);
            HeaderWrap = new GUIStyle(Header) { wordWrap = true };
            Wrap = new GUIStyle(Label) { fontSize = 14, wordWrap = true, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };
            DescWrap = Colored(new GUIStyle(Wrap) { fontSize = 13 }, Muted);
            ObjWrap = new GUIStyle(Wrap);
            ObjDoneWrap = Colored(new GUIStyle(Wrap), Muted);
            Centered = new GUIStyle(Label) { alignment = TextAnchor.MiddleCenter };
            CenterSmall = new GUIStyle(Small) { alignment = TextAnchor.MiddleCenter };
            RightTiny = new GUIStyle(Tiny) { alignment = TextAnchor.MiddleRight };
            MapLabel = new GUIStyle(Label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            Count = new GUIStyle(Label) { alignment = TextAnchor.MiddleRight };
            CountDone = Colored(new GUIStyle(Label) { alignment = TextAnchor.MiddleRight }, TaskDone);

            Btn = new GUIStyle
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(6, 6, 6, 6),
                padding = new RectOffset(8, 8, 4, 4),
            };
            Btn.normal.background = _button;
            Btn.normal.textColor = Text;
            Btn.hover.background = _buttonHover;
            Btn.hover.textColor = Color.white;
            Btn.active.background = _buttonOn;
            Btn.active.textColor = Color.white;

            BtnOn = new GUIStyle(Btn);
            BtnOn.normal.background = _buttonOn;
            BtnOn.normal.textColor = Color.white;
            BtnOn.hover.background = _buttonOn;

            Tab = new GUIStyle(Btn) { fontSize = 15, fontStyle = FontStyle.Bold };
            TabOn = new GUIStyle(BtnOn) { fontSize = 15, fontStyle = FontStyle.Bold };
            MenuItem = new GUIStyle(Btn) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 8, 4, 4) };

            TextField = new GUIStyle
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft,
                border = new RectOffset(5, 5, 5, 5),
                padding = new RectOffset(8, 8, 4, 4),
                clipping = TextClipping.Clip,
            };
            TextField.normal.background = TextField.focused.background = TextField.hover.background = _field;
            TextField.normal.textColor = TextField.focused.textColor = TextField.hover.textColor = Color.white;

            Box = new GUIStyle { border = new RectOffset(9, 9, 9, 9) };
            Box.normal.background = _panel;
            BezelStyle = new GUIStyle { border = new RectOffset(18, 18, 18, 18) };
            BezelStyle.normal.background = _bezel;
        }

        private static GUIStyle Colored(GUIStyle style, Color c)
        {
            style.normal.textColor = c;
            return style;
        }
    }
}
