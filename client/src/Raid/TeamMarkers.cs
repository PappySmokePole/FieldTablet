using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Team markers shared through the server mod. Nothing runs on a timer: this PC talks to the server only when
    /// you add or remove a marker (sending the change and getting the full list back) and when you open the tablet
    /// (to see what teammates placed). Requests run off the game thread. <see cref="Visible"/> is the list to draw: the server's list plus your changes that are
    /// still on their way, minus markers you removed. It is rebuilt only when something changes.
    /// </summary>
    internal sealed class TeamMarkers
    {
        public readonly List<SharedMarker> Visible = new List<SharedMarker>();
        public int Version { get; private set; }
        public string SyncError { get; private set; }

        /// <summary>Called for markers a teammate placed after the first sync (for the pop-up message).</summary>
        public Action<SharedMarker> OnTeammateMarker;

        private List<SharedMarker> _server = new List<SharedMarker>();
        private readonly List<SharedMarker> _pendingAdds = new List<SharedMarker>();
        private readonly List<SharedMarker> _local = new List<SharedMarker>(); // "only you" enemy marks, never sent
        private readonly List<string> _pendingRemoves = new List<string>();
        private List<SharedMarker> _sendingAdds;
        private List<string> _sendingRemoves;
        private readonly HashSet<string> _knownIds = new HashSet<string>();
        private ServerApi.Request<MarkerSyncResponse> _request;
        private bool _firstSyncDone;
        private bool _wanted;       // an exchange is due (a change to send, or the tablet was opened)
        private float _retryAt = -1f; // after a failed exchange that still has changes to send
        private string _raidKey;
        private string _location;
        private string _myId = "";
        private readonly Dictionary<string, float> _firstSeen = new Dictionary<string, float>();
        private float _nextExpiry = -1f; // when the next "enemy spotted" mark runs out (no timer: one time compare a frame)

        public bool HasPendingChanges => _pendingAdds.Count > 0 || _pendingRemoves.Count > 0;

        public void Start(string raidKey, string location, string myId)
        {
            Clear();
            _raidKey = raidKey;
            _location = location;
            _myId = myId ?? "";
            _wanted = true; // once at raid start: markers placed before you loaded in
        }

        public void Clear()
        {
            _server = new List<SharedMarker>();
            _pendingAdds.Clear();
            _pendingRemoves.Clear();
            _local.Clear();
            _sendingAdds = null;
            _sendingRemoves = null;
            _knownIds.Clear();
            _firstSeen.Clear();
            _nextExpiry = -1f;
            _request = null;
            _firstSyncDone = false;
            _wanted = false;
            _retryAt = -1f;
            _raidKey = null;
            SyncError = null;
            RebuildVisible();
        }

        public void Add(Vector3 position, string name, int kind, string ownerName, bool onlyMe = false, string target = null)
        {
            var marker = new SharedMarker
            {
                id = Guid.NewGuid().ToString("N"),
                name = string.IsNullOrWhiteSpace(name) ? MarkerKinds.NameOf(kind) : name.Trim(),
                kind = kind,
                x = position.x,
                y = position.y,
                z = position.z,
                owner = _myId,
                ownerName = ownerName,
                created = DateTime.UtcNow.Ticks,
                target = target ?? "",
            };
            if (marker.name.Length > 40) marker.name = marker.name.Substring(0, 40);
            _knownIds.Add(marker.id);
            if (onlyMe)
            {
                _local.Add(marker);
            }
            else
            {
                _pendingAdds.Add(marker);
                SyncSoon();
            }
            RebuildVisible();
        }

        public void Remove(SharedMarker marker)
        {
            if (!_local.Remove(marker) && !_pendingAdds.Remove(marker))
            {
                _pendingRemoves.Add(marker.id);
                SyncSoon();
            }
            RebuildVisible();
        }

        public bool IsMine(SharedMarker marker) => marker.owner == _myId;

        /// <summary>A mark only this player sees (never sent to the server).</summary>
        public bool IsOnlyMine(SharedMarker marker) => _local.Contains(marker);

        /// <summary>Quick "enemy spotted" marks run out after a while; everything else stays until removed.</summary>
        public static bool IsEnemyMark(SharedMarker marker) => marker.kind == MarkerKinds.Enemy && marker.name == MarkerKinds.EnemyMarkName;

        /// <summary>Seconds this enemy mark has left on this PC (counted from when this PC first saw it).</summary>
        public float SecondsLeft(SharedMarker marker) =>
            _firstSeen.TryGetValue(marker.id, out float seen) ? Mathf.Max(0f, seen + EnemyLifetime - Time.time) : EnemyLifetime;

        private static float EnemyLifetime => Settings.EnemyMarkSeconds.Value;

        /// <summary>Hides enemy marks that ran out, and removes your own from the server so late teammates don't get them.</summary>
        private void ExpireEnemyMarks()
        {
            _nextExpiry = -1f;
            float now = Time.time;
            bool sent = false;
            foreach (var marker in _server)
            {
                if (IsMine(marker) && IsEnemyMark(marker) && Expired(marker, now) && !_pendingRemoves.Contains(marker.id))
                {
                    _pendingRemoves.Add(marker.id);
                    sent = true;
                }
            }
            _pendingAdds.RemoveAll(marker => IsEnemyMark(marker) && Expired(marker, now));
            _local.RemoveAll(marker => Expired(marker, now));
            if (sent) SyncSoon();
            RebuildVisible();
        }

        private bool Expired(SharedMarker marker, float now) =>
            _firstSeen.TryGetValue(marker.id, out float seen) && now >= seen + EnemyLifetime;

        /// <summary>Asks for one exchange with the server (tablet opened, or a marker changed).</summary>
        public void SyncSoon() => _wanted = true;

        /// <summary>Cheap: only does something when an exchange was asked for or one is finishing.</summary>
        public void Update()
        {
            if (_raidKey == null) return;
            if (_nextExpiry >= 0f && Time.time >= _nextExpiry) ExpireEnemyMarks();
            if (_request != null)
            {
                if (_request.IsDone) Finish();
                return;
            }
            if (_retryAt >= 0f && Time.time >= _retryAt)
            {
                _retryAt = -1f;
                _wanted = true;
            }
            if (!_wanted) return;
            _wanted = false;
            _sendingAdds = new List<SharedMarker>(_pendingAdds);
            _sendingRemoves = new List<string>(_pendingRemoves);
            _pendingAdds.Clear();
            _pendingRemoves.Clear();
            _request = ServerApi.SyncMarkers(new MarkerSyncRequest
            {
                raid = _raidKey,
                location = _location,
                adds = _sendingAdds,
                removes = _sendingRemoves,
            });
        }

        private void Finish()
        {
            var response = _request.Result(out string error);
            _request = null;
            if (response == null)
            {
                // Keep our changes and try again a bit later.
                SyncError = error;
                _pendingAdds.InsertRange(0, _sendingAdds);
                _pendingRemoves.InsertRange(0, _sendingRemoves);
                if (HasPendingChanges) _retryAt = Time.time + 10f; // only a change of yours is worth retrying
                Plugin.Log.LogWarning("Marker sync failed: " + error);
            }
            else
            {
                SyncError = null;
                foreach (var marker in response.markers)
                {
                    if (_knownIds.Add(marker.id) && _firstSyncDone && marker.owner != _myId)
                    {
                        OnTeammateMarker?.Invoke(marker);
                    }
                }
                _firstSyncDone = true;
                _server = response.markers ?? new List<SharedMarker>();
                Plugin.Log.LogInfo($"Team markers synced ({_server.Count} on the server).");
            }
            _sendingAdds = null;
            _sendingRemoves = null;
            RebuildVisible();
        }

        private readonly List<SharedMarker> _scratch = new List<SharedMarker>();

        private void RebuildVisible()
        {
            _scratch.Clear();
            var removed = new HashSet<string>(_pendingRemoves);
            if (_sendingRemoves != null) removed.UnionWith(_sendingRemoves);
            var seen = new HashSet<string>();
            AddFrom(_server);
            AddFrom(_pendingAdds);
            AddFrom(_local);
            if (_sendingAdds != null) AddFrom(_sendingAdds);
            DropExpiredEnemyMarks();

            // Most syncs return the same list: only tell the map to redo its pins when something really changed.
            if (SameMarkers(_scratch, Visible)) return;
            Visible.Clear();
            Visible.AddRange(_scratch);
            Version++;

            void DropExpiredEnemyMarks()
            {
                float now = Time.time;
                _nextExpiry = -1f;
                for (int i = _scratch.Count - 1; i >= 0; i--)
                {
                    var marker = _scratch[i];
                    if (!IsEnemyMark(marker)) continue;
                    if (!_firstSeen.TryGetValue(marker.id, out float seen)) _firstSeen[marker.id] = seen = now;
                    float end = seen + EnemyLifetime;
                    if (now >= end)
                    {
                        _scratch.RemoveAt(i);
                        if (IsMine(marker)) _nextExpiry = now; // still on the server (or in your list): take it off next frame
                    }
                    else if (_nextExpiry < 0f || end < _nextExpiry) _nextExpiry = end;
                }
            }

            void AddFrom(List<SharedMarker> source)
            {
                foreach (var marker in source)
                {
                    if (!removed.Contains(marker.id) && seen.Add(marker.id)) _scratch.Add(marker);
                }
            }
        }

        private static bool SameMarkers(List<SharedMarker> a, List<SharedMarker> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].id != b[i].id || a[i].name != b[i].name || a[i].kind != b[i].kind) return false;
            }
            return true;
        }
    }
}
