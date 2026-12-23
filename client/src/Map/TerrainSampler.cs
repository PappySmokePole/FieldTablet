using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// Reads which texture layer (grass, dirt, road...) is painted strongest at a point on a Unity terrain.
    /// Splat data is read in 32x32 blocks and cached, since rays hit neighbouring points in order.
    /// </summary>
    internal sealed class TerrainSampler
    {
        private const int Block = 32;

        private readonly TerrainData _data;
        private readonly Vector3 _origin;
        private readonly Vector3 _size;
        private readonly int _resolution;
        private readonly int _layers;
        private readonly byte[] _layerSurface;
        private readonly Dictionary<int, byte[]> _blocks = new Dictionary<int, byte[]>();

        private TerrainSampler(TerrainData data, Vector3 origin, byte[] layerSurface)
        {
            _data = data;
            _origin = origin;
            _size = data.size;
            _resolution = data.alphamapResolution;
            _layers = data.alphamapLayers;
            _layerSurface = layerSurface;
        }

        public static TerrainSampler For(TerrainCollider collider)
        {
            var terrain = collider.GetComponent<Terrain>();
            var data = terrain != null ? terrain.terrainData : collider.terrainData;
            if (data == null) return null;

            // Name each painted layer: by texture name first, then by the footstep sound the game gives it.
            int layers = data.alphamapLayers;
            var surfaces = new byte[Mathf.Max(1, layers)];
            Il2CppStructArray<BaseBallistic.ESurfaceSound> sounds = null;
            try { sounds = collider.GetComponent<TerrainBallistic>()?.TerrainMaterials; } catch { /* optional */ }
            Il2CppReferenceArray<TerrainLayer> terrainLayers = null;
            try { terrainLayers = data.terrainLayers; } catch { /* optional */ }

            for (int i = 0; i < surfaces.Length; i++)
            {
                byte byName = Surface.None;
                if (terrainLayers != null && i < terrainLayers.Length && terrainLayers[i] != null)
                {
                    var layer = terrainLayers[i];
                    string texture = layer.diffuseTexture != null ? layer.diffuseTexture.name : "";
                    byName = Surface.FromName((layer.name + "|" + texture).ToLowerInvariant());
                }
                byte bySound = sounds != null && i < sounds.Length ? Surface.FromSound(sounds[i]) : Surface.None;
                surfaces[i] = byName != Surface.None ? byName
                    : bySound == Surface.None || bySound == Surface.Structure ? Surface.Grass
                    : bySound;
            }

            var origin = (terrain != null ? terrain.transform : collider.transform).position;
            return new TerrainSampler(data, origin, surfaces);
        }

        public byte ClassAt(Vector3 p)
        {
            if (_layers <= 1 || _resolution <= 0) return _layerSurface[0];

            int x = Mathf.Clamp((int)((p.x - _origin.x) / _size.x * (_resolution - 1) + 0.5f), 0, _resolution - 1);
            int z = Mathf.Clamp((int)((p.z - _origin.z) / _size.z * (_resolution - 1) + 0.5f), 0, _resolution - 1);
            int bx = x / Block, bz = z / Block;
            int key = bz * 4096 + bx;
            if (!_blocks.TryGetValue(key, out var block))
            {
                block = ReadBlock(bx * Block, bz * Block);
                _blocks[key] = block;
            }
            return block[(z - bz * Block) * Block + (x - bx * Block)];
        }

        private unsafe byte[] ReadBlock(int x0, int z0)
        {
            int w = Mathf.Min(Block, _resolution - x0);
            int h = Mathf.Min(Block, _resolution - z0);
            // The game hands back a [z, x, layer] array that C# can't index: read its values directly. They follow the
            // 32-byte array header in one run.
            var array = _data.GetAlphamaps(x0, z0, w, h);
            float* weights = (float*)(array.Pointer + 32);
            var block = new byte[Block * Block];
            for (int z = 0; z < h; z++)
            {
                for (int x = 0; x < w; x++)
                {
                    int strongest = 0;
                    float best = -1f;
                    for (int layer = 0; layer < _layers; layer++)
                    {
                        float weight = weights[(z * w + x) * _layers + layer];
                        if (weight > best)
                        {
                            best = weight;
                            strongest = layer;
                        }
                    }
                    block[z * Block + x] = strongest < _layerSurface.Length ? _layerSurface[strongest] : Surface.Grass;
                }
            }
            GC.KeepAlive(array);
            return block;
        }

        /// <summary>Trees painted on terrains (they have no colliders the rays could find).</summary>
        public static void AddTrees(List<Vector3> canopies)
        {
            const int maxTrees = 200000;
            int added = 0;
            foreach (var terrain in Terrain.activeTerrains)
            {
                var data = terrain != null ? terrain.terrainData : null;
                if (data == null) continue;
                var origin = terrain.transform.position;
                var size = data.size;
                foreach (var tree in data.treeInstances)
                {
                    var p = origin + Vector3.Scale(tree.position, size);
                    canopies.Add(new Vector3(p.x, Mathf.Clamp(2.4f * tree.widthScale, 1.5f, 7f), p.z));
                    if (++added > maxTrees) return;
                }
            }
        }
    }
}
