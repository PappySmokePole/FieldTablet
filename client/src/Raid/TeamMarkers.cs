using System;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Team markers shared through the server mod. Every PC in the raid sends its own adds/removes and gets the
    /// full list back. <see cref="Visible"/> is the list to draw: the server's list plus your changes that are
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
        private readonly List<string> _pendingRemoves = new List<string>();
        private List<SharedMarker> _sendingAdds;
        private List<string> _sendingRemoves;
        private readonly HashSet<string> _knownIds = new HashSet<string>();
        private ServerApi.Request<MarkerSyncResponse> _request;
        private bool _firstSyncDone;
        private float _nextSync;
        private string _raidKey;
        private string _location;
        private string _myId = "";

        public bool HasPendingChanges => _pendingAdds.Count > 0 || _pendingRemoves.Count > 0;

        public void Start(string raidKey, string location, string myId)
        {
            Clear();
            _raidKey = raidKey;
            _location = location;
            _myId = myId ?? "";
            _nextSync = Time.time + 0.5f;
        }

        public void Clear()
        {
            _server = new List<SharedMarker>();
            _pendingAdds.Clear();
            _pendingRemoves.Clear();
            _sendingAdds = null;
            _sendingRemoves = null;
            _knownIds.Clear();
            _request = null;
            _firstSyncDone = false;
            _raidKey = null;
            SyncError = null;
            RebuildVisible();
        }

        public void Add(Vector3 position, string name, int kind, string ownerName)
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
            };
            if (marker.name.Length > 40) marker.name = marker.name.Substring(0, 40);
            _knownIds.Add(marker.id);
            _pendingAdds.Add(marker);
            SyncSoon();
            RebuildVisible();
        }

        public void Remove(SharedMarker marker)
        {
            if (!_pendingAdds.Remove(marker))
            {
                _pendingRemoves.Add(marker.id);
                SyncSoon();
            }
            RebuildVisible();
        }

        public bool IsMine(SharedMarker marker) => marker.owner == _myId;

        /// <summary>Call when the tablet opens so the list is fresh.</summary>
        public void SyncSoon() => _nextSync = Mathf.Min(_nextSync, Time.time + 0.1f);

        /// <param name="interval">Seconds until the next exchange with the server after this one.</param>
        public void Update(float interval)
        {
            if (_raidKey == null) return;
            if (_request != null)
            {
                if (_request.IsDone) Finish();
                return;
            }
            if (Time.time < _nextSync) return;

            _nextSync = Time.time + interval;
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
                _nextSync = Time.time + Mathf.Max(5f, Settings.SyncSeconds.Value * 2f);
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
            if (_sendingAdds != null) AddFrom(_sendingAdds);

            // Most syncs return the same list: only tell the map to redo its pins when something really changed.
            if (SameMarkers(_scratch, Visible)) return;
            Visible.Clear();
            Visible.AddRange(_scratch);
            Version++;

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
