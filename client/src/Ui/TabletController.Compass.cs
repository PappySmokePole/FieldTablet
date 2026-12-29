using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// A heading strip at the top middle of the screen (off by default, F12 > 8. Compass). It shows where you are
    /// looking and where your tasks, extracts, waypoints and team markers are, using the pins the tablet already
    /// builds: nothing extra is collected for it, and it is only drawn on the frame's repaint.
    /// North is the same north as on the tablet's map.
    /// </summary>
    internal sealed partial class TabletController
    {
        private const float CompassHeight = 40f;
        private const float CompassFootprint = 80f; // strip, markers under it and the faced marker's name
        private const float CompassHalfView = 80f; // degrees from the centre to each end of the strip

        private static readonly string[] Headings = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private static readonly string[] Degrees = BuildDegreeLabels();

        private Texture2D _compassBack, _compassLine;
        private GUIStyle _compassBig, _compassMid, _compassSmall, _compassHeading, _compassDistance;

        private static bool CompassOn => Settings.ShowCompass.Value;

        /// <summary>Which way the camera looks on the north-up map, or NaN without a camera.</summary>
        private float CameraHeading()
        {
            var camera = WorldCamera();
            if (camera == null) return float.NaN;
            var forward = camera.transform.forward;
            return Bearing(forward.x, forward.z);
        }

        private static string[] BuildDegreeLabels()
        {
            var labels = new string[360];
            for (int i = 0; i < 360; i++) labels[i] = i.ToString();
            return labels;
        }

        /// <summary>Direction of a world offset on the north-up map, in degrees clockwise from north.</summary>
        private float Bearing(float dx, float dz)
        {
            var turned = Turn(dx, dz, _mapTurn);
            return Mathf.Repeat(Mathf.Atan2(turned.x, turned.y) * Mathf.Rad2Deg, 360f);
        }

        /// <summary>-180..180: how far <paramref name="bearing"/> is to the right of <paramref name="heading"/>.</summary>
        private static float Offset(float bearing, float heading)
        {
            float d = Mathf.Repeat(bearing - heading + 180f, 360f) - 180f;
            return d;
        }

        /// <summary>1 in the middle of the strip, easing to 0 at its ends.</summary>
        private static float EdgeFade(float offset)
        {
            float t = Mathf.Clamp01(1f - Mathf.Abs(offset) / CompassHalfView);
            return t * t * (3f - 2f * t);
        }

        private void DrawCompass(float heading)
        {
            EnsureCompassLook();

            // Drawn at (0, 0) and unscaled: the caller moves and sizes it (see CompassRect).
            float width = CompassWidth;
            var strip = new Rect(0f, 0f, width, CompassHeight);
            float center = strip.center.x;
            float pxPerDegree = width / 2f / CompassHalfView;

            // Backing: dark glass that fades out at both ends, thin bright edges top and bottom.
            var tint = new Color(1f, 1f, 1f, Settings.CompassOpacity.Value);
            Gfx.Image(strip, _compassBack, tint);
            Gfx.Image(new Rect(strip.x, strip.y, width, 1f), _compassLine, tint);
            Gfx.Image(new Rect(strip.x, strip.yMax - 1f, width, 1f), _compassLine, tint);

            // Ticks every 5 degrees, longer every 15; letters every 45, numbers between them.
            float startDeg = MathF.Floor((heading - CompassHalfView) / 5f) * 5f;
            for (float deg = startDeg; deg <= heading + CompassHalfView; deg += 5f)
            {
                float offset = deg - heading;
                float fade = EdgeFade(offset);
                if (fade <= 0.02f) continue;
                float x = center + offset * pxPerDegree;
                int whole = (int)Mathf.Repeat(MathF.Round(deg), 360f);
                bool major = whole % 15 == 0;
                float tick = whole % 45 == 0 ? 9f : major ? 6f : 3f;
                Gfx.Rect(new Rect(x - 0.5f, strip.yMax - 3f - tick, 1f, tick), new Color(Gfx.Text.r, Gfx.Text.g, Gfx.Text.b, 0.55f * fade));

                // Keep the middle clear for the heading readout.
                if (Mathf.Abs(offset) * pxPerDegree < 40f) continue;
                if (whole % 45 == 0)
                {
                    bool cardinal = whole % 90 == 0;
                    var color = whole == 0 ? Gfx.Accent : cardinal ? Gfx.Text : Gfx.Muted;
                    Gfx.ShadowLabel(new Rect(x - 20f, strip.y + 3f, 40f, 20f), Headings[whole / 45],
                        cardinal ? _compassBig : _compassMid, new Color(color.r, color.g, color.b, fade));
                }
                else if (major)
                {
                    Gfx.ShadowLabel(new Rect(x - 20f, strip.y + 5f, 40f, 16f), Degrees[whole], _compassSmall,
                        new Color(Gfx.Muted.r, Gfx.Muted.g, Gfx.Muted.b, 0.8f * fade));
                }
            }

            // Heading readout in the middle, with a notch pointing at the strip.
            var readout = new Rect(center - 26f, strip.y + 3f, 52f, 20f);
            Gfx.ShadowLabel(readout, Degrees[(int)Mathf.Repeat(MathF.Round(heading), 360f)], _compassHeading, Gfx.Text);
            Gfx.Rect(new Rect(center - 1f, strip.yMax - 14f, 2f, 12f), Gfx.Accent);
            Gfx.Icon(Gfx.Triangle, new Vector2(center, strip.yMax + 1f), 9f, Gfx.Accent);

            DrawCompassMarkers(strip, heading, pxPerDegree);
        }

        /// <summary>Markers hang just under the strip; ones behind you sit at the nearer end, dimmed.</summary>
        private void DrawCompassMarkers(Rect strip, float heading, float pxPerDegree)
        {
            var me = _me.Position;
            bool onlyPicked = AnyCompassPick();
            Pin nearest = null;
            float nearestOffset = float.MaxValue, nearestX = 0f;
            foreach (var pin in _pins)
            {
                if (!CompassShows(pin, onlyPicked)) continue;
                if (pin.Follow != null && !Following(pin.Follow, ref pin.World)) continue;
                float dx = pin.World.x - me.x, dz = pin.World.z - me.z;
                if (dx * dx + dz * dz < 4f) continue;
                float offset = Offset(Bearing(dx, dz), heading);
                bool outside = Mathf.Abs(offset) > CompassHalfView - 4f;
                float shown = Mathf.Clamp(offset, -(CompassHalfView - 4f), CompassHalfView - 4f);
                float x = strip.center.x + shown * pxPerDegree;
                float alpha = outside ? 0.45f : Mathf.Lerp(0.6f, 1f, EdgeFade(offset));
                var color = new Color(pin.Color.r, pin.Color.g, pin.Color.b, alpha);
                float size = (pin.Type == MarkerType.Extract ? 15f : 13f) * Mathf.Clamp(MarkerStyle.Scale(pin.Type), 0.7f, 1.4f);
                var at = new Vector2(x, strip.yMax + 12f);
                if (!DrawCustom(pin.Type, null, at, size, color)) Gfx.Icon(MarkerStyle.Pick(pin.Type, pin.Icon, 0f), at, size, color);
                if (!outside && Mathf.Abs(offset) < Mathf.Abs(nearestOffset))
                {
                    nearest = pin;
                    nearestOffset = offset;
                    nearestX = x;
                }
            }

            // The marker you're facing gets its name and distance.
            if (nearest != null && Mathf.Abs(nearestOffset) < 8f)
            {
                float distance = Vector3.Distance(me, nearest.World);
                string text = (nearest.Label ?? "") + "  " + Meters(distance);
                Gfx.ShadowLabel(new Rect(nearestX - 140f, strip.yMax + 21f, 280f, 18f), text, _compassDistance, nearest.Color);
            }
        }

        /// <summary>True when a task on this map is picked for the compass: then only picked tasks are shown on it.</summary>
        private bool AnyCompassPick()
        {
            if (!_quests.Loaded) return false;
            foreach (var quest in _quests.Quests)
            {
                if (!quest.anyMap && CompassPicks.Has(quest.id)) return true;
            }
            return false;
        }

        private IEnumerable<string> MapQuestIds()
        {
            foreach (var quest in _quests.Quests)
            {
                if (!quest.anyMap) yield return quest.id;
            }
        }

        private static bool CompassShows(Pin pin, bool onlyPicked)
        {
            switch (pin.Type)
            {
                case MarkerType.Task: return Settings.CompassTasks.Value && !pin.Faded && (!onlyPicked || CompassPicks.Has(pin.QuestId));
                case MarkerType.Extract: return Settings.CompassExtracts.Value;
                case MarkerType.Waypoint:
                case MarkerType.TeamMarker:
                case MarkerType.Enemy: return Settings.CompassMarkers.Value;
                case MarkerType.Airdrop: return Settings.CompassMarkers.Value;
                default: return false;
            }
        }

        private void EnsureCompassLook()
        {
            if (_compassBack != null) return;
            const int w = 256, h = 8;
            var back = new Color32[w * h];
            var line = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w * 2f - 1f;               // -1..1 across
                float t = Mathf.Clamp01((1f - Mathf.Abs(u)) / 0.35f); // solid in the middle, fading over the outer third
                float fade = t * t * (3f - 2f * t);
                for (int y = 0; y < h; y++)
                {
                    back[y * w + x] = new Color32 { r = 10, g = 14, b = 14, a = (byte)(fade * 215f) };
                    line[y * w + x] = new Color32 { r = 92, g = 219, b = 179, a = (byte)(fade * 150f) };
                }
            }
            _compassBack = MakeStrip(w, h, back, "FieldTabletCompass");
            _compassLine = MakeStrip(w, h, line, "FieldTabletCompassLine");

            _compassBig = new GUIStyle(Gfx.MapLabel) { fontSize = 16 };
            _compassMid = new GUIStyle(Gfx.MapLabel) { fontSize = 12 };
            _compassSmall = new GUIStyle(Gfx.MapLabel) { fontSize = 10, fontStyle = FontStyle.Normal };
            _compassHeading = new GUIStyle(Gfx.MapLabel) { fontSize = 15 };
            _compassDistance = new GUIStyle(Gfx.MapLabel) { fontSize = 12 };
        }

        private static Texture2D MakeStrip(int w, int h, Color32[] pixels, string name)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
