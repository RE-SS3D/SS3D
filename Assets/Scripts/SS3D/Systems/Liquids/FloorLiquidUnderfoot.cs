using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>Which pool a foot lands in: a pool is drawn past its own tile, so the ones beside it count as far as they reach.</summary>
    internal static class FloorLiquidUnderfoot
    {
        // Liquid this far above or below a foot isn't under it.
        private const float FootHeight = 0.3f;

        /// <summary>The deepest pool that reaches <paramref name="foot"/>, on its own map, and how far it has dried.</summary>
        public static bool TryAt(FloorLiquidTiles tiles, FloorLiquidCatalog catalog, MapPoint foot, out FloorLiquidMix mix, out float dryness)
        {
            mix = default;
            dryness = 0f;
            TileCoord tile = foot.Tile;
            Vector3 point = foot.Position;
            float most = 0f;
            for (int dz = -1; dz <= 1; dz++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    TileCoord from = new(tile.MapId, tile.Grid + new Vector2Int(dx, dz));
                    if (!tiles.TryGetPool(from, out FloorLiquidPool pool) || pool.Litres <= most
                        || !FloorLiquidMound.Reaches(pool.Open, -dx, -dz) || Mathf.Abs(pool.FloorY - point.y) > FootHeight)
                    {
                        continue;
                    }

                    Vector2 centre = from.Grid + FloorLiquidMound.Centre(catalog, pool.Entry, pool.Litres, pool.Thickness, 0f);
                    float reach = FloorLiquidMound.Reach(catalog, pool.Litres, pool.Thickness);
                    if ((new Vector2(point.x, point.z) - centre).sqrMagnitude <= reach * reach)
                    {
                        most = pool.Litres;
                        mix = pool.Mix;
                        dryness = pool.Dryness;
                    }
                }
            }

            return most > 0f;
        }
    }
}
