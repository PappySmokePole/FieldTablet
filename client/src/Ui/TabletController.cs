using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Runs the tablet: follows the raid (start/end), owns the raid data, and decides when the GUI needs to run.
    /// Drawing lives in the other TabletController.*.cs files.
    /// </summary>
    internal sealed partial class TabletController
    {
        private readonly MonoBehaviour _host;        // runs coroutines (always enabled)
        private readonly TabletOverlay _overlay;     // OnGUI, enabled only when needed

        // Raid
        private GameWorld _world;
        private Player _me;
        private string _location;
        private float _worldSeenAt;
        private bool _raidReady;
        private bool _loggedNoPlayer;

        // Raid data
        private readonly QuestTracker _quests = new QuestTracker();
        private readonly TeamMarkers _markers = new TeamMarkers();
        private readonly Extracts _extracts = new Extracts();
        private readonly List<Waypoint> _waypoints = new List<Waypoint>();
        private readonly List<AirdropInfo> _airdrops = new List<AirdropInfo>();
        private readonly List<Player> _teammates = new List<Player>();
        private readonly HashSet<Player> _humans = new HashSet<Player>(SamePlayer.Instance);
        private readonly List<BotInfo> _bots = new List<BotInfo>();
        private readonly List<BodyInfo> _bodies = new List<BodyInfo>();
        private readonly List<Player> _playerScratch = new List<Player>();
        private ServerApi.Request<QuestListResponse> _questRequest;
        private int _questTries;
        private float _nextQuestTry;
        private int _nextWaypointNumber = 1;
        private int _waypointVersion;
        private int _airdropVersion;
        private float _nextSlowRefresh;
        private float _nextQuestRefresh;

        // Maps
        private MapData _surface;
        private bool _surfaceLoading;
        private float _surfaceRetryAt = -1f;   // map area not known yet (slow raid load): try again at this time
        private float _surfaceGiveUpAt;
        private float _topY;
        private bool _indoorMap;           // Labs, Factory: offer per-floor maps
        private bool _floorMode;
        private MapData _floor;
        private readonly Dictionary<int, MapData> _floorCache = new Dictionary<int, MapData>();
        private readonly List<Coroutine> _running = new List<Coroutine>();
        private bool _floorBuilding;

        // Tablet state
        private bool _open;
        private bool _peeking;     // shown while the open key is held; game input keeps working
        private float _keyDownAt;
        private int _unblockInputFrame = -1;
        private readonly List<Toast> _toasts = new List<Toast>();

        private sealed class Toast
        {
            public string Text;
            public Color Color;
            public float Until;
            public float Width = -1f; // measured the first time it is drawn
        }

        public TabletController(MonoBehaviour host, TabletOverlay overlay)
        {
            _host = host;
            _overlay = overlay;
            _markers.OnTeammateMarker = m =>
            {
                if (TeamMarkers.IsEnemyMark(m))
                    ShowToast($"{m.ownerName} spotted an enemy" + (_me != null ? " " + Meters(Vector3.Distance(_me.Position, m.Position)) + " from you" : ""), MarkerKinds.ColorOf(m.kind));
                else
                    ShowToast($"{m.ownerName}: {MarkerKinds.NameOf(m.kind)} - {m.name}", MarkerKinds.ColorOf(m.kind));
            };
            TabletApi.Attach(this);
        }

        public bool IsOpen => _open;
        private string MyId => _me?.ProfileId ?? "";
        private string MyName => _me?.Profile?.Nickname ?? "Player";
        private MapData ActiveMap => _floorMode && _floor != null && _floor.Ready ? _floor : _surface;

        // ---------- per frame ----------

        public void Update()
        {
            try
            {
                Tick();
                UpdateHud();
            }
            catch (Exception ex)
            {
                LogErrorThrottled(ex);
            }
            _overlay.enabled = NeedsGui();
        }

        private void Tick()
        {
            // Give the game back its input two frames after closing, so the closing key press doesn't leak into it.
            if (_unblockInputFrame >= 0 && Time.frameCount >= _unblockInputFrame)
            {
                _unblockInputFrame = -1;
                if (!_open) InputBlockPatch.Active = false;
            }

            var world = CurrentWorld();
            // ReferenceEquals, not ==: a destroyed world compares equal to null in Unity, which used to hide raid ends.
            if (!SameWorld(world, _world))
            {
                EndRaid();
                _world = world;
                if (world != null) OnWorldFound();
            }
            if (_world == null) return;

            _me = FindMe(_world);
            if (_me == null)
            {
                if (!_loggedNoPlayer && Time.time - _worldSeenAt > 20f)
                {
                    _loggedNoPlayer = true;
                    Plugin.Log.LogWarning($"Still can't find your player 20 s into the raid (players: {_world.AllAlivePlayersList?.Count ?? 0}).");
                }
                return;
            }
            if (!_raidReady)
            {
                // On 5.0 the hideout is a plain game world too (and its id may be empty): not a raid, no tablet.
                string id = _world.LocationId;
                if (string.IsNullOrEmpty(id) || id.Equals("hideout", StringComparison.OrdinalIgnoreCase)) return;
                StartRaid();
            }

            bool alive = _me.HealthController != null && _me.HealthController.IsAlive;
            if (!alive && _open) SetOpen(false);
            if (alive && !(_open && _draftActive)) HandleToggleKey();
            if (alive && !_open && Settings.MarkEnemies.Value)
            {
                if (KeyPressed(Settings.MarkEnemyKey.Value)) MarkEnemyAhead(true);
                else if (KeyPressed(Settings.MarkEnemyTeamKey.Value)) MarkEnemyAhead(false);
            }
            if (_open && Input.GetKeyDown(KeyCode.Escape)) OnEscape();

            PumpQuests();
            _markers.Update();

            if (Time.time >= _nextSlowRefresh)
            {
                // Once a second: things that move or change on their own.
                _nextSlowRefresh = Time.time + 1f;
                _extracts.RefreshIfChanged();
                RefreshAirdrops();
                RefreshTeammates();
                if (_open || MinimapOn) RefreshBots();
                if (_surfaceRetryAt >= 0f && Time.time >= _surfaceRetryAt && _surface == null && !_surfaceLoading) BuildSurface();
            }
            if (_open && Time.time >= _nextQuestRefresh)
            {
                // Quest loot can be picked up; cheap to check.
                _nextQuestRefresh = Time.time + 2f;
                _quests.RefreshIfChanged(_world);
            }
            if (_open && _floorMode) UpdateFloorMap();
            if (_open) UpdateInteriors();
            if (_toasts.Count > 0) _toasts.RemoveAll(toast => Time.time > toast.Until);

            RebuildPinsIfChanged();
        }

        private bool NeedsGui()
        {
            if (_world == null || !_raidReady || _me == null) return false;
            if (_open || _toasts.Count > 0) return true; // compass and minimap are kept UI, see UpdateHud
            return Settings.ShowWorldMarkers.Value && _worldMarks.Count > 0;
        }

        /// <summary>Compares the game objects themselves: the game can hand out a new C# wrapper for the same world.</summary>
        private static bool SameWorld(GameWorld a, GameWorld b) =>
            ReferenceEquals(a, b) || (!ReferenceEquals(a, null) && !ReferenceEquals(b, null) && a.Pointer == b.Pointer);

        private static GameWorld CurrentWorld()
        {
            if (!Singleton<GameWorld>.Instantiated) return null;
            var world = Singleton<GameWorld>.Instance;
            if (world == null || world.TryCast<HideoutGameWorld>() != null) return null;
            return world;
        }

        private static Player FindMe(GameWorld world)
        {
            var main = world.MainPlayer;
            if (main != null && main.IsYourPlayer) return main;
            var players = world.AllAlivePlayersList;
            if (players != null)
            {
                foreach (var p in players)
                {
                    if (p != null && p.IsYourPlayer) return p;
                }
            }
            return main;
        }

        /// <summary>
        /// Shares an "enemy spotted" mark (or keeps it to yourself). If a bot or enemy player is at that spot, the mark
        /// is tied to them and follows them until they die; otherwise it stays on the spot. It runs out after the F12 time.
        /// </summary>
        private void MarkEnemy(Vector3 position, bool onlyMe, Player target)
        {
            if (target != null) position = target.Position;
            _markers.Add(position, MarkerKinds.EnemyMarkName, MarkerKinds.Enemy, MyName, onlyMe, target?.ProfileId);
            ShowToast((target != null ? "Enemy tagged" : "Spot marked") + (onlyMe ? " for you, " : " for the team, ")
                      + Meters(Vector3.Distance(_me.Position, position)) + " away", MarkerKinds.ColorOf(MarkerKinds.Enemy));
        }

        /// <summary>The closest living enemy (not you or a teammate) within <paramref name="radius"/> metres of a map point.</summary>
        private Player EnemyNear(Vector3 point, float radius)
        {
            Player best = null;
            float bestDistance = radius * radius;
            foreach (var p in EnemiesAlive())
            {
                var d = p.Position - point;
                float distance = d.x * d.x + d.z * d.z;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = p;
                }
            }
            return best;
        }

        /// <summary>The enemy closest to your aim line, up to <paramref name="maxDistance"/> metres away (checked once per key press).</summary>
        private Player EnemyOnAim(Ray ray, float maxDistance)
        {
            Player best = null;
            float bestOff = float.MaxValue;
            foreach (var p in EnemiesAlive())
            {
                var to = p.Position + Vector3.up - ray.origin;
                float along = Vector3.Dot(to, ray.direction);
                if (along < 1f || along > maxDistance) continue;
                float off = Vector3.Cross(ray.direction, to).magnitude;
                float allowed = 1.5f + along * 0.02f; // a bit wider far away
                if (off < allowed && off / allowed < bestOff)
                {
                    bestOff = off / allowed;
                    best = p;
                }
            }
            return best;
        }

        private IEnumerable<Player> EnemiesAlive()
        {
            var players = _world?.AllAlivePlayersList;
            if (players == null) yield break;
            foreach (var p in players)
            {
                if (p == null || p == _me || p.IsYourPlayer || _humans.Contains(p) || _teammates.Exists(t => t.Pointer == p.Pointer)) continue;
                if (p.HealthController == null || !p.HealthController.IsAlive) continue;
                yield return p;
            }
        }

        /// <summary>The mark-enemy keys: tag the enemy you are aiming at, or else mark the spot you are aiming at.</summary>
        private void MarkEnemyAhead(bool onlyMe)
        {
            var camera = WorldCamera();
            if (camera == null) return;
            var ray = new Ray(camera.transform.position + camera.transform.forward * 0.6f, camera.transform.forward);
            bool hitGround = Physics.Raycast(ray, out RaycastHit hit, 500f, MapBuilder.GroundRayMask(), QueryTriggerInteraction.Ignore);
            var target = EnemyOnAim(ray, hitGround ? hit.distance + 3f : 500f);
            if (target == null && !hitGround)
            {
                ShowToast("Nothing to mark there (aim at an enemy or the ground, up to 500 m)", MarkerKinds.ColorOf(MarkerKinds.Enemy));
                return;
            }
            MarkEnemy(hitGround ? hit.point : target.Position, onlyMe, target);
        }

        private const float PeekHoldSeconds = 0.3f;

        /// <summary>
        /// Tap the key: the tablet opens as usual. Hold it (with "Hold to peek" on): the map shows while you keep
        /// moving, and closes when you let go. It opens straight away as a peek, and only becomes a normal open
        /// (cursor, game input paused) if the key comes back up quickly.
        /// </summary>
        private void HandleToggleKey()
        {
            if (!_open)
            {
                if (!TogglePressed()) return;
                _peeking = Settings.HoldToPeek.Value;
                _keyDownAt = Time.time;
                SetOpen(true);
                return;
            }
            if (_peeking)
            {
                if (Input.GetKey(Settings.ToggleKey.Value.MainKey)) return;
                if (Time.time - _keyDownAt < PeekHoldSeconds)
                {
                    _peeking = false; // it was a tap: a normal open
                    if (Settings.BlockInputWhileOpen.Value) InputBlockPatch.Active = true;
                }
                else
                {
                    SetOpen(false);
                }
                return;
            }
            if (TogglePressed()) SetOpen(false);
        }

        /// <summary>
        /// The open key went down this frame, with its modifiers (if any) held. Other keys held at the same time,
        /// like W or Shift while running, don't matter: BepInEx's IsDown fails when any other key is held.
        /// </summary>
        private static bool TogglePressed() => KeyPressed(Settings.ToggleKey.Value);

        private static bool KeyPressed(KeyboardShortcut shortcut)
        {
            if (shortcut.MainKey == KeyCode.None || !Input.GetKeyDown(shortcut.MainKey)) return false;
            foreach (var modifier in shortcut.Modifiers)
            {
                if (!Input.GetKey(modifier)) return false;
            }
            return true;
        }

        // ---------- raid start / end ----------

        /// <summary>Raid is loading: do the one-time scene work now, while the loading screen hides any hitch.</summary>
        private void OnWorldFound()
        {
            _worldSeenAt = Time.time;
            _loggedNoPlayer = false;
            Gfx.Ensure();
            ZoneIndex.Clear();
            ZoneIndex.Scan();
            Plugin.Log.LogInfo($"Raid world found ({_world.GetType().Name}).");
        }

        private void StartRaid()
        {
            _raidReady = true;
            _location = _world.LocationId ?? "unknown";
            _locationName = LocationName(_location);
            _mapTurn = NorthTurn(_location);
            Plugin.Log.LogInfo($"Raid on {_location}, you are {MyName}.");

            // Zones weren't loaded yet when the world appeared (common for Fika clients): scan once more now.
            if (ZoneIndex.Count == 0) ZoneIndex.Scan();

            string lower = _location.ToLowerInvariant();
            _indoorMap = lower == "laboratory" || lower.StartsWith("factory4") || lower == "labyrinth";
            _floorMode = _indoorMap;

            _surfaceLoading = true;
            string loadingFor = _location;
            StartRoutine(MapCache.Load(_location, Settings.MapResolution.Value, _mapTurn, cached =>
            {
                _surfaceLoading = false;
                if (loadingFor != _location)
                {
                    cached?.Destroy(); // raid ended while loading
                }
                else if (cached != null)
                {
                    _surface = cached;
                    _pinsDirty = true;
                }
                else
                {
                    _surfaceGiveUpAt = Time.time + 180f;
                    BuildSurface();
                }
            }));

            _extracts.Start(_world, _me);
            _markers.Start(RaidKey(), _location, MyId);
            _questRequest = ServerApi.Quests(_location);
            _questTries = 1;
            _nextSlowRefresh = 0f;
            _pinsDirty = true;
        }

        private string RaidKey()
        {
            // Everyone in one Fika raid sends the same key, so they share one marker list on the server.
            string id = FikaBridge.RaidServerId();
            if (string.IsNullOrEmpty(id)) id = string.IsNullOrEmpty(MyId) ? "solo" : MyId;
            return id + ":" + _location;
        }

        private void EndRaid()
        {
            if (_world == null && !_raidReady) return;
            HideHud();
            if (_open) SetOpen(false);
            InputBlockPatch.Active = false;
            _unblockInputFrame = -1;

            foreach (var routine in _running)
            {
                if (routine != null) _host.StopCoroutine(routine);
            }
            _running.Clear();
            _floorBuilding = false;

            _surface?.Destroy();
            _surface = null;
            foreach (var floor in _floorCache.Values) floor.Destroy();
            _floorCache.Clear();
            _floor = null;
            _floorMode = _indoorMap = false;
            _surfaceLoading = false;
            _surfaceRetryAt = -1f;

            _quests.Clear();
            _questRequest = null;
            _markers.Clear();
            _extracts.Stop();
            _waypoints.Clear();
            _nextWaypointNumber = 1;
            _waypointVersion++;
            Airdrops.Clear();
            _airdrops.Clear();
            _teammates.Clear();
            _humans.Clear();
            _bots.Clear();
            _bodies.Clear();
            Bots.Clear();
            ClearInteriors();
            ZoneIndex.Clear();
            _toasts.Clear();
            _mateInfo.Clear();
            ResetView();

            _raidReady = false;
            _me = null;
            _location = null;
            _pinsDirty = true;
            RebuildPinsIfChanged();
            if (_world != null) Plugin.Log.LogInfo("Raid ended, tablet data cleared.");
        }

        public void Shutdown()
        {
            InputBlockPatch.Active = false;
        }

        private void StartRoutine(IEnumerator routine) => _running.Add(_host.StartCoroutine(routine.WrapToIl2Cpp()));

        // ---------- open / close ----------

        private void SetOpen(bool open)
        {
            if (open == _open) return;
            _open = open;
            _minimapEdit = false;
            _compassEdit = false;
            if (open)
            {
                _unblockInputFrame = -1;
                if (Settings.BlockInputWhileOpen.Value && !_peeking) InputBlockPatch.Active = true;
                _closeHint = "[" + Settings.ToggleKey.Value + "] or [Esc] to close";
                _quests.RefreshProgress(_me);
                _quests.RefreshIfChanged(_world);
                _extracts.LoadIfNeeded();
                _extracts.RefreshIfChanged();
                _markers.SyncSoon();
                RefreshBots();
                CenterOn(_me.Position);
                _pulseUntil = Time.time + 2.5f;
                if (_floorMode) UpdateFloorMap();
            }
            else
            {
                _peeking = false;
                CloseMenus();
                GUIUtility.keyboardControl = 0;
                _unblockInputFrame = Time.frameCount + 2;
            }
            Plugin.Log.LogInfo(open ? "Tablet opened." : "Tablet closed.");
            TabletApi.RaiseOpenChanged(open);
        }

        private void OnEscape()
        {
            if (_minimapEdit) _minimapEdit = false;
            else if (_compassEdit) _compassEdit = false;
            else if (_contextMenuOpen) _contextMenuOpen = false;
            else if (_draftActive) _draftActive = false;
            else if (_selected != null) _selected = null;
            else SetOpen(false);
        }

        // ---------- data refresh ----------

        private void PumpQuests()
        {
            if (_questRequest == null)
            {
                // Retry a failed load a few times (server busy, mod restarting...).
                if (!_quests.Loaded && _questTries > 0 && _questTries < 4 && Time.time >= _nextQuestTry)
                {
                    _questRequest = ServerApi.Quests(_location);
                    _questTries++;
                }
                return;
            }
            if (!_questRequest.IsDone) return;

            var response = _questRequest.Result(out string error);
            _questRequest = null;
            if (response == null)
            {
                _quests.Error = error;
                _nextQuestTry = Time.time + 10f;
                Plugin.Log.LogWarning("Could not load tasks: " + error);
                return;
            }
            _quests.Error = null;
            _quests.SetQuests(response, _world);
            _quests.RefreshProgress(_me);
            _taskListVersion = -1;
            Plugin.Log.LogInfo($"{response.quests.Count} started tasks for {_location}.");
        }

        private void RefreshAirdrops()
        {
            if (!Settings.ShowAirdrops.Value)
            {
                if (_airdrops.Count > 0) { _airdrops.Clear(); _airdropVersion++; }
                return;
            }
            int before = _airdrops.Count;
            Vector3 firstBefore = before > 0 ? _airdrops[0].Position : default;
            Airdrops.Collect(_airdrops);
            // Crates move while falling; only redo pins when that's visible on the map (more than a metre).
            if (_airdrops.Count != before || (before > 0 && (_airdrops[0].Position - firstBefore).sqrMagnitude > 1f) || AnyFalling())
            {
                _airdropVersion++;
            }
        }

        private bool AnyFalling()
        {
            foreach (var drop in _airdrops) if (drop.Falling) return true;
            return false;
        }

        private void RefreshTeammates()
        {
            _teammates.Clear();
            _humans.Clear();
            if (FikaBridge.TryGetHumans(_playerScratch))
            {
                foreach (var p in _playerScratch)
                {
                    if (p != null) _humans.Add(p);
                    if (p != null && p != _me && !p.IsYourPlayer && p.HealthController != null && p.HealthController.IsAlive)
                    {
                        _teammates.Add(p);
                    }
                }
                return;
            }
            var players = _world.AllAlivePlayersList;
            if (players == null) return;
            foreach (var p in players)
            {
                if (p != null && p != _me && !p.IsYourPlayer && !p.IsAI) _teammates.Add(p);
            }
        }

        /// <summary>Bots and bodies: only while the tablet is open and the option is on (all off by default).</summary>
        private void RefreshBots()
        {
            bool bosses = Settings.ShowBosses.Value, others = Settings.ShowBots.Value;
            if (bosses || others) Bots.CollectAlive(_world, _me, _humans, bosses, others, _bots);
            else _bots.Clear();
            if (Settings.ShowBodies.Value) Bots.CollectBodies(_world, _humans, _bodies);
            else _bodies.Clear();
        }

        // ---------- floor maps (Labs, Factory) ----------

        private const float FloorBucket = 2.5f;

        /// <summary>Shows the map for the floor you're on, drawing it the first time you visit that floor this raid.</summary>
        private void UpdateFloorMap()
        {
            if (_surface == null || !_surface.Ready || _me == null) return;
            float ceiling = _me.Position.y + 2.2f;
            int bucket = Mathf.RoundToInt(ceiling / FloorBucket);
            if (_floorCache.TryGetValue(bucket, out var cached))
            {
                if (_floor != cached)
                {
                    _floor = cached;
                    _pinsDirty = true;
                }
                return;
            }
            if (_floorBuilding) return;

            // Keep a handful of floors per raid; drop the oldest beyond that.
            if (_floorCache.Count >= 6)
            {
                foreach (var key in _floorCache.Keys)
                {
                    if (_floorCache[key] == _floor) continue;
                    _floorCache[key].Destroy();
                    _floorCache.Remove(key);
                    break;
                }
            }

            int resolution = Mathf.Min(Settings.MapResolution.Value, 1024);
            var floor = NewMapData(_surface.MinX, _surface.MinZ, _surface.SizeX, _surface.SizeZ, resolution);
            floor.Ceiling = bucket * FloorBucket;
            _floorCache[bucket] = floor;
            _floor = floor;
            _floorBuilding = true;
            StartRoutine(BuildThenFlag(MapBuilder.Build(floor, _topY, null, resolution)));
        }

        private IEnumerator BuildThenFlag(IEnumerator build)
        {
            while (build.MoveNext()) yield return build.Current;
            _floorBuilding = false;
            _pinsDirty = true;
        }

        private void BuildSurface()
        {
            // Wait up to a minute for the extracts to load; after that take what the level has.
            bool needExtracts = Time.time < _surfaceGiveUpAt - 120f;
            if (!MapBounds.Compute(_world, needExtracts, out float minX, out float minZ, out float maxX, out float maxZ, out _topY))
            {
                if (Time.time < _surfaceGiveUpAt)
                {
                    if (_surfaceRetryAt < 0f) Plugin.Log.LogInfo("Map area for " + _location + " not loaded yet, trying again shortly.");
                    _surfaceRetryAt = Time.time + 5f;
                }
                else
                {
                    _surfaceRetryAt = -1f;
                    Plugin.Log.LogWarning("Could not work out the map area for " + _location);
                }
                return;
            }
            _surfaceRetryAt = -1f;
            int resolution = Settings.MapResolution.Value;
            _surface = NewMapData(minX, minZ, maxX - minX, maxZ - minZ, resolution);
            Plugin.Log.LogInfo($"Drawing {_location} map {_surface.Width}x{_surface.Height} over {_surface.SizeX:0}x{_surface.SizeZ:0} m (first time only).");
            StartRoutine(BuildThenFlag(MapBuilder.Build(_surface, _topY, _location, resolution)));
        }

        private MapData NewMapData(float minX, float minZ, float sizeX, float sizeZ, int resolution)
        {
            int width = sizeX >= sizeZ ? resolution : Mathf.Max(64, Mathf.RoundToInt(resolution * sizeX / sizeZ));
            int height = sizeZ >= sizeX ? resolution : Mathf.Max(64, Mathf.RoundToInt(resolution * sizeZ / sizeX));
            // Quarter-turn maps (Factory, Labs) get the turn baked into the picture; a half turn is done when drawing.
            int textureTurn = (_mapTurn & 1) == 1 ? _mapTurn : 0;
            return new MapData { MinX = minX, MinZ = minZ, SizeX = sizeX, SizeZ = sizeZ, Width = width, Height = height, TextureTurn = textureTurn };
        }

        // ---------- waypoints, markers, messages ----------

        private void AddWaypoint(Vector3 position)
        {
            _waypoints.Add(new Waypoint(_nextWaypointNumber++, position));
            _waypointVersion++;
        }

        private void RemoveWaypoint(Waypoint waypoint)
        {
            _waypoints.Remove(waypoint);
            if (_selected == waypoint) _selected = null;
            _waypointVersion++;
        }

        private void ClearWaypoints()
        {
            _waypoints.Clear();
            _nextWaypointNumber = 1;
            if (_selected is Waypoint) _selected = null;
            _waypointVersion++;
        }

        private void RemoveMarker(SharedMarker marker)
        {
            _markers.Remove(marker);
            if (_selected == marker) _selected = null;
        }

        public void ShowToast(string text, Color color)
        {
            _toasts.Add(new Toast { Text = text, Color = color, Until = Time.time + 6f });
            if (_toasts.Count > 4) _toasts.RemoveAt(0);
        }

        // ---------- errors ----------

        private int _lastErrorFrame = -1000;

        private void LogErrorThrottled(Exception ex)
        {
            if (Time.frameCount - _lastErrorFrame > 600) Plugin.Log.LogError("Field Tablet: " + ex);
            _lastErrorFrame = Time.frameCount;
        }
    }
}
