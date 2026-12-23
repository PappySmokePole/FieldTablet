using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace FieldTablet
{
    /// <summary>Works out the playable area of a level from things the game already keeps lists of.</summary>
    internal static class MapBounds
    {
        public static bool Compute(GameWorld world, bool needExtracts, out float minX, out float minZ, out float maxX, out float maxZ, out float topY)
        {
            var xs = new List<float>(4096);
            var zs = new List<float>(4096);
            var ys = new List<float>(4096);
            int extracts = 0;

            void Add(Vector3 p)
            {
                if (float.IsNaN(p.x) || float.IsInfinity(p.x)) return;
                xs.Add(p.x);
                zs.Add(p.z);
                ys.Add(p.y);
            }

            try
            {
                // Loose loot and containers are spread over the whole playable area.
                foreach (var loot in world.LootList)
                {
                    var component = loot?.TryCast<Component>();
                    if (component != null) Add(component.transform.position);
                }
                var exfils = world.ExfiltrationController;
                if (exfils?.ExfiltrationPoints != null)
                {
                    foreach (var point in exfils.ExfiltrationPoints) if (point != null) { Add(point.transform.position); extracts++; }
                }
                if (exfils?.ScavExfiltrationPoints != null)
                {
                    foreach (var point in exfils.ScavExfiltrationPoints) if (point != null) Add(point.transform.position);
                }
                foreach (var player in world.AllAlivePlayersList)
                {
                    if (player != null) Add(player.Position);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("Map area: " + ex.Message);
            }

            // Extracts sit at the edges of the level, so without them the area comes out too small. On a slow
            // load they can still be missing here; the caller tries again a little later.
            if (xs.Count < 8 || (needExtracts && extracts == 0))
            {
                minX = minZ = maxX = maxZ = topY = 0f;
                return false;
            }

            xs.Sort();
            zs.Sort();
            ys.Sort();
            // Ignore the odd stray object far outside the level.
            minX = Percentile(xs, 0.003f);
            maxX = Percentile(xs, 0.997f);
            minZ = Percentile(zs, 0.003f);
            maxZ = Percentile(zs, 0.997f);

            float padX = Mathf.Max(40f, (maxX - minX) * 0.06f);
            float padZ = Mathf.Max(40f, (maxZ - minZ) * 0.06f);
            minX -= padX; maxX += padX;
            minZ -= padZ; maxZ += padZ;
            ClampSpan(ref minX, ref maxX, 2400f);
            ClampSpan(ref minZ, ref maxZ, 2400f);
            topY = ys[ys.Count - 1] + 120f;
            return true;
        }

        private static float Percentile(List<float> sorted, float q) =>
            sorted[Mathf.Clamp((int)(q * (sorted.Count - 1)), 0, sorted.Count - 1)];

        private static void ClampSpan(ref float min, ref float max, float maxSpan)
        {
            if (max - min <= maxSpan) return;
            float mid = (min + max) / 2f;
            min = mid - maxSpan / 2f;
            max = mid + maxSpan / 2f;
        }
    }
}
