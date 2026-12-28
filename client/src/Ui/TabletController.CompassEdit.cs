using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Where the compass sits and how big it is, and the tablet's 'Move compass' screen to change that by dragging
    /// (same idea as 'Move minimap'). The place is saved as 0-1 across the free space, so it stays put when the screen
    /// size or UI scale changes.
    /// </summary>
    internal sealed partial class TabletController
    {
        private const float CompassHandle = 16f;

        private bool _compassEdit;   // the tablet is showing only the compass, to move and resize it
        private bool _compassMoving, _compassResizing;
        private Vector2 _compassGrab;
        private Vector2 _compassLivePos;   // while dragging; saved to the settings when the mouse is let go
        private float _compassLiveScale;

        /// <summary>Width of the strip before scaling.</summary>
        private static float CompassWidth => Mathf.Clamp(Settings.CompassWidth.Value, 300f, 1100f);

        /// <summary>How much bigger than normal the compass is drawn, kept small enough to fit the screen.</summary>
        private float CompassScale
        {
            get
            {
                float scale = _compassResizing ? _compassLiveScale : Mathf.Clamp(Settings.CompassSize.Value, 0.6f, 2f);
                float fit = Mathf.Min((VirtualWidth - 20f) / CompassWidth, (VirtualHeight - 20f) / CompassFootprint);
                return Mathf.Max(0.3f, Mathf.Min(scale, fit));
            }
        }

        /// <summary>The space the whole compass takes on the 1080p layout (strip plus the markers and name under it).</summary>
        private Rect CompassRect()
        {
            float scale = CompassScale;
            float w = CompassWidth * scale, h = CompassFootprint * scale;
            if (_compassMoving || _compassResizing) return new Rect(_compassLivePos.x, _compassLivePos.y, w, h);
            float x = Mathf.Clamp01(Settings.CompassX.Value) * Mathf.Max(0f, VirtualWidth - w);
            float y = Mathf.Clamp01(Settings.CompassY.Value) * Mathf.Max(0f, VirtualHeight - h);
            return new Rect(x, y, w, h);
        }

        private void SaveCompassPlace(Rect r, float scale)
        {
            Settings.CompassSize.Value = MathF.Round(scale * 100f) / 100f;
            Settings.CompassX.Value = VirtualWidth > r.width ? Mathf.Clamp01(r.x / (VirtualWidth - r.width)) : 0.5f;
            Settings.CompassY.Value = VirtualHeight > r.height ? Mathf.Clamp01(r.y / (VirtualHeight - r.height)) : 0f;
        }

        private void OpenCompassEditor()
        {
            CloseMenus();
            _minimapEdit = false;
            _compassEdit = true;
        }

        /// <summary>The tablet steps aside and only the compass shows: drag it, drag its corner, scroll over it.</summary>
        private void DrawCompassEditor()
        {
            var e = Event.current;
            var frame = CompassRect();
            var handle = new Rect(frame.xMax - CompassHandle, frame.yMax - CompassHandle, CompassHandle, CompassHandle);

            if (e.type == EventType.Repaint)
            {
                Gfx.Rect(frame, new Color(0f, 0f, 0f, 0.35f));
                float heading = CameraHeading();
                var old = GUI.matrix;
                try
                {
                    GUI.matrix = old * Matrix4x4.TRS(new Vector3(frame.x, frame.y, 0f), Quaternion.identity, new Vector3(CompassScale, CompassScale, 1f));
                    DrawCompass(float.IsNaN(heading) ? 0f : heading);
                }
                finally
                {
                    GUI.matrix = old;
                }
                Gfx.Frame(frame, Gfx.Accent);
                Gfx.Rect(handle, Gfx.Accent);
            }

            var panel = new Rect(VirtualWidth / 2f - 250f, VirtualHeight / 2f - 75f, 500f, 150f);
            if (panel.Overlaps(frame)) panel.y = frame.yMax + 20f > VirtualHeight - panel.height ? frame.y - panel.height - 20f : frame.yMax + 20f;
            GUI.Box(panel, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(panel.x + 16f, panel.y + 10f, panel.width - 32f, 26f), "Move compass", Gfx.Header);
            GUI.Label(new Rect(panel.x + 16f, panel.y + 38f, panel.width - 32f, 56f),
                "Drag it to move it. Drag the bottom-right corner to make it bigger or smaller. Scroll over it to make it wider or narrower.", Gfx.Wrap);
            if (GUI.Button(new Rect(panel.x + 16f, panel.yMax - 44f, 150f, 32f), "Reset to default", Gfx.Btn))
            {
                Settings.CompassSize.Value = (float)Settings.CompassSize.DefaultValue;
                Settings.CompassWidth.Value = (float)Settings.CompassWidth.DefaultValue;
                Settings.CompassX.Value = (float)Settings.CompassX.DefaultValue;
                Settings.CompassY.Value = (float)Settings.CompassY.DefaultValue;
                return;
            }
            if (GUI.Button(new Rect(panel.x + panel.width - 116f, panel.yMax - 44f, 100f, 32f), "Done", Gfx.Btn))
            {
                _compassEdit = false;
                return;
            }

            var mouse = e.mousePosition;
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0 && frame.Contains(mouse):
                    _compassLivePos = frame.position;
                    _compassLiveScale = CompassScale;
                    _compassResizing = handle.Contains(mouse);
                    _compassMoving = !_compassResizing;
                    _compassGrab = mouse - frame.position;
                    e.Use();
                    break;
                case EventType.MouseDrag when _compassMoving || _compassResizing:
                    if (_compassMoving)
                    {
                        var at = mouse - _compassGrab;
                        _compassLivePos.x = Mathf.Clamp(at.x, 0f, Mathf.Max(0f, VirtualWidth - frame.width));
                        _compassLivePos.y = Mathf.Clamp(at.y, 0f, Mathf.Max(0f, VirtualHeight - frame.height));
                    }
                    else
                    {
                        // Keep the top-left corner where it is; the strip keeps its shape.
                        float scale = Mathf.Max((mouse.x - frame.x) / CompassWidth, (mouse.y - frame.y) / CompassFootprint);
                        _compassLiveScale = Mathf.Clamp(scale, 0.6f, 2f);
                    }
                    e.Use();
                    break;
                case EventType.MouseUp when _compassMoving || _compassResizing:
                    var final = CompassRect();
                    float finalScale = CompassScale;
                    _compassMoving = _compassResizing = false;
                    SaveCompassPlace(final, finalScale);
                    e.Use();
                    break;
                case EventType.ScrollWheel when frame.Contains(mouse):
                    float width = CompassWidth * (e.delta.y > 0f ? 1f / 1.08f : 1.08f);
                    Settings.CompassWidth.Value = MathF.Round(Mathf.Clamp(width, 300f, 1100f));
                    e.Use();
                    break;
            }
        }
    }
}
