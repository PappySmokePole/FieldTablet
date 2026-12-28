using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace FieldTablet
{
    /// <summary>
    /// Where the tablet's drawing helpers send their output. Null (the default) means draw with Unity's immediate GUI,
    /// which is redrawn every frame and only used while the tablet is open. The compass and minimap instead draw
    /// into a <see cref="HudLayer"/>, which keeps what was drawn on screen until it is rebuilt.
    /// </summary>
    internal interface IDrawSink
    {
        void Image(Rect rect, Texture texture, Rect uv, Color color);
        void Text(Rect rect, string text, GUIStyle style, Color color);
    }

    /// <summary>
    /// One piece of on-screen display (compass or minimap) made of ordinary UI images and texts that stay on screen
    /// by themselves. It is only rebuilt when what it shows has changed (see <see cref="NeedsRebuild"/>); between
    /// rebuilds the mod does no drawing work for it at all. Layout is in the tablet's 1080p units.
    /// </summary>
    internal sealed class HudLayer : IDrawSink
    {
        private static GameObject _canvasObject;
        private static RectTransform _root;
        private static Font _font;

        private readonly GameObject _layer;
        private readonly RectTransform _layerTransform;
        private readonly List<RawImage> _images = new List<RawImage>();
        private readonly List<Text> _texts = new List<Text>();
        private readonly List<Shadow> _shadows = new List<Shadow>();
        private int _imageCount, _textCount;
        private long _key = long.MinValue;
        private bool _visible = true;

        /// <summary>Top-left corner of what is being drawn, added to every rectangle (like a GUI group).</summary>
        public Vector2 Origin;

        private Vector2 _clipAt;          // top-left of the clip area; the layer itself sits there when clipping
        private bool _clipping;

        public HudLayer(string name)
        {
            EnsureCanvas();
            _layer = new GameObject(name);
            _layerTransform = _layer.AddComponent<RectTransform>();
            _layerTransform.SetParent(_root, false);
            Place(_layerTransform, 0f, 0f, 0f, 0f);
            SetVisible(false);
        }

        /// <summary>True when <paramref name="key"/> (a summary of everything shown) differs from the last rebuild.</summary>
        public bool NeedsRebuild(long key)
        {
            if (key == _key) return false;
            _key = key;
            return true;
        }

        /// <summary>Forget the last summary, so the next check rebuilds (after being hidden, or a setting changed).</summary>
        public void Invalidate() => _key = long.MinValue;

        public void SetVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            _layer.SetActive(visible);
            if (!visible) Invalidate();
        }

        /// <summary>
        /// Moves and sizes the whole layer: what is drawn at (0, 0) lands at <paramref name="position"/> (1080p units),
        /// and everything is drawn <paramref name="scale"/> times bigger. Costs nothing when unchanged.
        /// </summary>
        public void SetPlacement(Vector2 position, float scale)
        {
            var at = new Vector2 { x = position.x, y = -position.y };
            if (_layerTransform.anchoredPosition != at) _layerTransform.anchoredPosition = at;
            if (Math.Abs(_layerTransform.localScale.x - scale) > 0.0001f) _layerTransform.localScale = new Vector3 { x = scale, y = scale, z = 1f };
        }

        /// <summary>
        /// Cuts off anything drawn outside <paramref name="area"/> (1080p units), like a GUI group does, so lines
        /// and markers never spill over the game view. Costs nothing when unchanged.
        /// </summary>
        public void SetClip(Rect area)
        {
            if (!_clipping)
            {
                _clipping = true;
                _layer.AddComponent<RectMask2D>();
            }
            _clipAt = area.position;
            var at = new Vector2 { x = area.x, y = -area.y };
            if (_layerTransform.anchoredPosition != at) _layerTransform.anchoredPosition = at;
            var size = new Vector2 { x = area.width, y = area.height };
            if (_layerTransform.sizeDelta != size) _layerTransform.sizeDelta = size;
        }

        /// <summary>The tablet's 1080p layout scaled to the real screen.</summary>
        public static void SetScale(float scale)
        {
            if (_root != null && Math.Abs(_root.localScale.x - scale) > 0.0001f) _root.localScale = new Vector3 { x = scale, y = scale, z = 1f };
        }

        public void Begin()
        {
            _imageCount = 0;
            _textCount = 0;
            Origin = Vector2.zero;
        }

        /// <summary>Hides the pieces this rebuild didn't use.</summary>
        public void End()
        {
            for (int i = _imageCount; i < _images.Count; i++)
            {
                if (_images[i].enabled) _images[i].enabled = false;
            }
            for (int i = _textCount; i < _texts.Count; i++)
            {
                if (_texts[i].enabled) _texts[i].enabled = false;
            }
        }

        public void Image(Rect rect, Texture texture, Rect uv, Color color)
        {
            if (texture == null) return;
            RawImage image;
            if (_imageCount < _images.Count)
            {
                image = _images[_imageCount];
            }
            else
            {
                var go = new GameObject("img");
                var t = go.AddComponent<RectTransform>();
                t.SetParent(_layerTransform, false);
                image = go.AddComponent<RawImage>();
                image.raycastTarget = false;
                _images.Add(image);
            }
            _imageCount++;
            if (!image.enabled) image.enabled = true;
            if (image.texture == null || image.texture.Pointer != texture.Pointer) image.texture = texture;
            if (image.uvRect != uv) image.uvRect = uv;
            if (image.color != color) image.color = color;
            Place(image.rectTransform, Origin.x + rect.x - _clipAt.x, Origin.y + rect.y - _clipAt.y, rect.width, rect.height);
        }

        public void Text(Rect rect, string text, GUIStyle style, Color color)
        {
            Text label;
            Shadow shadow;
            if (_textCount < _texts.Count)
            {
                label = _texts[_textCount];
                shadow = _shadows[_textCount];
            }
            else
            {
                var go = new GameObject("txt");
                var t = go.AddComponent<RectTransform>();
                t.SetParent(_layerTransform, false);
                label = go.AddComponent<Text>();
                label.raycastTarget = false;
                label.font = _font;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.supportRichText = false;
                shadow = go.AddComponent<Shadow>();
                shadow.effectDistance = new Vector2 { x = 1f, y = -1f };
                _texts.Add(label);
                _shadows.Add(shadow);
            }
            _textCount++;
            if (!label.enabled) label.enabled = true;
            if (label.text != text) label.text = text;
            if (label.fontSize != style.fontSize) label.fontSize = style.fontSize;
            if (label.fontStyle != style.fontStyle) label.fontStyle = style.fontStyle;
            if (label.alignment != style.alignment) label.alignment = style.alignment;
            if (label.color != color) label.color = color;
            var shade = new Color { r = 0f, g = 0f, b = 0f, a = 0.85f * color.a };
            if (shadow.effectColor != shade) shadow.effectColor = shade;
            Place(label.rectTransform, Origin.x + rect.x - _clipAt.x, Origin.y + rect.y - _clipAt.y, rect.width, rect.height);
        }

        /// <summary>Top-left anchored placement in 1080p units (UI y runs up, the tablet's runs down).</summary>
        private static void Place(RectTransform t, float x, float y, float w, float h)
        {
            var anchor = new Vector2 { x = 0f, y = 1f };
            if (t.anchorMin != anchor) t.anchorMin = anchor;
            if (t.anchorMax != anchor) t.anchorMax = anchor;
            if (t.pivot != anchor) t.pivot = anchor;
            var position = new Vector2 { x = x, y = -y };
            if (t.anchoredPosition != position) t.anchoredPosition = position;
            var size = new Vector2 { x = w, y = h };
            if (t.sizeDelta != size) t.sizeDelta = size;
        }

        private static void EnsureCanvas()
        {
            if (_canvasObject != null) return;
            _canvasObject = new GameObject("FieldTabletHud");
            UnityEngine.Object.DontDestroyOnLoad(_canvasObject);
            var canvas = _canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            // No raycaster: nothing here takes clicks away from the game's own screens.

            var rootObject = new GameObject("Root");
            _root = rootObject.AddComponent<RectTransform>();
            _root.SetParent(_canvasObject.transform, false);
            Place(_root, 0f, 0f, 0f, 0f);

            _font = LoadFont();
        }

        private static Font LoadFont()
        {
            foreach (var name in new[] { "LegacyRuntime.ttf", "Arial.ttf" })
            {
                try
                {
                    var font = Resources.GetBuiltinResource(Il2CppType.Of<Font>(), name)?.TryCast<Font>();
                    if (font != null) return font;
                }
                catch
                {
                    // try the next one
                }
            }
            try
            {
                var any = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Font>());
                if (any != null && any.Length > 0) return any[0].TryCast<Font>();
            }
            catch
            {
                // no font: texts stay empty, images still show
            }
            return null;
        }
    }
}
