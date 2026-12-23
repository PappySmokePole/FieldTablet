using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>The OnGUI entry point, on-screen world markers and short messages ("toasts").</summary>
    internal sealed partial class TabletController
    {
        private const float ReferenceHeight = 1080f;

        private float _scale = 1f;
        private Camera _camera;
        private int _lastUiErrorFrame = -1000;

        // Everything is laid out for a 1080p screen and scaled to the real one.
        private float VirtualWidth => Screen.width / _scale;
        private float VirtualHeight => Screen.height / _scale;

        /// <summary>Called by <see cref="TabletOverlay"/>, which is only enabled while something needs drawing.</summary>
        public void OnGui()
        {
            if (!_raidReady || _me == null) return;
            var e = Event.current;
            bool repaint = e.type == EventType.Repaint;
            var oldMatrix = GUI.matrix;
            try
            {
                _scale = Screen.height / ReferenceHeight * Settings.UiScale.Value;
                GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1f));
                GUI.depth = -50;

                if (_open && _minimapEdit) DrawMinimapEditor();
                else if (_open) DrawTablet();
                else if (repaint)
                {
                    if (Settings.ShowWorldMarkers.Value) DrawWorldMarkers();
                    // Out of the way while the inventory or a loot screen is open.
                    bool menuOpen = _me != null && _me.IsInventoryOpened;
                    if (MinimapOn && !menuOpen) DrawMinimap(MinimapRect());
                    if (CompassOn && !menuOpen) DrawCompass();
                }
                if (repaint) DrawToasts();
            }
            catch (Exception ex)
            {
                if (Time.frameCount - _lastUiErrorFrame > 600) Plugin.Log.LogError("Field Tablet screen: " + ex);
                _lastUiErrorFrame = Time.frameCount;
            }
            finally
            {
                GUI.matrix = oldMatrix;
            }
        }

        // ---------- world markers ----------

        private float _nextCameraSearch;

        private Camera WorldCamera()
        {
            if (_camera != null && _camera.isActiveAndEnabled) return _camera;
            _camera = Camera.main;
            if (_camera != null || Time.time < _nextCameraSearch) return _camera;

            // Fallback when no camera is tagged as main: look for the game's first-person camera now and then.
            _nextCameraSearch = Time.time + 2f;
            foreach (var camera in Camera.allCameras)
            {
                if (camera != null && camera.name.IndexOf("FPS Camera", StringComparison.OrdinalIgnoreCase) >= 0) return _camera = camera;
            }
            return null;
        }

        /// <summary>Waypoints and team markers drawn over the game view, with distance, while the tablet is closed.</summary>
        private void DrawWorldMarkers()
        {
            var camera = WorldCamera();
            if (camera == null || _worldMarks.Count == 0) return;

            float maxDistance = Settings.WorldMarkerMaxDistance.Value;
            var me = _me.Position;
            float toScreenX = camera.pixelWidth > 0 ? Screen.width / (float)camera.pixelWidth : 1f;
            float toScreenY = camera.pixelHeight > 0 ? Screen.height / (float)camera.pixelHeight : 1f;
            var distanceColor = new Color(1f, 1f, 1f, 0.8f);

            foreach (var mark in _worldMarks)
            {
                if (mark.Follow != null && !Following(mark.Follow, ref mark.Position)) continue;
                float distance = Vector3.Distance(me, mark.Position);
                if (distance > maxDistance || distance < 2f) continue;
                var point = camera.WorldToScreenPoint(mark.Position + Vector3.up * 0.6f);
                if (point.z <= 0f) continue; // behind you

                var at = new Vector2(point.x * toScreenX / _scale, (Screen.height - point.y * toScreenY) / _scale);
                if (at.x < 0f || at.y < 0f || at.x > VirtualWidth || at.y > VirtualHeight) continue;

                var color = Gfx.WithAlpha(mark.Color, 0.9f);
                Gfx.Icon(mark.Icon, at, 18f, color);
                Gfx.ShadowLabel(new Rect(at.x - 120f, at.y - 30f, 240f, 18f), mark.Label, Gfx.MapLabel, color);
                Gfx.ShadowLabel(new Rect(at.x - 60f, at.y + 9f, 120f, 18f), Meters(distance), Gfx.MapLabel, distanceColor);
            }
        }

        // ---------- toasts ----------

        private void DrawToasts()
        {
            float y = 90f;
            var oldColor = GUI.color;
            foreach (var toast in _toasts)
            {
                if (toast.Width < 0f) toast.Width = Mathf.Min(560f, Gfx.Label.CalcSize(new GUIContent(toast.Text)).x + 54f);
                var box = new Rect((VirtualWidth - toast.Width) / 2f, y, toast.Width, 34f);
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(toast.Until - Time.time)); // fade out in the last second
                GUI.Box(box, GUIContent.none, Gfx.Box);
                Gfx.Icon(Gfx.Pin, new Vector2(box.x + 20f, box.center.y), 18f, toast.Color);
                GUI.Label(new Rect(box.x + 36f, box.y, box.width - 44f, box.height), toast.Text, Gfx.Label);
                y += 40f;
            }
            GUI.color = oldColor;
        }
    }
}
