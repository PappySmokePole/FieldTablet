using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Building interiors (option, off by default): while the tablet is open and you're under a roof, the walls of
    /// the buildings around you at your floor's height are laid over the map like an evacuation plan. Only on maps
    /// with a surface map (Labs and Factory have their own floor maps). Worked out once per area and floor, then saved.
    /// </summary>
    internal sealed partial class TabletController
    {
        private const int WallTilesInMemory = 30;
        private const float LevelHysteresis = 1.2f; // stairs: keep the current floor until you're clearly on another

        private readonly Dictionary<long, WallTile> _wallTiles = new Dictionary<long, WallTile>();
        private int _wallLevel = int.MinValue;
        private bool _inside;
        private bool _wallWork;
        private bool _wallsOff;     // something failed: no interiors for the rest of this raid
        private float _nextInsideCheck;
        private WallTile _wallHere; // the tile you're standing in (for the progress line)

        private bool InteriorsWanted => Settings.ShowInteriors.Value && !_wallsOff && !_indoorMap && !_floorMode
                                        && _surface != null && _surface.Ready && _surface.Heights != null
                                        && !string.IsNullOrEmpty(_location);

        /// <summary>While the tablet is open: is there a roof over you, and are the walls around you worked out?</summary>
        private void UpdateInteriors()
        {
            if (!InteriorsWanted || _me == null)
            {
                _inside = false;
                return;
            }
            if (Time.time < _nextInsideCheck) return;
            _nextInsideCheck = Time.time + 0.5f;

            try
            {
                var feet = _me.Position;
                _inside = WallPlan.IsRoof(feet + Vector3.up * 1.2f, MapBuilder.GroundRayMask());
                if (!_inside) return;

                float floorY = feet.y;
                if (Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out RaycastHit ground, 1.5f, MapBuilder.GroundRayMask(), QueryTriggerInteraction.Ignore))
                {
                    floorY = ground.point.y;
                }
                if (_wallLevel == int.MinValue || Mathf.Abs(floorY - _wallLevel * WallPlan.LevelStep) > LevelHysteresis)
                {
                    _wallLevel = Mathf.RoundToInt(floorY / WallPlan.LevelStep);
                }

                int tx = Mathf.FloorToInt(feet.x / WallPlan.TileSize), tz = Mathf.FloorToInt(feet.z / WallPlan.TileSize);
                _wallHere = TileAt(tx, tz, _wallLevel, true);
                if (_wallWork) return;

                // The tile you're in first, then the ones around it.
                WallTile next = _wallHere.Ready || _wallHere.Failed ? null : _wallHere;
                for (int dz = -1; dz <= 1 && next == null; dz++)
                {
                    for (int dx = -1; dx <= 1 && next == null; dx++)
                    {
                        var tile = TileAt(tx + dx, tz + dz, _wallLevel, true);
                        if (!tile.Ready && !tile.Failed) next = tile;
                    }
                }
                if (next == null) return;

                _wallWork = true;
                StartRoutine(GuardedWalls(WallPlan.LoadOrBuild(next, _surface, _location, () => !_open), next));
            }
            catch (Exception ex)
            {
                WallsFailed(ex);
            }
        }

        private static long WallKey(int tx, int tz, int level) =>
            ((long)(tx & 0xFFFFF) << 40) | ((long)(tz & 0xFFFFF) << 20) | (long)(level & 0xFFFFF);

        private WallTile TileAt(int tx, int tz, int level, bool create)
        {
            long key = WallKey(tx, tz, level);
            if (_wallTiles.TryGetValue(key, out var tile) || !create) return tile;
            tile = new WallTile
            {
                TileX = tx,
                TileZ = tz,
                Level = level,
                MinX = tx * WallPlan.TileSize,
                MinZ = tz * WallPlan.TileSize,
            };
            _wallTiles[key] = tile;
            TrimWallTiles(tx, tz);
            return tile;
        }

        /// <summary>Keeps memory small: drops finished tiles of other floors first, then the furthest ones.</summary>
        private void TrimWallTiles(int tx, int tz)
        {
            while (_wallTiles.Count > WallTilesInMemory)
            {
                long worstKey = 0;
                float worst = -1f;
                foreach (var pair in _wallTiles)
                {
                    var tile = pair.Value;
                    if (!tile.Ready && !tile.Failed) continue; // being worked on
                    float score = Mathf.Abs(tile.TileX - tx) + Mathf.Abs(tile.TileZ - tz) + (tile.Level != _wallLevel ? 1000f : 0f);
                    if (score > worst)
                    {
                        worst = score;
                        worstKey = pair.Key;
                    }
                }
                if (worst < 0f) return;
                _wallTiles[worstKey].Destroy();
                _wallTiles.Remove(worstKey);
            }
        }

        private void DrawInteriors(Rect view)
        {
            if (!_inside || !InteriorsWanted) return;
            foreach (var tile in _wallTiles.Values)
            {
                if (tile.Level != _wallLevel || !tile.Ready || tile.Texture == null) continue;
                DrawWallTile(view, tile);
            }
            if (_wallHere != null && !_wallHere.Ready && !_wallHere.Failed)
            {
                GUI.Label(new Rect(view.width / 2f - 200f, 12f, 400f, 24f), "Drawing the walls around you... " + Percent(_wallHere.Progress), Gfx.CenterSmall);
            }
        }

        private void DrawWallTile(Rect view, WallTile tile)
        {
            float size = WallPlan.TileSize;
            float minX = Mathf.Max(_camX - view.width / 2f / _ppm, tile.MinX);
            float maxX = Mathf.Min(_camX + view.width / 2f / _ppm, tile.MinX + size);
            float minZ = Mathf.Max(_camZ - view.height / 2f / _ppm, tile.MinZ);
            float maxZ = Mathf.Min(_camZ + view.height / 2f / _ppm, tile.MinZ + size);
            if (maxX <= minX || maxZ <= minZ) return;

            var topLeft = W2S(view, new Vector3(minX, 0f, maxZ));
            var bottomRight = W2S(view, new Vector3(maxX, 0f, minZ));
            var uv = Rect.MinMaxRect((minX - tile.MinX) / size, (minZ - tile.MinZ) / size, (maxX - tile.MinX) / size, (maxZ - tile.MinZ) / size);
            GUI.DrawTextureWithTexCoords(Rect.MinMaxRect(topLeft.x, topLeft.y, bottomRight.x, bottomRight.y), tile.Texture, uv);
        }

        /// <summary>Runs a wall job so that an exception only turns interiors off for this raid; it never reaches the game.</summary>
        private IEnumerator GuardedWalls(IEnumerator job, WallTile tile)
        {
            while (true)
            {
                object current;
                try
                {
                    if (!job.MoveNext()) break;
                    current = job.Current;
                }
                catch (Exception ex)
                {
                    tile.Failed = true;
                    WallsFailed(ex);
                    break;
                }
                yield return current;
            }
            _wallWork = false;
        }

        private void WallsFailed(Exception ex)
        {
            _wallsOff = true;
            _inside = false;
            Plugin.Log.LogWarning("Building interiors turned off for this raid (the map still works): " + ex.Message);
        }

        private void ClearInteriors()
        {
            foreach (var tile in _wallTiles.Values) tile.Destroy();
            _wallTiles.Clear();
            _wallLevel = int.MinValue;
            _inside = _wallWork = _wallsOff = false;
            _wallHere = null;
        }
    }
}
