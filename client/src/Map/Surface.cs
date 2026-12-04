using System;
using EFT.Ballistics;

namespace FieldTablet
{
    /// <summary>Surface classes used to colour the map.</summary>
    internal static class Surface
    {
        public const byte None = 0;
        public const byte Grass = 1;
        public const byte Dirt = 2;
        public const byte Road = 3;
        public const byte Paved = 4;
        public const byte Rock = 5;
        public const byte Structure = 6;
        public const byte Water = 7;
        public const byte Snow = 8;

        public static bool IsGround(byte c) => c == Grass || c == Dirt || c == Rock || c == Snow;

        public static byte FromMaterial(MaterialType material)
        {
            switch (material)
            {
                case MaterialType.None: return None;
                case MaterialType.Asphalt: return Road;
                case MaterialType.Concrete:
                case MaterialType.Tile: return Paved;
                case MaterialType.GrassHigh:
                case MaterialType.GrassLow:
                case MaterialType.SoilForest: return Grass;
                case MaterialType.Gravel:
                case MaterialType.Mud:
                case MaterialType.Pebbles:
                case MaterialType.Soil: return Dirt;
                case MaterialType.Stone: return Rock;
                case MaterialType.Water:
                case MaterialType.WaterPuddle:
                case MaterialType.Swamp: return Water;
                case MaterialType.Snow: return Snow;
                default: return Structure;
            }
        }

        public static byte FromSound(BaseBallistic.ESurfaceSound sound)
        {
            switch (sound)
            {
                case BaseBallistic.ESurfaceSound.Asphalt: return Road;
                case BaseBallistic.ESurfaceSound.Concrete:
                case BaseBallistic.ESurfaceSound.Slate:
                case BaseBallistic.ESurfaceSound.Tile: return Paved;
                case BaseBallistic.ESurfaceSound.Grass: return Grass;
                case BaseBallistic.ESurfaceSound.Soil:
                case BaseBallistic.ESurfaceSound.Gravel:
                case BaseBallistic.ESurfaceSound.Puddle: return Dirt;
                case BaseBallistic.ESurfaceSound.Swamp: return Water;
                case BaseBallistic.ESurfaceSound.Snow: return Snow;
                default: return Structure;
            }
        }

        /// <summary>Guess from object, texture and material names (lower case).</summary>
        public static byte FromName(string lowerName)
        {
            if (string.IsNullOrEmpty(lowerName)) return None;
            if (Has(lowerName, "water", "river", "lake", "pond", "ocean", "swamp")) return Water;
            if (Has(lowerName, "asphalt", "road", "tarmac", "highway", "street", "parking", "crosswalk")) return Road;
            if (Has(lowerName, "concrete", "pavement", "sidewalk", "tile", "plaza", "curb", "slab")) return Paved;
            if (Has(lowerName, "rock", "cliff", "stone", "boulder", "scree")) return Rock;
            if (Has(lowerName, "snow", "ice")) return Snow;
            if (Has(lowerName, "dirt", "mud", "sand", "gravel", "soil", "path", "trail", "track", "dust")) return Dirt;
            if (Has(lowerName, "grass", "moss", "meadow", "field", "forest", "leaves", "needle", "ground", "terrain", "landscape")) return Grass;
            return None;
        }

        public static bool IsVegetation(string lowerName)
        {
            if (string.IsNullOrEmpty(lowerName)) return false;
            // "street" contains "tree".
            return Has(lowerName.Replace("street", ""),
                "tree", "pine", "spruce", "fir_", "birch", "oak", "aspen", "bush", "shrub", "foliage", "veget", "hedge", "conifer");
        }

        private static bool Has(string s, params string[] words)
        {
            foreach (var word in words)
            {
                if (s.IndexOf(word, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }
    }
}
