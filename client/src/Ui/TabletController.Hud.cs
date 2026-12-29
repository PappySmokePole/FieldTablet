using System;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// The compass and minimap while the tablet is closed. Both are kept on screen as ordinary UI (see
    /// <see cref="HudLayer"/>) and rebuilt only when something they show has changed: you turned or moved far enough
    /// to shift a pixel, a marker was added or removed, a teammate or bot moved on the minimap, or a setting changed.
    /// When both are off nothing here runs beyond two setting checks.
    /// </summary>
    internal sealed partial class TabletController
    {
        private HudLayer _compassLayer, _miniLayer;
        private int _pinsBuilt;            // goes up every time the pin list is rebuilt
        private float _nextMoverCheck;
        private long _moverKey;

        private void UpdateHud()
        {
            bool compassOn = CompassOn, miniOn = MinimapOn;
            if (!compassOn && !miniOn && _compassLayer == null && _miniLayer == null) return;

            // Out of the way while the tablet, the inventory or a loot screen is open, and when dead.
            bool show = _raidReady && _me != null && !_open && !_me.IsInventoryOpened
                        && _me.HealthController != null && _me.HealthController.IsAlive;
            bool compass = show && compassOn;
            var map = ActiveMap;
            bool mini = show && miniOn && map != null && map.Ready && map.Texture != null;
            if (!compass) _compassLayer?.SetVisible(false);
            if (!mini) _miniLayer?.SetVisible(false);
            if (!compass && !mini) return;

            Gfx.Ensure();
            _scale = Screen.height / ReferenceHeight * Settings.UiScale.Value;
            var me = _me.Position;

            if (compass)
            {
                float heading = CameraHeading();
                _compassLayer ??= new HudLayer("FieldTabletCompass");
                if (float.IsNaN(heading))
                {
                    _compassLayer.SetVisible(false);
                }
                else
                {
                    HudLayer.SetScale(_scale);
                    // A summary of everything the strip shows; a quarter degree is about one pixel on it.
                    long key = Seed;
                    key = Step(key, (int)MathF.Round(heading * 4f));
                    key = Step(key, (int)MathF.Floor(me.x));
                    key = Step(key, (int)MathF.Floor(me.z));
                    key = Step(key, _pinsBuilt);
                    key = Step(key, CompassPicks.Version);
                    key = Step(key, FollowKey(1f));
                    key = Step(key, (int)Settings.CompassWidth.Value);
                    key = Step(key, (int)(Settings.CompassOpacity.Value * 100f));
                    key = Step(key, (Settings.CompassTasks.Value ? 1 : 0) | (Settings.CompassExtracts.Value ? 2 : 0) | (Settings.CompassMarkers.Value ? 4 : 0));
                    key = Step(key, (int)VirtualWidth);
                    key = Step(key, (int)VirtualHeight);
                    var place = CompassRect();
                    float scale = CompassScale;
                    key = Step(key, (int)place.x * 7919 + (int)place.y);
                    key = Step(key, (int)(scale * 100f));
                    if (_compassLayer.NeedsRebuild(key))
                    {
                        _compassLayer.SetPlacement(place.position, scale);
                        Rebuild(_compassLayer, () => DrawCompass(heading));
                    }
                    _compassLayer.SetVisible(true);
                }
            }

            if (mini)
            {
                _miniLayer ??= new HudLayer("FieldTabletMinimap");
                HudLayer.SetScale(_scale);
                var frame = MinimapRect();
                float metresPerPixel = Mathf.Max(30f, Settings.MinimapRange.Value) / frame.width;
                if (Time.time >= _nextMoverCheck)
                {
                    // Teammates and bots move on their own: look at where they are ten times a second, and only
                    // rebuild if one of them moved a pixel or turned.
                    _nextMoverCheck = Time.time + 0.1f;
                    _moverKey = MoverKey(metresPerPixel);
                }
                // You moving a pixel, turning a 5 degree arrow step, markers, movers, size and place.
                long key = Seed;
                key = Step(key, (int)MathF.Floor(me.x / metresPerPixel));
                key = Step(key, (int)MathF.Floor(me.z / metresPerPixel));
                key = Step(key, (int)MathF.Round(Yaw(_me) / 5f));
                key = Step(key, _pinsBuilt);
                key = Step(key, _moverKey);
                key = Step(key, map.Texture.GetInstanceID());
                key = Step(key, (int)frame.x * 7919 + (int)frame.y);
                key = Step(key, (int)frame.width);
                key = Step(key, (int)(Settings.MinimapOpacity.Value * 100f));
                if (_miniLayer.NeedsRebuild(key))
                {
                    // Nothing may spill past the frame (its 2-pixel border is just outside the map).
                    _miniLayer.SetClip(new Rect(frame.x - 2f, frame.y - 2f, frame.width + 4f, frame.height + 4f));
                    Rebuild(_miniLayer, () => DrawMinimap(frame));
                }
                _miniLayer.SetVisible(true);
            }
        }

        private static void Rebuild(HudLayer layer, Action draw)
        {
            layer.Begin();
            Gfx.Sink = layer;
            try
            {
                draw();
            }
            finally
            {
                Gfx.Sink = null;
                layer.End();
            }
        }

        private void HideHud()
        {
            _compassLayer?.SetVisible(false);
            _miniLayer?.SetVisible(false);
        }

        /// <summary>Teammates, shown bots and enemy marks that follow a bot, rounded to a minimap pixel.</summary>
        private long MoverKey(float metresPerPixel)
        {
            long key = 17;
            foreach (var mate in _teammates)
            {
                if (mate == null) continue;
                var p = mate.Position;
                key = Mix(key, (int)MathF.Floor(p.x / metresPerPixel), (int)MathF.Floor(p.z / metresPerPixel), (int)MathF.Round(Yaw(mate) / 5f));
            }
            foreach (var bot in _bots)
            {
                if (bot.Player == null) continue;
                var p = bot.Player.Position;
                key = Mix(key, (int)MathF.Floor(p.x / metresPerPixel), (int)MathF.Floor(p.z / metresPerPixel), bot.Kind == BotKind.Pmc ? (int)MathF.Round(Yaw(bot.Player) / 5f) : 0);
            }
            key = Mix(key, _bodies.Count, (int)FollowKey(metresPerPixel), 0);
            return key;
        }

        /// <summary>Enemy marks that follow a bot move with it.</summary>
        private long FollowKey(float step)
        {
            long key = 0;
            foreach (var pin in _pins)
            {
                if (pin.Follow == null) continue;
                var p = pin.Follow.Position;
                key = Mix(key, (int)MathF.Floor(p.x / step), (int)MathF.Floor(p.z / step), 0);
            }
            return key;
        }

        private static long Mix(long key, int a, int b, int c)
        {
            unchecked
            {
                key = key * 1000003 + a;
                key = key * 1000003 + b;
                key = key * 1000003 + c;
                return key;
            }
        }

        private const long Seed = 1469598103934665603;

        private static long Step(long key, long part)
        {
            unchecked
            {
                return (key ^ part) * 1099511628211;
            }
        }
    }
}
