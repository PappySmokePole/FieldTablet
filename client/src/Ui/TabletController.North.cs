using UnityEngine;

namespace FieldTablet
{
    /// <summary>
    /// North at the top. The game's world axes don't point north on most maps, so the map view is turned in
    /// quarter turns per location (same as the community map site tarkov.dev): most outdoor maps are turned half
    /// way round, Factory a quarter turn, Labs and the Labyrinth three quarters. The turn is fixed per raid.
    /// </summary>
    internal sealed partial class TabletController
    {
        /// <summary>Quarter turns (0-3) from the game's world axes to the north-up map.</summary>
        private int _mapTurn;

        /// <summary>Tint for map pictures (the minimap draws its map see-through).</summary>
        private Color _mapTint = Color.white;

        /// <summary>Degrees to take off a world heading to get the direction on the north-up map.</summary>
        private float MapTurnDegrees => _mapTurn * 90f;

        internal static int NorthTurn(string location)
        {
            string id = (location ?? "").ToLowerInvariant();
            if (id.StartsWith("factory4")) return 1;
            if (id == "laboratory" || id == "labyrinth") return 3;
            return 2; // every outdoor map, and the best guess for maps from other mods
        }

        /// <summary>World offset (east-west x, z) to map offset (right, up).</summary>
        private static Vector2 Turn(float dx, float dz, int turn)
        {
            switch (turn & 3)
            {
                case 1: return new Vector2(-dz, dx);
                case 2: return new Vector2(-dx, -dz);
                case 3: return new Vector2(dz, -dx);
                default: return new Vector2(dx, dz);
            }
        }

        /// <summary>Map offset (right, up) back to world offset (x, z).</summary>
        private static Vector2 Unturn(float right, float up, int turn)
        {
            switch (turn & 3)
            {
                case 1: return new Vector2(up, -right);
                case 2: return new Vector2(-right, -up);
                case 3: return new Vector2(-up, right);
                default: return new Vector2(right, up);
            }
        }

        /// <summary>How wide and tall a world area is on the turned map, in metres.</summary>
        private Vector2 TurnedSize(float sizeX, float sizeZ) => (_mapTurn & 1) == 1 ? new Vector2(sizeZ, sizeX) : new Vector2(sizeX, sizeZ);

        /// <summary>
        /// Draws a picture that covers a world rectangle, only the part inside the view. <paramref name="textureTurn"/>
        /// is the turn already baked into the picture (0 = pixels follow world x/z); the rest is done with texture
        /// coordinates, so a half turn costs nothing. Quarter-turn maps have the turn baked in when they are made.
        /// </summary>
        private void DrawWorldImage(Rect view, Texture texture, int textureTurn, float minX, float minZ, float sizeX, float sizeZ)
        {
            // The world rectangle on screen.
            var a = W2S(view, new Vector3(minX, 0f, minZ));
            var b = W2S(view, new Vector3(minX + sizeX, 0f, minZ + sizeZ));
            var full = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            var shown = Rect.MinMaxRect(Mathf.Max(full.xMin, 0f), Mathf.Max(full.yMin, 0f), Mathf.Min(full.xMax, view.width), Mathf.Min(full.yMax, view.height));
            if (shown.width <= 0f || shown.height <= 0f) return;

            // Texture coordinates at the bottom-left and top-right corners of what is shown.
            var bottomLeft = TextureUv(S2W(view, new Vector2(shown.xMin, shown.yMax), null), textureTurn, minX, minZ, sizeX, sizeZ);
            var topRight = TextureUv(S2W(view, new Vector2(shown.xMax, shown.yMin), null), textureTurn, minX, minZ, sizeX, sizeZ);
            Gfx.ImageUv(shown, texture, new Rect(bottomLeft.x, bottomLeft.y, topRight.x - bottomLeft.x, topRight.y - bottomLeft.y), _mapTint);
        }

        /// <summary>Where a world point is on a picture of a world rectangle that was itself turned by <paramref name="textureTurn"/>.</summary>
        private static Vector2 TextureUv(Vector3 world, int textureTurn, float minX, float minZ, float sizeX, float sizeZ)
        {
            float u = (world.x - minX) / sizeX, v = (world.z - minZ) / sizeZ;
            switch (textureTurn & 3)
            {
                case 1: return new Vector2(1f - v, u);
                case 2: return new Vector2(1f - u, 1f - v);
                case 3: return new Vector2(v, 1f - u);
                default: return new Vector2(u, v);
            }
        }
    }
}
