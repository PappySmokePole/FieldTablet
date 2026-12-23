using System;
using System.Collections.Generic;
using System.Text;
using EFT.Ballistics;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Decides what a raycast hit is (grass, road, building...). Each collider is looked at once and remembered,
    /// so the per-ray cost is a dictionary lookup. Also collects tree canopies for the map's forest shading.
    /// </summary>
    internal sealed class SurfaceProbe
    {
        private const byte UseTerrainSampler = byte.MaxValue;

        private readonly Dictionary<int, byte> _byCollider = new Dictionary<int, byte>();
        private readonly Dictionary<int, TerrainSampler> _terrains = new Dictionary<int, TerrainSampler>();
        private readonly HashSet<int> _vegetation = new HashSet<int>();
        private int _errors;

        public readonly List<Vector3> Canopies = new List<Vector3>();
        public bool CollectCanopies = true;

        public byte Classify(in RaycastHit hit)
        {
            int id = hit.colliderInstanceID;
            if (!_byCollider.TryGetValue(id, out byte surface))
            {
                surface = Learn(hit);
                _byCollider[id] = surface;
            }
            if (surface != UseTerrainSampler) return surface;

            if (_terrains.TryGetValue(id, out var sampler) && sampler != null)
            {
                try
                {
                    return sampler.ClassAt(hit.point);
                }
                catch (Exception ex)
                {
                    Warn("terrain sample", ex);
                    _terrains[id] = null;
                }
            }
            return Surface.Grass;
        }

        public void AddTerrainTrees()
        {
            if (!CollectCanopies) return;
            try
            {
                TerrainSampler.AddTrees(Canopies);
            }
            catch (Exception ex)
            {
                Warn("terrain trees", ex);
            }
        }

        private byte Learn(RaycastHit hit)
        {
            try
            {
                var collider = hit.collider;
                if (collider == null) return Surface.Structure;

                var terrainCollider = collider.TryCast<TerrainCollider>();
                if (terrainCollider != null)
                {
                    TerrainSampler sampler = null;
                    try { sampler = TerrainSampler.For(terrainCollider); }
                    catch (Exception ex) { Warn("terrain", ex); }
                    _terrains[hit.colliderInstanceID] = sampler;
                    return UseTerrainSampler;
                }

                string names = NameChain(collider);
                if (Surface.IsVegetation(names))
                {
                    if (CollectCanopies && _vegetation.Add(hit.colliderInstanceID))
                    {
                        var bounds = collider.bounds;
                        float radius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), 1.8f, 7f);
                        Canopies.Add(new Vector3(bounds.center.x, radius, bounds.center.z));
                    }
                    return Surface.Grass;
                }

                var ballistic = collider.GetComponent<BaseBallistic>()?.TryCast<BallisticCollider>();
                if (ballistic != null)
                {
                    byte byMaterial = Surface.FromMaterial(ballistic.TypeOfMaterial);
                    if (byMaterial != Surface.None) return byMaterial;
                }

                byte byName = Surface.FromName(names);
                if (byName != Surface.None) return byName;

                string layer = LayerMask.LayerToName(collider.gameObject.layer) ?? "";
                if (layer.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0) return Surface.Grass;
                if (layer.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) return Surface.Water;
                return Surface.Structure;
            }
            catch (Exception ex)
            {
                Warn("classify", ex);
                return Surface.Structure;
            }
        }

        /// <summary>Names of the object and three parents, plus its material, lower case.</summary>
        internal static string NameChain(Collider collider)
        {
            var sb = new StringBuilder(96);
            var t = collider.transform;
            for (int i = 0; i < 4 && t != null; i++, t = t.parent)
            {
                sb.Append(t.name).Append('|');
            }
            var renderer = collider.GetComponent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null)
            {
                sb.Append(renderer.sharedMaterial.name);
            }
            return sb.ToString().ToLowerInvariant();
        }

        private void Warn(string what, Exception ex)
        {
            if (_errors++ < 5)
            {
                Plugin.Log.LogWarning($"Map detail ({what}) skipped: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
