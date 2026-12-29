using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// The map view: camera, pins, mouse input and the right-click menu.
    ///
    /// Pins for things that don't move on their own (task objectives, extracts, markers, waypoints, airdrops) are
    /// built once into <see cref="_pins"/> and only rebuilt when their data changes (each source has a version
    /// number). Drawing a frame is then just "turn each pin's world position into a screen position and draw it".
    /// Only you and your teammates are read live every frame, because they move.
    /// </summary>
    internal sealed partial class TabletController
    {
        private enum MapTool
        {
            Move,
            Waypoint,
            TeamMarker,
        }

        private sealed class Pin
        {
            public Vector3 World;
            public MarkerType Type;
            public float IconLift;      // icon drawn this many pixels above the point (map pins stand on their tip)
            public Texture2D Icon;
            public float Size;
            public Color Color;
            public bool ItemDot;        // dark dot inside: an item to pick up rather than a place to go
            public string Label;
            public Color LabelColor;
            public float LabelOffset;   // label centre below (+) or above (-) the point, in pixels
            public float LabelWidth = -1f; // measured once, for keeping labels apart
            public float LabelMinZoom;  // label only shows at this zoom (pixels per metre) or closer
            public float HitRadius;
            public object Target;       // what a click selects
            public string Tooltip;
            public bool TooltipDistance;
            public bool Faded;          // a finished task step: shown dimmed on the map, left off the compass
            public Player Follow;       // enemy mark on a bot: drawn where the bot is now, hidden once it dies
            public string QuestId;      // task pins: which task, for the compass picks
        }

        private sealed class WorldMark
        {
            public Vector3 Position;
            public Texture2D Icon;
            public Color Color;
            public string Label;
            public Player Follow;
        }

        /// <summary>A task objective pin that was clicked.</summary>
        private sealed class ObjectiveRef
        {
            public QuestInfo Quest;
            public ObjectiveInfo Objective;
            public Vector3 Position;
        }

        /// <summary>An extract or airdrop that was clicked.</summary>
        private sealed class PlaceRef
        {
            public string Name;
            public string Kind;
            public Vector3 Position;
        }

        private const float MaxZoom = 14f;
        private const float ToolbarHeight = 52f;

        // View
        private float _camX, _camZ;
        private float _ppm = 1f; // zoom, in screen pixels per metre
        private bool _viewInit;
        private bool _follow;
        private MapTool _tool;
        private float _pulseUntil;

        // Pins, rebuilt only when one of these versions changes
        private readonly List<Pin> _pins = new List<Pin>();
        private readonly List<WorldMark> _worldMarks = new List<WorldMark>();
        private bool _pinsDirty = true;
        private int _pinQuests = -1, _pinExtracts = -1, _pinMarkers = -1, _pinWaypoints = -1, _pinAirdrops = -1, _pinSettings = -1;
        private string _pinFocusQuest;

        // Selection and popups
        private object _selected;
        private string _focusQuest;
        private bool _draftActive;
        private Vector3 _draftPos;
        private string _draftName = "";
        private int _draftKind;
        private bool _focusDraft;
        private bool _contextMenuOpen;
        private Vector3 _contextPos;
        private Rect _popupRect;

        // Mouse
        private bool _mouseDown;
        private bool _dragging;
        private int _mouseButton;
        private Vector2 _mouseDownPos;

        // Hover tooltip (text and size kept until the hovered thing or its distance changes)
        private object _hoverKey;
        private int _hoverMeters = -1;
        private string _hoverText;
        private Vector2 _hoverSize;

        // ---------- view ----------

        private void CenterOn(Vector3 position)
        {
            _camX = position.x;
            _camZ = position.z;
            if (!_viewInit && _surface != null)
            {
                var size = TurnedSize(_surface.SizeX, _surface.SizeZ);
                _ppm = Mathf.Max(0.3f, Mathf.Min(1100f / size.x, 860f / size.y) * 2.2f);
                _viewInit = true;
            }
        }

        private void Focus(Vector3 position, object select)
        {
            _follow = false;
            _camX = position.x;
            _camZ = position.z;
            _ppm = Mathf.Max(_ppm, 2f);
            _selected = select;
            _contextMenuOpen = false;
            _draftActive = false;
        }

        private void ResetView()
        {
            _viewInit = false;
            _follow = false;
            _tool = MapTool.Move;
            _selected = null;
            _focusQuest = null;
            _hoverKey = null;
            _mouseDown = _dragging = false;
            CloseMenus();
            ResetSidebar();
        }

        private void CloseMenus()
        {
            _contextMenuOpen = false;
            _draftActive = false;
        }

        /// <summary>Map view size from the last frame the tablet was drawn (for <see cref="TabletApi"/>).</summary>
        private Rect _lastView;

        public Vector2 WorldToMap(Vector3 world) => W2S(_lastView, world);
        public float PixelsPerMeter => _ppm;

        private Vector2 W2S(Rect view, Vector3 world)
        {
            var turned = Turn(world.x - _camX, world.z - _camZ, _mapTurn);
            return new Vector2(view.width / 2f + turned.x * _ppm, view.height / 2f - turned.y * _ppm);
        }

        private Vector3 S2W(Rect view, Vector2 screen, MapData map)
        {
            var offset = Unturn((screen.x - view.width / 2f) / _ppm, -(screen.y - view.height / 2f) / _ppm, _mapTurn);
            float x = _camX + offset.x;
            float z = _camZ + offset.y;
            float y = map != null ? map.HeightAt(map.WorldToUv(new Vector3(x, 0f, z))) : _me.Position.y;
            return new Vector3(x, y, z);
        }

        private static bool OnScreen(Rect view, Vector2 p, float margin = 20f) =>
            p.x > -margin && p.y > -margin && p.x < view.width + margin && p.y < view.height + margin;

        private void Zoom(Rect view, Vector2 pivot, float factor)
        {
            // Keep the point under the mouse in place while zooming.
            var before = S2W(view, pivot, null);
            _ppm = Mathf.Clamp(_ppm * factor, 0.05f, MaxZoom);
            var after = S2W(view, pivot, null);
            _camX += before.x - after.x;
            _camZ += before.z - after.z;
        }

        private float MinZoom(Rect view, MapData map)
        {
            var size = TurnedSize(map.SizeX, map.SizeZ);
            return Mathf.Min(view.width / size.x, view.height / size.y) * 0.6f;
        }

        // ---------- pins ----------

        private void RebuildPinsIfChanged()
        {
            int settings = (Settings.ShowExtracts.Value ? 1 : 0) | (Settings.ShowAirdrops.Value ? 2 : 0) | (Settings.ShowAirdropsInWorld.Value ? 4 : 0)
                           | (Settings.ShowTaskNames.Value ? 8 : 0);
            if (!_pinsDirty
                && _pinQuests == _quests.Version && _pinExtracts == _extracts.Version && _pinMarkers == _markers.Version
                && _pinWaypoints == _waypointVersion && _pinAirdrops == _airdropVersion && _pinSettings == settings
                && ReferenceEquals(_pinFocusQuest, _focusQuest))
            {
                return;
            }
            _pinsDirty = false;
            _pinsBuilt++;
            _pinQuests = _quests.Version;
            _pinExtracts = _extracts.Version;
            _pinMarkers = _markers.Version;
            _pinWaypoints = _waypointVersion;
            _pinAirdrops = _airdropVersion;
            _pinSettings = settings;
            _pinFocusQuest = _focusQuest;
            _hoverKey = null;

            _pins.Clear();
            _worldMarks.Clear();
            if (!_raidReady) return;

            // Added bottom to top: later pins draw over earlier ones and win clicks.
            if (Settings.ShowExtracts.Value) AddExtractPins();
            AddTaskPins();
            AddAirdropPins();
            AddMarkerPins();
            AddWaypointPins();
        }

        private void AddExtractPins()
        {
            foreach (var extract in _extracts.Usable)
            {
                _pins.Add(new Pin
                {
                    World = extract.Position,
                    Type = MarkerType.Extract,
                    Icon = Gfx.Flag,
                    Size = 20f,
                    Color = Gfx.ExtractColor,
                    Label = extract.Name,
                    LabelColor = Gfx.ExtractColor,
                    LabelOffset = 19f,
                    LabelMinZoom = 0.9f,
                    HitRadius = 12f,
                    Target = new PlaceRef { Name = extract.Name, Kind = "Extract", Position = extract.Position },
                    Tooltip = "Extract: " + extract.Name,
                    TooltipDistance = true,
                });
            }
        }

        // Steps of one task this close together share one pin ("locate the cargo" + "hand over the cargo" in one spot).
        private const float TaskMergeMetres = 25f;

        private sealed class TaskSpot
        {
            public Vector3 Position;
            public ObjectiveInfo First;
            public readonly List<string> Steps = new List<string>();
            public bool AllDone = true;
            public bool HasItem;
        }

        private void AddTaskPins()
        {
            if (!_quests.Loaded) return;
            var doneColor = new Color(Gfx.TaskDone.r, Gfx.TaskDone.g, Gfx.TaskDone.b, 0.7f);
            var spots = new List<TaskSpot>();
            foreach (var quest in _quests.Quests)
            {
                bool focused = quest.id == _focusQuest;
                spots.Clear();
                foreach (var objective in quest.objectives)
                {
                    foreach (var position in objective.Positions)
                    {
                        TaskSpot spot = null;
                        foreach (var s in spots)
                        {
                            float dx = s.Position.x - position.x, dz = s.Position.z - position.z, dy = s.Position.y - position.y;
                            if (dx * dx + dz * dz <= TaskMergeMetres * TaskMergeMetres && Mathf.Abs(dy) < 8f)
                            {
                                spot = s;
                                break;
                            }
                        }
                        if (spot == null)
                        {
                            spot = new TaskSpot { Position = position, First = objective };
                            spots.Add(spot);
                        }
                        if (!spot.Steps.Contains(objective.text)) spot.Steps.Add(objective.text);
                        spot.AllDone &= objective.done;
                        spot.HasItem |= objective.items.Count > 0;
                    }
                }

                foreach (var spot in spots)
                {
                    var color = spot.AllDone ? doneColor : Gfx.TaskColor;
                    _pins.Add(new Pin
                    {
                        World = spot.Position,
                        Type = MarkerType.Task,
                        Icon = Gfx.Diamond,
                        Size = focused ? 24f : 18f,
                        Color = color,
                        ItemDot = spot.HasItem,
                        Faded = spot.AllDone,
                        QuestId = quest.id,
                        Label = quest.name,
                        LabelColor = color,
                        LabelOffset = -19f,
                        LabelMinZoom = focused || Settings.ShowTaskNames.Value ? 0f : 2.5f,
                        HitRadius = 12f,
                        Target = new ObjectiveRef { Quest = quest, Objective = spot.First, Position = spot.Position },
                        Tooltip = quest.name + "\n" + string.Join("\n", spot.Steps),
                    });
                }
            }
        }

        private void AddAirdropPins()
        {
            foreach (var drop in _airdrops)
            {
                string name = drop.Falling ? drop.Name + " (falling)" : drop.Name;
                _pins.Add(new Pin
                {
                    World = drop.Position,
                    Type = MarkerType.Airdrop,
                    Icon = Gfx.Square,
                    Size = 18f,
                    Color = Gfx.AirdropColor,
                    Label = name,
                    LabelColor = Gfx.AirdropColor,
                    LabelOffset = 19f,
                    LabelMinZoom = 0.9f,
                    HitRadius = 12f,
                    Target = new PlaceRef { Name = drop.Name, Kind = "Airdrop", Position = drop.Position },
                    Tooltip = "Airdrop: " + name,
                    TooltipDistance = true,
                });
                if (Settings.ShowAirdropsInWorld.Value)
                {
                    _worldMarks.Add(new WorldMark { Position = drop.Position, Icon = Gfx.Square, Color = Gfx.AirdropColor, Label = drop.Name });
                }
            }
        }

        private void AddMarkerPins()
        {
            foreach (var marker in _markers.Visible)
            {
                var color = MarkerKinds.ColorOf(marker.kind);
                bool mine = _markers.IsMine(marker);
                if (TeamMarkers.IsEnemyMark(marker))
                {
                    // A mark on a bot follows it: the bot is looked up once here (pins are only rebuilt when markers change).
                    var follow = string.IsNullOrEmpty(marker.target) ? null : _world.GetAlivePlayerByProfileID(marker.target);
                    _pins.Add(new Pin
                    {
                        World = marker.Position,
                        Type = MarkerType.Enemy,
                        Icon = Gfx.Triangle,
                        Size = 20f,
                        Color = color,
                        Label = "Enemy",
                        LabelColor = color,
                        LabelOffset = 19f,
                        HitRadius = 13f,
                        Target = marker,
                        Tooltip = (_markers.IsOnlyMine(marker) ? "Enemy spotted (only you see it)" : "Enemy spotted by " + marker.ownerName)
                                  + "\nDisappears on its own" + (mine ? " (right-click to remove now)" : ""),
                        TooltipDistance = true,
                        Follow = follow,
                    });
                    _worldMarks.Add(new WorldMark { Position = marker.Position, Icon = Gfx.Triangle, Color = color, Label = "Enemy", Follow = follow });
                    continue;
                }
                _pins.Add(new Pin
                {
                    World = marker.Position,
                    Type = MarkerType.TeamMarker,
                    IconLift = 12f,
                    Icon = Gfx.Pin,
                    Size = 28f,
                    Color = color,
                    Label = marker.name,
                    LabelColor = color,
                    LabelOffset = -37f,
                    HitRadius = 14f,
                    Target = marker,
                    Tooltip = MarkerKinds.NameOf(marker.kind) + ": " + marker.name + "\nby " + marker.ownerName
                              + (mine ? " (right-click to remove)" : ""),
                    TooltipDistance = true,
                });
                _worldMarks.Add(new WorldMark { Position = marker.Position, Icon = Gfx.Pin, Color = color, Label = marker.name });
            }
        }

        private void AddWaypointPins()
        {
            foreach (var waypoint in _waypoints)
            {
                _pins.Add(new Pin
                {
                    World = waypoint.Position,
                    Type = MarkerType.Waypoint,
                    Icon = Gfx.Ring,
                    Size = 24f,
                    Color = Gfx.WaypointColor,
                    Label = waypoint.Number.ToString(),
                    LabelColor = Color.white,
                    HitRadius = 13f,
                    Target = waypoint,
                    Tooltip = waypoint.Label + " (right-click to remove)",
                    TooltipDistance = true,
                });
                _worldMarks.Add(new WorldMark { Position = waypoint.Position, Icon = Gfx.Ring, Color = Gfx.WaypointColor, Label = waypoint.Label });
            }
        }

        // ---------- drawing ----------

        private void DrawMapArea(Rect area)
        {
            var e = Event.current;
            bool repaint = e.type == EventType.Repaint;
            var map = ActiveMap;
            bool mapReady = map != null && map.Ready && map.Texture != null;

            if (mapReady && !_viewInit) CenterOn(_me.Position);
            if (_follow || _peeking)
            {
                _camX = _me.Position.x;
                _camZ = _me.Position.z;
            }

            GUI.BeginGroup(area);
            try
            {
                var view = new Rect(0f, 0f, area.width, area.height);
                _lastView = view;
                if (mapReady) _ppm = Mathf.Clamp(_ppm, MinZoom(view, map), MaxZoom);

                if (repaint)
                {
                    Gfx.Rect(view, Gfx.MapBackground);
                    if (mapReady)
                    {
                        DrawMapTexture(view, map);
                        DrawInteriors(view);
                        DrawGrid(view, map);
                        DrawPins(view);
                        if (_bots.Count > 0 || _bodies.Count > 0) DrawBots(view);
                        DrawPlayers(view);
                        if (_contextMenuOpen) Gfx.Icon(Gfx.Ring, W2S(view, _contextPos), 18f, Color.white);
                    }
                    else
                    {
                        DrawMapPlaceholder(view);
                    }
                    if (_floorMode && _floor != null && !_floor.Ready && !_floor.Failed)
                    {
                        GUI.Label(new Rect(12f, 12f, 400f, 24f), "Drawing this floor... " + Percent(_floor.Progress), Gfx.Small);
                    }
                }

                // Add-ons draw on top of the map and may have their own buttons, so they get every event.
                TabletApi.DrawMapOverlays(view);
                DrawGuide(view);
                DrawToolbar(view);

                _popupRect = Rect.zero;
                if (_contextMenuOpen) DrawContextMenu(view);
                else if (_draftActive) DrawDraftPopup(view);
                else if (_selected != null) DrawSelectedPopup(view);

                if (mapReady && !_peeking) HandleMapInput(view, map);
                if (repaint && mapReady && !_peeking) DrawHoverTooltip(view);
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private void DrawMapPlaceholder(Rect view)
        {
            var surface = _surface;
            string text;
            if (surface == null) text = _surfaceLoading ? "Loading the saved map..." : "Map unavailable for this location.";
            else if (surface.Failed) text = "The map could not be drawn here (see BepInEx log). Markers and tasks still work.";
            else text = "Drawing map of this level... " + Percent(surface.Progress);
            GUI.Label(new Rect(0f, view.height / 2f - 20f, view.width, 40f), text, Gfx.Centered);

            if (surface == null || surface.Failed) return;
            var bar = new Rect(view.width / 2f - 200f, view.height / 2f + 24f, 400f, 8f);
            Gfx.Rect(bar, Gfx.ProgressBack);
            Gfx.Rect(new Rect(bar.x, bar.y, bar.width * surface.Progress, bar.height), Gfx.Accent);
            if (surface.Progress < 0.01f)
            {
                GUI.Label(new Rect(0f, bar.yMax + 8f, view.width, 30f), "First time on this map only. It is saved for next time.", Gfx.CenterSmall);
            }
        }

        private void DrawMapTexture(Rect view, MapData map) =>
            DrawWorldImage(view, map.Texture, map.TextureTurn, map.MinX, map.MinZ, map.SizeX, map.SizeZ);

        private void DrawGrid(Rect view, MapData map)
        {
            bool close = _ppm > 3f;
            float step = close ? 50f : 100f;
            float maxX = map.MinX + map.SizeX, maxZ = map.MinZ + map.SizeZ;

            // Lines every 50 or 100 m of world x and z; after the north-up turn either can run up or across.
            for (float x = Mathf.Ceil(map.MinX / step) * step; x < maxX; x += step)
            {
                GridLine(view, W2S(view, new Vector3(x, 0f, map.MinZ)), W2S(view, new Vector3(x, 0f, maxZ)));
            }
            for (float z = Mathf.Ceil(map.MinZ / step) * step; z < maxZ; z += step)
            {
                GridLine(view, W2S(view, new Vector3(map.MinX, 0f, z)), W2S(view, new Vector3(maxX, 0f, z)));
            }

            // Scale bar and north arrow
            float barLength = step * _ppm;
            var origin = new Vector2(16f, view.height - 70f);
            Gfx.Rect(new Rect(origin.x, origin.y, barLength, 3f), Gfx.Text);
            Gfx.Rect(new Rect(origin.x, origin.y - 5f, 2f, 11f), Gfx.Text);
            Gfx.Rect(new Rect(origin.x + barLength - 2f, origin.y - 5f, 2f, 11f), Gfx.Text);
            Gfx.ShadowLabel(new Rect(origin.x, origin.y - 24f, 120f, 20f), close ? "50 m" : "100 m", Gfx.Small, Gfx.Text);
            Gfx.Icon(Gfx.Arrow, new Vector2(view.width - 28f, 30f), 22f, Gfx.Text);
            Gfx.ShadowLabel(new Rect(view.width - 40f, 42f, 24f, 20f), "N", Gfx.MapLabel, Gfx.Text);
        }

        /// <summary>One straight grid line (always level or upright on screen), cut to the view.</summary>
        private static void GridLine(Rect view, Vector2 a, Vector2 b)
        {
            if (Mathf.Abs(a.x - b.x) < 0.5f)
            {
                if (a.x < 0f || a.x > view.width) return;
                float top = Mathf.Max(0f, Mathf.Min(a.y, b.y)), bottom = Mathf.Min(view.height, Mathf.Max(a.y, b.y));
                if (bottom > top) Gfx.Rect(new Rect(a.x, top, 1f, bottom - top), Gfx.GridLine);
            }
            else
            {
                if (a.y < 0f || a.y > view.height) return;
                float left = Mathf.Max(0f, Mathf.Min(a.x, b.x)), right = Mathf.Min(view.width, Mathf.Max(a.x, b.x));
                if (right > left) Gfx.Rect(new Rect(left, a.y, right - left, 1f), Gfx.GridLine);
            }
        }

        /// <summary>Moves a followed mark to its bot; false once the bot is dead or gone (the mark then hides).</summary>
        private static bool Following(Player player, ref Vector3 position)
        {
            if (player == null || player.HealthController == null || !player.HealthController.IsAlive) return false;
            position = player.Position;
            return true;
        }

        // Labels already drawn this frame: a label that would cover one of them is left out (hover still names the pin).
        private readonly List<Rect> _labelRects = new List<Rect>();

        private bool LabelFits(Rect rect)
        {
            foreach (var other in _labelRects)
            {
                if (other.Overlaps(rect)) return false;
            }
            _labelRects.Add(rect);
            return true;
        }

        private void DrawPins(Rect view)
        {
            _labelRects.Clear();
            foreach (var pin in _pins)
            {
                if (pin.Follow != null && !Following(pin.Follow, ref pin.World)) continue;
                var point = W2S(view, pin.World);
                if (!OnScreen(view, point)) continue;
                float scale = IconScale(pin.Type);
                var iconAt = new Vector2(point.x, point.y - pin.IconLift * scale);
                if (!DrawCustom(pin.Type, null, iconAt, pin.Size * scale, pin.Color))
                {
                    Gfx.Icon(MarkerStyle.Pick(pin.Type, pin.Icon, 0f), iconAt, pin.Size * scale, pin.Color);
                    if (pin.ItemDot) Gfx.Icon(Gfx.Square, iconAt, pin.Size * scale * 0.4f, Gfx.ItemDot);
                }
                if (pin.Label != null && !_mini && _ppm >= pin.LabelMinZoom)
                {
                    var rect = new Rect(point.x - 110f, point.y + pin.LabelOffset * scale - 9f, 220f, 18f);
                    if (pin.LabelWidth < 0f) pin.LabelWidth = Gfx.MapLabel.CalcSize(new GUIContent(pin.Label)).x + 4f;
                    float width = pin.LabelWidth;
                    if (LabelFits(new Rect(point.x - width / 2f, rect.y, width, rect.height)))
                    {
                        Gfx.ShadowLabel(rect, pin.Label, Gfx.MapLabel, pin.LabelColor);
                    }
                }
            }

            if (_waypoints.Count > 0)
            {
                // Route line from you to the newest waypoint
                var last = _waypoints[_waypoints.Count - 1];
                Gfx.DottedLine(W2S(view, _me.Position), W2S(view, last.Position), 4f, Gfx.WaypointRoute);
            }
        }

        private void DrawBots(Rect view)
        {
            float bodySize = 13f * IconScale(MarkerType.Body);
            foreach (var body in _bodies)
            {
                var point = W2S(view, body.Position);
                if (!OnScreen(view, point)) continue;
                if (!DrawCustom(MarkerType.Body, null, point, bodySize, Gfx.BodyColor)) Gfx.Icon(MarkerStyle.Pick(MarkerType.Body, Gfx.Cross, 0f), point, bodySize, Gfx.BodyColor);
            }
            foreach (var bot in _bots)
            {
                var player = bot.Player;
                if (player == null) continue;
                var point = W2S(view, player.Position);
                if (!OnScreen(view, point)) continue;
                Texture2D icon;
                float size;
                Color color;
                MarkerType type;
                switch (bot.Kind)
                {
                    case BotKind.Boss: type = MarkerType.Boss; icon = Gfx.Star; size = 26f; color = Gfx.BossColor; break;
                    case BotKind.Goon: type = MarkerType.Goon; icon = Gfx.Star; size = bot.Name != null ? 24f : 18f; color = Gfx.GoonColor; break;
                    case BotKind.Guard: type = MarkerType.Guard; icon = Gfx.Square; size = 12f; color = Gfx.BossColor; break;
                    case BotKind.Cultist: type = MarkerType.Cultist; icon = Gfx.Triangle; size = 15f; color = Gfx.CultistColor; break;
                    case BotKind.Raider: type = MarkerType.Raider; icon = Gfx.Diamond; size = 15f; color = Gfx.RaiderColor; break;
                    case BotKind.Pmc: type = MarkerType.Pmc; icon = Gfx.ArrowAt(Yaw(player)); size = 17f; color = Gfx.PmcBotColor; break;
                    case BotKind.Faction: type = MarkerType.Faction; icon = Gfx.Hexagon; size = 15f; color = MarkerStyle.FactionColor(bot.Faction); break;
                    default: type = MarkerType.Scav; icon = Gfx.Circle; size = 10f; color = Gfx.ScavColor; break;
                }
                size *= IconScale(type);
                var custom = bot.Kind == BotKind.Faction ? MarkerStyle.FactionIcon(bot.Faction) : null;
                if (!DrawCustom(type, custom, point, size, color)) Gfx.Icon(MarkerStyle.Pick(type, icon, Yaw(player)), point, size, color);
                if (bot.Name != null)
                {
                    if (!_mini) Gfx.ShadowLabel(new Rect(point.x - 90f, point.y + size / 2f, 180f, 18f), bot.Name, Gfx.MapLabel, color);
                }
            }
        }

        /// <summary>Draws the player's own icon for this marker, if they put one in the icons folder. False = draw the normal one.</summary>
        private static bool DrawCustom(MarkerType type, Texture2D preferred, Vector2 at, float size, Color color)
        {
            var custom = preferred ?? MarkerStyle.Custom(type);
            if (custom == null) return false;
            // Keep the picture's own colours; only the transparency of the normal marker carries over.
            float aspect = custom.height > 0 ? (float)custom.width / custom.height : 1f;
            var rect = aspect >= 1f
                ? new Rect(at.x - size / 2f, at.y - size / aspect / 2f, size, size / aspect)
                : new Rect(at.x - size * aspect / 2f, at.y - size / 2f, size * aspect, size);
            Gfx.Image(rect, custom, new Color(1f, 1f, 1f, color.a));
            return true;
        }

        private void DrawPlayers(Rect view)
        {
            float mateSize = 22f * IconScale(MarkerType.Teammate);
            foreach (var mate in _teammates)
            {
                if (mate == null) continue;
                var point = W2S(view, mate.Position);
                if (!OnScreen(view, point)) continue;
                var info = TeammateInfo(mate);
                if (!DrawCustom(MarkerType.Teammate, null, point, mateSize, info.Color)) Gfx.Icon(MarkerStyle.Pick(MarkerType.Teammate, Gfx.ArrowAt(Yaw(mate)), Yaw(mate)), point, mateSize, info.Color);
                if (!_mini) Gfx.ShadowLabel(new Rect(point.x - 90f, point.y + mateSize / 2f, 180f, 18f), info.Name, Gfx.MapLabel, info.Color);
            }

            float scale = IconScale(MarkerType.You);
            var me = W2S(view, _me.Position);
            if (!_mini && Time.time < _pulseUntil)
            {
                // Expanding ring for a couple of seconds after opening, so you find yourself quickly.
                float t = Time.time * 1.6f % 1f;
                Gfx.Icon(Gfx.Ring, me, (30f + 90f * t) * scale, Gfx.WithAlpha(Gfx.MeColor, 0.9f * (1f - t)));
            }
            if (!DrawCustom(MarkerType.You, null, me, 28f * scale, Gfx.MeColor))
            {
                Gfx.Icon(Gfx.Circle, me, 40f * scale, Gfx.Shadow);
                Gfx.Icon(Gfx.Circle, me, 34f * scale, Gfx.WithAlpha(Gfx.MeColor, 0.28f));
                Gfx.Icon(MarkerStyle.Pick(MarkerType.You, Gfx.ArrowAt(Yaw(_me)), Yaw(_me)), me, 28f * scale, Gfx.MeColor);
            }
            if (!_mini) Gfx.ShadowLabel(new Rect(me.x - 30f, me.y + 16f * scale, 60f, 18f), "YOU", Gfx.MapLabel, Gfx.MeColor);
        }

        /// <summary>Which way a player faces on the north-up map (0 = up, clockwise).</summary>
        private float Yaw(Player player)
        {
            var look = player.LookDirection;
            float world = look.sqrMagnitude > 0.0001f ? Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg
                : player.Transform != null ? player.Transform.eulerAngles.y : 0f;
            return world - MapTurnDegrees;
        }

        private struct Mate
        {
            public string Name;
            public Color Color;
        }

        private readonly Dictionary<string, Mate> _mateInfo = new Dictionary<string, Mate>();

        /// <summary>Name and a steady colour per teammate (worked out once per player).</summary>
        private Mate TeammateInfo(Player player)
        {
            string id = player.ProfileId ?? "";
            if (_mateInfo.TryGetValue(id, out var info)) return info;
            int hash = 17;
            foreach (char c in id) hash = hash * 31 + c;
            info = new Mate
            {
                Name = player.Profile?.Nickname ?? "Teammate",
                Color = Color.HSVToRGB(Mathf.Abs(hash % 360) / 360f, 0.55f, 1f),
            };
            _mateInfo[id] = info;
            return info;
        }

        // ---------- hover and hit testing ----------

        /// <summary>Topmost pin or teammate under the mouse. Returns the pin, or the teammate as <paramref name="mate"/>.</summary>
        private Pin HitTest(Rect view, Vector2 mouse, out Player mate)
        {
            mate = null;
            float best = float.MaxValue;
            Pin hit = null;
            for (int i = _pins.Count - 1; i >= 0; i--)
            {
                var pin = _pins[i];
                float scale = IconScale(pin.Type);
                var point = W2S(view, pin.World);
                point.y -= pin.IconLift * scale;
                float distance = Vector2.Distance(point, mouse);
                if (distance <= pin.HitRadius * Mathf.Max(1f, scale) && distance < best - 0.01f)
                {
                    best = distance;
                    hit = pin;
                }
            }
            foreach (var player in _teammates)
            {
                if (player == null) continue;
                float distance = Vector2.Distance(W2S(view, player.Position), mouse);
                if (distance <= 12f * Mathf.Max(1f, IconScale(MarkerType.Teammate)) && distance < best - 0.01f)
                {
                    best = distance;
                    hit = null;
                    mate = player;
                }
            }
            return hit;
        }

        /// <summary>Tooltip of the bot or body closest to the mouse (within a few pixels), or null.</summary>
        private string HoverBot(Rect view, Vector2 mouse, out Vector3 position)
        {
            position = default;
            string text = null;
            float best = 10f * Mathf.Max(1f, IconScale(MarkerType.Scav));
            foreach (var bot in _bots)
            {
                if (bot.Player == null) continue;
                float distance = Vector2.Distance(W2S(view, bot.Player.Position), mouse);
                if (distance > best) continue;
                best = distance;
                position = bot.Player.Position;
                text = bot.Tooltip;
            }
            foreach (var body in _bodies)
            {
                float distance = Vector2.Distance(W2S(view, body.Position), mouse);
                if (distance > best) continue;
                best = distance;
                position = body.Position;
                text = body.Tooltip;
            }
            return text;
        }

        private void DrawHoverTooltip(Rect view)
        {
            if (_draftActive || _contextMenuOpen || _dragging) return;
            var mouse = Event.current.mousePosition;
            if (!view.Contains(mouse) || _popupRect.Contains(mouse) || _guideRect.Contains(mouse)) return;

            // A bot or body right under the mouse wins over a pin it stands on.
            string botText = HoverBot(view, mouse, out var botPosition);
            Pin pin = null;
            Player mate = null;
            if (botText == null)
            {
                pin = HitTest(view, mouse, out mate);
                if (pin != null && pin.Target == _selected) return;
            }
            object key = (object)botText ?? (object)pin ?? mate; // bot text is rebuilt once a second, so it can't go stale
            if (key == null) return;

            Vector3 position = botText != null ? botPosition : pin != null ? pin.World : mate.Position;
            bool withDistance = pin == null || pin.TooltipDistance;
            int meters = withDistance ? Mathf.RoundToInt(Vector3.Distance(_me.Position, position)) : -1;
            if (!ReferenceEquals(key, _hoverKey) || meters != _hoverMeters)
            {
                _hoverKey = key;
                _hoverMeters = meters;
                string text = botText ?? (pin != null ? pin.Tooltip : TeammateInfo(mate).Name);
                _hoverText = withDistance ? text + "\n" + Meters(meters) + " away" : text;
                var content = new GUIContent(_hoverText);
                float width = Mathf.Min(320f, Gfx.Wrap.CalcSize(content).x + 24f);
                _hoverSize = new Vector2(width, Gfx.Wrap.CalcHeight(content, width - 20f) + 14f);
            }

            var box = new Rect(
                Mathf.Min(mouse.x + 18f, view.width - _hoverSize.x - 4f),
                Mathf.Min(mouse.y + 18f, view.height - _hoverSize.y - 4f),
                _hoverSize.x, _hoverSize.y);
            GUI.Box(box, GUIContent.none, Gfx.Box);
            GUI.Label(new Rect(box.x + 10f, box.y + 7f, box.width - 20f, box.height - 10f), _hoverText, Gfx.Wrap);
        }

        // ---------- input ----------

        private void HandleMapInput(Rect view, MapData map)
        {
            var e = Event.current;
            var mouse = e.mousePosition;
            bool overMap = view.Contains(mouse) && !_popupRect.Contains(mouse) && !_guideRect.Contains(mouse)
                           && mouse.y < view.height - ToolbarHeight && !TabletApi.BlocksMapInput(mouse);

            switch (e.type)
            {
                case EventType.ScrollWheel:
                    if (!overMap) break;
                    Zoom(view, mouse, e.delta.y < 0f ? 1.18f : 1f / 1.18f);
                    e.Use();
                    break;

                case EventType.MouseDown:
                    if (!overMap) break;
                    GUIUtility.keyboardControl = 0;
                    e.Use();
                    if (e.button == 0 && e.clickCount == 2 && _tool == MapTool.Move && OpenContextMenuAt(view, map, mouse))
                    {
                        _mouseDown = false; // the double-click is handled, don't treat its release as a click
                        break;
                    }
                    _mouseDown = true;
                    _dragging = false;
                    _mouseButton = e.button;
                    _mouseDownPos = mouse;
                    break;

                case EventType.MouseDrag:
                    if (!_mouseDown) break;
                    if (!_dragging && Vector2.Distance(mouse, _mouseDownPos) > 4f) _dragging = true;
                    if (_dragging)
                    {
                        _follow = false;
                        var moved = Unturn(-e.delta.x / _ppm, e.delta.y / _ppm, _mapTurn);
                        _camX += moved.x;
                        _camZ += moved.y;
                    }
                    e.Use();
                    break;

                case EventType.MouseUp:
                    if (!_mouseDown) break;
                    _mouseDown = false;
                    if (!_dragging && overMap) Click(view, map, mouse, _mouseButton);
                    _dragging = false;
                    e.Use();
                    break;
            }
        }

        private void Click(Rect view, MapData map, Vector2 mouse, int button)
        {
            var world = S2W(view, mouse, map);
            if (TabletApi.HandleMapClick(world, button)) return; // an add-on used the click

            var pin = HitTest(view, mouse, out _);
            var target = pin?.Target;

            if (button == 1)
            {
                // Right-click: removes your own waypoint or marker, otherwise opens the menu.
                if (target is Waypoint waypoint)
                {
                    RemoveWaypoint(waypoint);
                    return;
                }
                if (target is SharedMarker marker && _markers.IsMine(marker))
                {
                    RemoveMarker(marker);
                    return;
                }
                OpenContextMenuAt(view, map, mouse);
                return;
            }
            if (button != 0) return;

            CloseMenus();
            if (target != null)
            {
                _selected = target;
                if (target is ObjectiveRef objective) _focusQuest = objective.Quest.id;
                return;
            }

            _selected = null;
            switch (_tool)
            {
                case MapTool.Waypoint:
                    AddWaypoint(world);
                    break;
                case MapTool.TeamMarker:
                    OpenDraft(world);
                    break;
            }
        }

        /// <summary>Opens the "set waypoint / team waypoint" menu at a map point (or at the pin that is there).</summary>
        private bool OpenContextMenuAt(Rect view, MapData map, Vector2 mouse)
        {
            var pin = HitTest(view, mouse, out _);
            _contextPos = pin != null ? pin.World : S2W(view, mouse, map);
            _contextMenuOpen = true;
            _draftActive = false;
            _selected = null;
            return true;
        }

        private void OpenDraft(Vector3 position)
        {
            _draftActive = true;
            _contextMenuOpen = false;
            _draftPos = position;
            _draftName = "";
            _focusDraft = true;
            _selected = null;
        }

        // ---------- small text helpers (cached so drawing doesn't allocate) ----------

        private static readonly Dictionary<int, string> MeterTexts = new Dictionary<int, string>();
        private static readonly string[] PercentTexts = new string[101];

        private static string Meters(float distance) => Meters(Mathf.RoundToInt(distance));

        private static string Meters(int meters)
        {
            if (MeterTexts.TryGetValue(meters, out var text)) return text;
            text = meters + " m";
            if (MeterTexts.Count < 5000) MeterTexts[meters] = text;
            return text;
        }

        private static string Percent(float progress)
        {
            int value = Mathf.Clamp(Mathf.RoundToInt(progress * 100f), 0, 100);
            return PercentTexts[value] ?? (PercentTexts[value] = value + "%");
        }
    }
}
