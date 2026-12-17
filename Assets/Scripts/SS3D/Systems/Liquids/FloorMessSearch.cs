using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>Where a cleaning bot finds its work (bots.md §3).</summary>
    public static class FloorMessSearch
    {
        /// <summary>
        /// Server: true when the floor tile under <paramref name="point"/> has mess a cleaning bot takes (<see cref="FloorMess"/>),
        /// in its pool or in a mark on it, and is neither flooded nor burning.
        /// </summary>
        public static bool ServerHasMess(FloorLiquidSubSystem liquids, Vector3 point)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (!liquids.IsServerInitialized || catalog == null || kinds == null
                || !liquids.TryGetTiles(out FloorLiquidTiles tiles, out TileSubSystem tileSystem))
            {
                return false;
            }

            TileCoord tile = tileSystem.QueryService.WorldToTile(point);
            if (!tiles.HasFloor(tile))
            {
                return false;
            }

            IReadOnlyList<FloorLiquidTraits> traits = kinds.Traits;
            FloorLiquidMix mix = tiles.MixAt(tile);
            if (!FloorMess.Any(traits, mix) && (liquids.Marks == null || !liquids.Marks.HasMess(tile.Grid)))
            {
                return false;
            }

            return !FloorMess.Flooded(traits, mix, catalog.FilmLitres) && !FloorLiquidFlames.ServerIsInFire(point);
        }
    }
}
