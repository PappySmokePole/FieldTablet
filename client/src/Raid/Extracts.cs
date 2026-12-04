using System;
using System.Collections.Generic;
using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace FieldTablet
{
    internal struct ExtractInfo
    {
        public string Name;
        public Vector3 Position;
    }

    /// <summary>
    /// Your extracts: the same list the game gives your player for its extract timer panel, read once at raid start.
    /// Afterwards only extracts that change state (car extracts leaving, extracts closing) cause an update, through
    /// the game's own status-changed event. Nothing runs on a timer.
    /// </summary>
    internal sealed class Extracts
    {
        public readonly List<ExtractInfo> Usable = new List<ExtractInfo>();
        public int Version { get; private set; }

        private readonly List<ExfiltrationPoint> _mine = new List<ExfiltrationPoint>();
        private GameWorld _world;
        private Player _me;
        private bool _dirty;

        public void Start(GameWorld world, Player me)
        {
            Stop();
            _world = world;
            _me = me;
            LoadIfNeeded();
        }

        /// <summary>
        /// Reads your extract list from the game if it isn't read yet. Called at raid start, and again when the tablet
        /// opens in case the game hadn't handed out the list yet (Scav extracts are assigned a moment after spawn).
        /// </summary>
        public void LoadIfNeeded()
        {
            if (_mine.Count > 0 || _world == null || _me == null) return;
            var controller = _world.ExfiltrationController;
            if (controller == null) return;

            foreach (var point in YourPoints(controller, _me))
            {
                if (point == null || _mine.Contains(point)) continue;
                point.OnStatusChanged += OnStatusChanged;
                _mine.Add(point);
            }
            Plugin.Log.LogInfo($"Extracts: {_mine.Count} for you on this map.");
            _dirty = true;
        }

        private static IEnumerable<ExfiltrationPoint> YourPoints(ExfiltrationController controller, Player me)
        {
            if (me.Side != EPlayerSide.Savage)
            {
                // Exactly what the game shows a PMC on the extract panel.
                return controller.EligiblePoints(me.Profile) ?? Array.Empty<ExfiltrationPoint>();
            }
            // Scavs: the game marks the extracts it gave you with your profile id.
            var points = new List<ExfiltrationPoint>();
            if (controller.ScavExfiltrationPoints == null) return points;
            foreach (var point in controller.ScavExfiltrationPoints)
            {
                if (point != null && point.EligibleIds != null && point.EligibleIds.Contains(me.ProfileId)) points.Add(point);
            }
            return points;
        }

        public void Stop()
        {
            foreach (var point in _mine)
            {
                if (point != null) point.OnStatusChanged -= OnStatusChanged;
            }
            _mine.Clear();
            Usable.Clear();
            _world = null;
            _me = null;
            _dirty = false;
            Version++;
        }

        private void OnStatusChanged(ExfiltrationPoint point, EExfiltrationStatus status) => _dirty = true;

        /// <summary>Rebuilds the list only when the game reported a change. Does nothing otherwise.</summary>
        public void RefreshIfChanged()
        {
            if (!_dirty) return;
            _dirty = false;
            Usable.Clear();
            foreach (var point in _mine)
            {
                // Gone extracts (a car that already left, a closed extract) drop off the map.
                if (point == null || point.Status == EExfiltrationStatus.NotPresent || point.Settings == null) continue;
                Usable.Add(new ExtractInfo
                {
                    Name = GameText.Localize(point.Settings.Name, point.Settings.Name),
                    Position = point.transform.position,
                });
            }
            Version++;
        }
    }
}
