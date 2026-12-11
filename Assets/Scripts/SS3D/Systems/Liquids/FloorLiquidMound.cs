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
    }
}
