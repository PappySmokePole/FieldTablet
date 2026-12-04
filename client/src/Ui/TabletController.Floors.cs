using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Floor drawings inside buildings (on every map except Labs and Factory, which have whole-floor maps).
    ///
    /// Only runs while the tablet is open. When you open it, or move to another area or floor while it is open,
    /// one ray straight up says whether you are under a roof. If you are, the buildings around you are drawn once at
    /// your head height (rays start there, under the rafters; walls are what that height is inside of), saved to disk
    /// and laid over the normal map. Only roofed pixels are drawn, so the outdoors stays the normal map. Every later
    /// visit at that height, in this raid or any other, just loads it. Any failure leaves the normal map.
    /// </summary>
    internal sealed partial class TabletController
    {
        private const float FloorTileStep = 120f;   // grid the drawings are keyed on
        private const float FloorTileSize = 160f;   // drawn area: tiles overlap so a building on a grid line is whole
        private const int FloorTilePixels = 448;    // about 0.36 m per pixel, ~200k rays
        private const float FloorHeightStep = 0.5f;  // drawings are keyed on their start height in these steps
        private const float EyeHeight = 1.6f;        // rays start here above your feet: under rafters, through walls
        private const float FloorBudgetMs = 2f;     // gentler than the first surface draw
        private const int FloorsInMemory = 10;

        private readonly Dictionary<string, MapData> _floors = new Dictionary<string, MapData>();
        private readonly List<string> _floorOrder = new List<string>();
        private MapData _here;              // floor drawing for where you are; null when you're outdoors
        private bool _showFloor = true;     // Roof / Floor buttons
        private long _hereCell = long.MinValue;
        private bool _floorWork;            // a load or draw is running (one at a time)
        private bool _floorsOff;            // something failed: normal map only for the rest of this raid

        private bool ShowingFloor => _showFloor && _here != null && _here.Ready && _here.Texture != null;

        /// <summary>Cheap unless you moved to another area or floor: then one upward ray.</summary>
        private void UpdateHereFloor()
        {
            if (_indoorMap || _floorsOff || !Settings.ShowFloors.Value)
            {
                _here = null;
                return;
            }
            if (_floorWork) return; // one at a time; your new spot is picked up when it's done
            if (_me == null || _surface == null || !_surface.Ready || string.IsNullOrEmpty(_location)) return;

            try
            {
                var feet = _me.Position;
                int tileX = Mathf.FloorToInt(feet.x / FloorTileStep);
                int tileZ = Mathf.FloorToInt(feet.z / FloorTileStep);
                int floor = Mathf.FloorToInt((feet.y + EyeHeight) / FloorHeightStep);
                long cell = ((long)(tileX & 0xFFFFF) << 40) | ((long)(tileZ & 0xFFFFF) << 20) | (long)(floor & 0xFFFFF);
                if (cell == _hereCell) return;
                _hereCell = cell;

                if (!UnderRoof(feet, out float ceiling) || ceiling < feet.y + 0.5f)
                {
                    _here = null;
                    return;
                }

                // Rays start at about head height (under rafters and trusses), or just under a lower ceiling. The height
                // is snapped to a 0.5 m step and is part of the key, so a saved drawing is exactly what would be drawn
                // again, and two buildings in one area only share a drawing when they are drawn at the same height.
                int level = floor;
                if (ceiling < level * FloorHeightStep) level = Mathf.FloorToInt(ceiling / FloorHeightStep);
                float start = level * FloorHeightStep;
                string key = FloorCache.Key(_location, tileX, tileZ, level, FloorTilePixels);
                if (_floors.TryGetValue(key, out var known))
                {
                    _here = known.Failed ? null : known;
                    return;
                }

                float margin = (FloorTileSize - FloorTileStep) / 2f;
                var drawing = new MapData
                {
                    MinX = tileX * FloorTileStep - margin,
                    MinZ = tileZ * FloorTileStep - margin,
                    SizeX = FloorTileSize,
                    SizeZ = FloorTileSize,
                    Width = FloorTilePixels,
                    Height = FloorTilePixels,
                    Ceiling = start,
                    Depth = start - feet.y + 5f, // your floor and a little below (stairwells), not the ground far down
                    Cover = _surface,
                    BudgetCapMs = FloorBudgetMs,
                    Transparent = true,
                };
                Remember(key, drawing);
                _here = drawing;
                _floorWork = true;
                Plugin.Log.LogInfo($"Inside a building ({ceiling - feet.y:0.0} m ceiling, drawing from {start - feet.y:0.0} m): loading or drawing this floor.");
                StartRoutine(Guarded(LoadOrDrawFloor(key, drawing), drawing));
            }
            catch (Exception ex)
            {
                FloorsFailed(ex);
            }
        }

        /// <summary>A building's ceiling right above you (not a tree, not terrain), and the height to draw from.</summary>
        private static bool UnderRoof(Vector3 feet, out float ceiling)
        {
            ceiling = 0f;
            RaycastHit hit;
            bool hitSomething;
            // Many roofs are one-sided meshes facing up, so a ray from below passes through them unless back faces
            // count. Turn that on for this one ray only and put it back straight away.
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                Physics.queriesHitBackfaces = true;
                hitSomething = Physics.Raycast(feet + Vector3.up * 1.2f, Vector3.up, out hit, 40f, MapBuilder.GroundRayMask(), QueryTriggerInteraction.Ignore);
            }
            finally
            {
                Physics.queriesHitBackfaces = backfaces;
            }
            if (!hitSomething) return false;
            var collider = hit.collider;
            if (collider == null || collider is TerrainCollider) return false;
            if (Surface.IsVegetation(SurfaceProbe.NameChain(collider))) return false;
            ceiling = hit.point.y - 0.15f;
            return true;
        }

        private IEnumerator LoadOrDrawFloor(string key, MapData drawing)
        {
            MapData saved = null;
            var load = FloorCache.Load(key, m => saved = m);
            while (load.MoveNext()) yield return load.Current;

            if (saved != null)
            {
                // Already drawn on an earlier visit: use the saved one.
                drawing.Destroy();
                Remember(key, saved);
                if (ReferenceEquals(_here, drawing)) _here = saved;
                Plugin.Log.LogInfo("Saved floor loaded.");
                yield break;
            }

            drawing.OnDrawn = pixels => FloorCache.SaveInBackground(key, drawing, pixels);
            var build = MapBuilder.Build(drawing, drawing.Ceiling.Value, null, FloorTilePixels);
            while (build.MoveNext()) yield return build.Current;
        }

        /// <summary>Runs a floor job so that an exception only turns floor drawings off; it never reaches the game.</summary>
        private IEnumerator Guarded(IEnumerator job, MapData drawing)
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
                    drawing.Failed = true;
                    if (ReferenceEquals(_here, drawing)) _here = null;
                    FloorsFailed(ex);
                    break;
                }
                yield return current;
            }
            if (drawing.Failed && ReferenceEquals(_here, drawing)) _here = null;
            _floorWork = false;
        }

        private void Remember(string key, MapData drawing)
        {
            if (_floors.TryGetValue(key, out var old) && !ReferenceEquals(old, drawing)) old.Destroy();
            _floors[key] = drawing;
            _floorOrder.Remove(key);
            _floorOrder.Add(key);
            while (_floorOrder.Count > FloorsInMemory)
            {
                string oldest = _floorOrder[0];
                if (_floors.TryGetValue(oldest, out var drop) && (ReferenceEquals(drop, _here) || ReferenceEquals(drop, drawing))) break;
                _floorOrder.RemoveAt(0);
                if (drop != null) drop.Destroy();
                _floors.Remove(oldest);
            }
        }

        private void FloorsFailed(Exception ex)
        {
            _floorsOff = true;
            _here = null;
            _floorWork = false;
            Plugin.Log.LogWarning("Floor drawings turned off for this raid (normal map still works): " + ex.Message);
        }

        private void ClearFloors()
        {
            foreach (var drawing in _floors.Values) drawing.Destroy();
            _floors.Clear();
            _floorOrder.Clear();
            _here = null;
            _hereCell = long.MinValue;
            _floorWork = false;
            _floorsOff = false;
        }
    }
}
