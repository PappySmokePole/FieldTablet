using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// A small north-up map in a corner of the screen while the tablet is closed (off by default, F12 > 7. Minimap).
    /// It reuses the tablet's map picture and the pins that are already built, centred on you; nothing extra is
    /// collected for it, and it is only drawn on the frame's repaint. Moved and resized with the tablet's 'Move minimap' button.
    /// </summary>
    internal sealed partial class TabletController
    {
        private const float MiniHandle = 18f;

        private bool _mini;          // drawing the minimap: no labels, smaller icons
        private bool _minimapEdit;   // the tablet is showing only the minimap, to move and resize it
        private bool _miniMoving, _miniResizing;
        private Vector2 _miniGrab;
        private Rect _miniLive;      // position while dragging; saved to the settings when the mouse is let go

        private float IconScale(MarkerType type) => MarkerStyle.Scale(type) * (_mini ? 0.7f : 1f);

        private static bool MinimapOn => Settings.ShowMinimap.Value;

        /// <summary>The minimap's place on the 1080p layout, from the saved position (0-1 across the free space).</summary>
        private Rect MinimapRect()
        {
            if (_miniMoving || _miniResizing) return _miniLive;
            float size = Mathf.Clamp(Settings.MinimapSize.Value, 120f, Mathf.Min(700f, VirtualHeight - 20f));
            float x = Mathf.Clamp01(Settings.MinimapX.Value) * (VirtualWidth - size);
            float y = Mathf.Clamp01(Settings.MinimapY.Value) * (VirtualHeight - size);
            return new Rect(x, y, size, size);
        }

        /// <summary>
        /// Draws the minimap: into its kept layer while the tablet is closed (see <see cref="UpdateHud"/>), or with
        /// the immediate GUI while the tablet is used to move it.
        /// </summary>
        private void DrawMinimap(Rect frame)
        {
            var map = ActiveMap;
            if (map == null || !map.Ready || map.Texture == null) return;

            bool kept = Gfx.Sink != null;
            float camX = _camX, camZ = _camZ, ppm = _ppm;
            _mini = true;
            if (kept) _miniLayer.Origin = frame.position;
            else GUI.BeginGroup(frame);
            try
            {
                var view = new Rect(0f, 0f, frame.width, frame.height);
                _camX = _me.Position.x;
                _camZ = _me.Position.z;
                _ppm = frame.width / Mathf.Max(30f, Settings.MinimapRange.Value);

                float alpha = Mathf.Clamp(Settings.MinimapOpacity.Value, 0.2f, 1f);
                Gfx.Rect(view, Gfx.WithAlpha(Gfx.MapBackground, alpha));
                _mapTint = new Color(1f, 1f, 1f, alpha);
                DrawMapTexture(view, map);
                _mapTint = Color.white;

                DrawPins(view);
                if (_bots.Count > 0 || _bodies.Count > 0) DrawBots(view);
                DrawPlayers(view);
                Gfx.ShadowLabel(new Rect(view.width - 22f, 2f, 20f, 18f), "N", Gfx.MapLabel, Gfx.Text);
            }
            finally
            {
                if (kept) _miniLayer.Origin = Vector2.zero;
                else GUI.EndGroup();
                _mapTint = Color.white;
                _mini = false;
                _camX = camX;
                _camZ = camZ;
                _ppm = ppm;
            }
            Gfx.Frame(frame, Gfx.MiniBorder);
        }

        /// <summary>Writes the minimap's place to the settings (once, when the mouse is let go).</summary>
        private void SaveMinimapRect(Rect r)
        {
            Settings.MinimapSize.Value = r.width;
            Settings.MinimapX.Value = VirtualWidth > r.width ? Mathf.Clamp01(r.x / (VirtualWidth - r.width)) : 0f;
            Settings.MinimapY.Value = VirtualHeight > r.height ? Mathf.Clamp01(r.y / (VirtualHeight - r.height)) : 0f;
        }

        private void OpenMinimapEditor()
        {
            CloseMenus();
            _compassEdit = false;
            _minimapEdit = true;
        }

        /// <summary>The tablet steps aside and only the minimap shows: drag it, drag its corner, scroll over it.</summary>
        private void DrawMinimapEditor()
        {
            var e = Event.current;
            var frame = MinimapRect();
            var handle = new Rect(frame.xMax - MiniHandle, frame.yMax - MiniHandle, MiniHandle, MiniHandle);

            if (e.type == EventType.Repaint)
            {
                if (ActiveMap == null || !ActiveMap.Ready) Gfx.Rect(frame, Gfx.MapBackground);
                DrawMinimap(frame);
                Gfx.Frame(frame, Gfx.Accent);
                Gfx.Rect(handle, Gfx.Accent);
            }

            var panel = new Rect(VirtualWidth / 2f - 230f, VirtualHeight / 2f - 70f, 460f, 140f);
            if (panel.Overlaps(frame)) panel.y = frame.yMax + 20f > VirtualHeight - panel.height ? frame.y - panel.height - 20f : frame.yMax + 20f;
            GUI.Box(panel, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(panel.x + 16f, panel.y + 10f, panel.width - 32f, 26f), "Move minimap", Gfx.Header);
            GUI.Label(new Rect(panel.x + 16f, panel.y + 38f, panel.width - 32f, 50f),
                "Drag it to move it. Drag the bottom-right corner to resize it. Scroll over it to zoom.", Gfx.Wrap);
            bool done = GUI.Button(new Rect(panel.x + panel.width - 116f, panel.yMax - 44f, 100f, 32f), "Done", Gfx.Btn);
            if (done)
            {
                _minimapEdit = false;
                return;
            }

            var mouse = e.mousePosition;
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && frame.Contains(mouse):
                    _miniLive = frame;
                    _miniResizing = handle.Contains(mouse);
                    _miniMoving = !_miniResizing;
                    _miniGrab = mouse - frame.position;
                    e.Use();
                    break;
                case EventType.MouseDrag when _miniMoving || _miniResizing:
                    if (_miniMoving)
                    {
                        var at = mouse - _miniGrab;
                        _miniLive.x = Mathf.Clamp(at.x, 0f, Mathf.Max(0f, VirtualWidth - frame.width));
                        _miniLive.y = Mathf.Clamp(at.y, 0f, Mathf.Max(0f, VirtualHeight - frame.height));
                    }
                    else
                    {
                        // Keep the top-left corner where it is.
                        float size = Mathf.Clamp(Mathf.Max(mouse.x - frame.x, mouse.y - frame.y), 120f, Mathf.Min(700f, VirtualHeight - 20f));
                        _miniLive.width = _miniLive.height = MathF.Round(size);
                    }
                    e.Use();
                    break;
                case EventType.MouseUp when _miniMoving || _miniResizing:
                    _miniMoving = _miniResizing = false;
                    SaveMinimapRect(_miniLive);
                    e.Use();
                    break;
                case EventType.ScrollWheel when frame.Contains(mouse):
                    float range = Settings.MinimapRange.Value * (e.delta.y > 0f ? 1.15f : 1f / 1.15f);
                    Settings.MinimapRange.Value = MathF.Round(Mathf.Clamp(range, 60f, 800f));
                    e.Use();
                    break;
            }
        }
    }
}
