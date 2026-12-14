using UnityEngine;

namespace FieldTablet
{
    /// <summary>A drawn map: the texture plus the ground height under every pixel (for placing markers in 3D).</summary>
    internal sealed class MapData
    {
        public Texture2D Texture;

        /// <summary>Quarter turns baked into <see cref="Texture"/> (north-up on Factory and Labs); 0 = pixels follow world x/z.</summary>
        public int TextureTurn;
        public float MinX, MinZ, SizeX, SizeZ;
        public int Width, Height;
        public float[] Heights;

        /// <summary>Set for single-floor maps (Labs, Factory): rays start just under this height.</summary>
        public float? Ceiling;

        public bool Ready;
        public bool Failed;
        public float Progress;

        public Vector2 WorldToUv(Vector3 p) => new Vector2((p.x - MinX) / SizeX, (p.z - MinZ) / SizeZ);

        /// <summary>Ground height at a map position, looking a few pixels around when the exact pixel has no ground.</summary>
        public float HeightAt(Vector2 uv)
        {
            if (Heights == null) return 0f;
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
                        if (!float.IsNaN(h)) return h;
                    }
                }
            }
            return 0f;
        }

        public void Destroy()
        {
            if (Texture != null) Object.Destroy(Texture);
            Texture = null;
            Heights = null;
        }
    }
}
