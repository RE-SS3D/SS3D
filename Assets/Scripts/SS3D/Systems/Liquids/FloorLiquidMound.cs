using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// How the liquid on one tile lies: a mound round where it came in, as wide as its litres cover. The view draws it so,
    /// and the server asks it what a foot lands in, so both agree on where a pool ends.
    /// </summary>
    internal static class FloorLiquidMound
    {
        /// <summary>Metres from its middle to its edge. <paramref name="thickness"/> is the mix's, in times the catalog's.</summary>
        public static float Reach(FloorLiquidCatalog catalog, float litres, float thickness)
        {
            float covered = litres * 0.001f / Mathf.Max(catalog.Thickness * thickness, 0.0001f);
            return Mathf.Min(Mathf.Sqrt(covered / Mathf.PI), catalog.MostReach);
        }

        /// <summary>
        /// Metres it stands over its thin mound: liquid a tile holds over its film (what it keeps without running on) raises it,
        /// so a fresh spill stands tall until it runs out and a closed room fills up.
        /// </summary>
        public static float Level(FloorLiquidCatalog catalog, float litres, float thickness)
        {
            float over = litres - catalog.FilmLitres * thickness;
            return over > 0f ? Mathf.Min(over * catalog.LevelPerLitre, catalog.MostLevel) : 0f;
        }

        /// <summary>
        /// Its middle, in metres from the tile's: where it came in, drifting toward the tile's middle as the tile fills, unless
        /// wind drives it (<paramref name="driven"/>, 0 to 1).
        /// </summary>
        public static Vector2 Centre(FloorLiquidCatalog catalog, Vector2 entry, float litres, float thickness, float driven)
        {
            float full = Mathf.Clamp01(litres / Mathf.Max(catalog.FilmLitres * thickness, 0.01f)) * (1f - driven);
            return entry * (1f - 0.5f * full);
        }

        /// <summary>
        /// Whether liquid on a tile open to <paramref name="open"/> may lie on the tile (dx, dz) from it: itself, a side it is
        /// open to, or a corner between two such sides.
        /// </summary>
        public static bool Reaches(byte open, int dx, int dz)
        {
            if (dx < -1 || dx > 1 || dz < -1 || dz > 1)
            {
                return false;
            }

            bool alongX = dx == 0 || (open & (dx > 0 ? 2 : 8)) != 0;
            bool alongZ = dz == 0 || (open & (dz > 0 ? 1 : 4)) != 0;
            return alongX && alongZ;
        }

        /// <summary>
        /// As <see cref="Reaches(byte,int,int)"/>, and a corner tile also round either tile beside it: through the tile
        /// along X (<paramref name="besideX"/> its open sides) or along Z (<paramref name="besideZ"/>). So liquid in a room
        /// reaches into a doorway beside the tile in front of it, and its level runs on through the doorway without a step.
        /// </summary>
        public static bool Reaches(byte open, byte besideX, byte besideZ, int dx, int dz)
        {
            if (Reaches(open, dx, dz))
            {
                return true;
            }

            if (dx == 0 || dz == 0 || dx < -1 || dx > 1 || dz < -1 || dz > 1)
            {
                return false;
            }

            int sideX = dx > 0 ? 2 : 8;
            int sideZ = dz > 0 ? 1 : 4;
            return ((open & sideX) != 0 && (besideX & sideZ) != 0) || ((open & sideZ) != 0 && (besideZ & sideX) != 0);
        }
    }
}
