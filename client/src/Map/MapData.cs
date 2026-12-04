using UnityEngine;

namespace FieldTablet
{
    /// <summary>A drawn map: the texture plus the ground height under every pixel (for placing markers in 3D).</summary>
    internal sealed class MapData
    {
        public Texture2D Texture;
        public float MinX, MinZ, SizeX, SizeZ;
        public int Width, Height;
        public float[] Heights;

        /// <summary>Set for single-floor maps (Labs, Factory): rays start just under this height.</summary>
        public float? Ceiling;

        /// <summary>How far below the start height rays may hit (null: the map's default).</summary>
        public float? Depth;

        /// <summary>Upper limit for the per-frame ray budget, so small background drawings stay gentle.</summary>
        public float BudgetCapMs = float.MaxValue;

        /// <summary>Pixels with no ground under them stay see-through (floor drawings over the normal map).</summary>
        public bool Transparent;

        /// <summary>
        /// Floor drawings: the normal map underneath. Only pixels with a roof above the start height (the normal
        /// map is higher there) are drawn, so the drawing covers buildings and leaves the outdoors to the normal map.
        /// Rays start below walls' tops, so wall pixels are found by checking what the start point is inside.
        /// </summary>
        public MapData Cover;

        /// <summary>Called once with the finished pixels, so the drawing can be saved.</summary>
        public System.Action<Color32[]> OnDrawn;

        public bool Ready;
        public bool Failed;
        public float Progress;

        public Vector2 WorldToUv(Vector3 p) => new Vector2((p.x - MinX) / SizeX, (p.z - MinZ) / SizeZ);

        /// <summary>Ground height at a map position, looking a few pixels around when the exact pixel has no ground.</summary>
        public float HeightAt(Vector2 uv) => TryHeightAt(uv, out float h) ? h : 0f;

        /// <summary>Ground height at a map position; false when the position is outside or has no ground near it.</summary>
        public bool TryHeightAt(Vector2 uv, out float height)
        {
            height = 0f;
            if (Heights == null || uv.x < 0f || uv.y < 0f || uv.x > 1f || uv.y > 1f) return false;
            int cx = Mathf.Clamp((int)(uv.x * Width), 0, Width - 1);
            int cy = Mathf.Clamp((int)(uv.y * Height), 0, Height - 1);
            for (int ring = 0; ring < 4; ring++)
            {
                for (int dy = -ring; dy <= ring; dy++)
                {
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        int x = cx + dx, y = cy + dy;
                        if (x < 0 || y < 0 || x >= Width || y >= Height) continue;
                        float h = Heights[y * Width + x];
                        if (float.IsNaN(h)) continue;
                        height = h;
                        return true;
                    }
                }
            }
            return false;
        }

        public void Destroy()
        {
            if (Texture != null) Object.Destroy(Texture);
            Texture = null;
            Heights = null;
        }
    }
}
