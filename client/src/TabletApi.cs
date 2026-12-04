using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Small public hook surface for add-on plugins that want to draw on the tablet map or react to it.
    ///
    /// Everything uses plain Unity and .NET types, so an add-on can also call these through reflection and keep
    /// working (or quietly do nothing) on machines without Field Tablet installed, such as a Fika headless.
    /// All callbacks run on Unity's main thread. Exceptions thrown by a callback are logged and the callback is
    /// skipped for that call; they never break the tablet.
    /// </summary>
    public static class TabletApi
    {
        private static TabletController _tablet;
        private static readonly List<Action<Rect>> MapOverlays = new List<Action<Rect>>();
        private static readonly List<Func<Vector3, int, bool>> ClickHandlers = new List<Func<Vector3, int, bool>>();
        private static readonly List<Func<Vector2, bool>> InputBlockers = new List<Func<Vector2, bool>>();
        private static readonly List<Action<bool>> OpenChangedHandlers = new List<Action<bool>>();

        internal static void Attach(TabletController tablet) => _tablet = tablet;

        /// <summary>True while the tablet is open on screen.</summary>
        public static bool IsOpen => _tablet != null && _tablet.IsOpen;

        /// <summary>
        /// Draw on the map. Called for every GUI event while the tablet is open, inside the map area: (0, 0) is the
        /// map's top-left corner and the rect is the map's size (the bottom 52 pixels are the tablet's toolbar).
        /// Use <see cref="WorldToMap"/> to place things. Draw only on EventType.Repaint unless you have buttons.
        /// </summary>
        public static void AddMapOverlay(Action<Rect> draw) => AddOnce(MapOverlays, draw);

        /// <summary>
        /// Gets map clicks (not drags) before the tablet does: world position and mouse button (0 left, 1 right).
        /// Return true to say the click was used, so the tablet ignores it.
        /// </summary>
        public static void AddMapClickHandler(Func<Vector3, int, bool> handler) => AddOnce(ClickHandlers, handler);

        /// <summary>
        /// Return true when a mouse position on the map (map coordinates) is over your own panel,
        /// so clicks and scrolling there don't move the map.
        /// </summary>
        public static void AddMapInputBlocker(Func<Vector2, bool> blocker) => AddOnce(InputBlockers, blocker);

        /// <summary>Called with true when the tablet opens and false when it closes.</summary>
        public static void AddOpenChanged(Action<bool> handler) => AddOnce(OpenChangedHandlers, handler);

        /// <summary>Map position (map coordinates, as in <see cref="AddMapOverlay"/>) of a world position.</summary>
        public static Vector2 WorldToMap(Vector3 world) => _tablet != null ? _tablet.WorldToMap(world) : Vector2.zero;

        /// <summary>Current zoom: map pixels per metre.</summary>
        public static float PixelsPerMeter => _tablet != null ? _tablet.PixelsPerMeter : 1f;

        /// <summary>Shows a short message at the top of the screen for a few seconds (works with the tablet closed).</summary>
        public static void ShowToast(string text, Color color) => _tablet?.ShowToast(text, color);

        /// <summary>The tablet's own text styles, so add-on panels match it. Null before the first raid has loaded.</summary>
        public static GUIStyle ButtonStyle => Gfx.Btn;
        public static GUIStyle ButtonOnStyle => Gfx.BtnOn;
        public static GUIStyle HeaderStyle => Gfx.Header;
        public static GUIStyle SmallStyle => Gfx.Small;
        public static GUIStyle MapLabelStyle => Gfx.MapLabel;

        // ---------- called by the tablet ----------

        internal static void DrawMapOverlays(Rect view)
        {
            for (int i = 0; i < MapOverlays.Count; i++)
            {
                try
                {
                    MapOverlays[i](view);
                }
                catch (ExitGUIException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    LogAddOnError("map overlay", ex);
                }
            }
        }

        internal static bool HandleMapClick(Vector3 world, int button)
        {
            for (int i = 0; i < ClickHandlers.Count; i++)
            {
                try
                {
                    if (ClickHandlers[i](world, button)) return true;
                }
                catch (Exception ex)
                {
                    LogAddOnError("map click", ex);
                }
            }
            return false;
        }

        internal static bool BlocksMapInput(Vector2 mouse)
        {
            for (int i = 0; i < InputBlockers.Count; i++)
            {
                try
                {
                    if (InputBlockers[i](mouse)) return true;
                }
                catch (Exception ex)
                {
                    LogAddOnError("input blocker", ex);
                }
            }
            return false;
        }

        internal static void RaiseOpenChanged(bool open)
        {
            for (int i = 0; i < OpenChangedHandlers.Count; i++)
            {
                try
                {
                    OpenChangedHandlers[i](open);
                }
                catch (Exception ex)
                {
                    LogAddOnError("open/close handler", ex);
                }
            }
        }

        private static void AddOnce<T>(List<T> list, T item) where T : class
        {
            if (item != null && !list.Contains(item)) list.Add(item);
        }

        private static int _loggedErrors;

        private static void LogAddOnError(string what, Exception ex)
        {
            // An add-on that throws every frame would flood the log; the first few are enough to find it.
            if (_loggedErrors++ < 20) Plugin.Log.LogError($"Field Tablet add-on {what} failed: {ex}");
        }
    }
}
