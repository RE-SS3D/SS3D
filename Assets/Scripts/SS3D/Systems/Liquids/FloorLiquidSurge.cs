using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// A lot of liquid spreads faster, on the server (owner, 2026-12-13: a flooded room let out crept out as a slow wall).
    /// While the deepest tile holds <see cref="FloorLiquidCatalog.FastSpreadLitres"/> over its film, every tile on the move
    /// spreads again in the same step, the front of the flood too; twice that, a third time, and so on up to
    /// <see cref="FloorLiquidCatalog.MostSpreads"/>. So a flooded room let out runs out as a wave.
    /// </summary>
    internal static class FloorLiquidSurge
    {
        private static readonly List<TileCoord> Coords = new();

        /// <summary>After the step: the extra spreads, as deep as the deepest tile stands.</summary>
        public static void Spread(FloorLiquidTiles tiles)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || catalog.FastSpreadLitres <= 0f || tiles.IsSettled)
            {
                return;
            }

            float deepest = 0f;
            tiles.CopyCoords(Coords);
            foreach (TileCoord coord in Coords)
            {
                if (tiles.TryGetPool(coord, out FloorLiquidPool pool))
                {
                    deepest = Mathf.Max(deepest, pool.Litres - pool.Thickness * catalog.FilmLitres);
                }
            }

            int spreads = Mathf.Min(1 + Mathf.FloorToInt(deepest / catalog.FastSpreadLitres), catalog.MostSpreads);
            for (int spread = 1; spread < spreads; spread++)
            {
                if (!tiles.Step(true))
                {
                    return;
                }
            }
        }
    }
}
