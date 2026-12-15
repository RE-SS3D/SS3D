using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Floor heat goes back (2026-12_matter-model.md Decision 77): on the exchange stage each wet tile posts a heat link with
    /// its cell's air, which the ledger solves exactly for the two of them, so a hot spill warms its room, a flood soaks up a
    /// fire's heat, and thin air takes the water's temperature rather than freezing it. It replaces the tile's one-way follow
    /// (<see cref="FloorLiquidTileHeat.Follow"/>), which the floor keeps only where no ledger is bound.
    /// </summary>
    internal static class FloorLiquidAirLink
    {
        // A vacuum cell holds only atmos's floor heat capacity (1.27 J/K): no air to pass heat over the liquid.
        private const float LeastAirCapacity = 2f;

        // Closer than this there is nothing to trade, and a link would keep the cell's air awake every tick.
        private const float LeastGap = 0.05f;

        private static readonly List<TileCoord> Wet = new();

        /// <summary>Posts every wet tile's link with its air for <paramref name="seconds"/>; returns how many it posted.</summary>
        public static int Post(MatterLedger ledger, FloorLiquidTiles tiles, ICellAir air, float seconds)
        {
            if (ledger == null || tiles == null || air == null)
            {
                return 0;
            }

            int posted = 0;
            tiles.CopyCoords(Wet);
            foreach (TileCoord coord in Wet)
            {
                var world = new Vector3(coord.Grid.x, 0.5f, coord.Grid.y);
                if (!tiles.TryCellOf(coord, out int cell) || !air.TryGetSite(world, out MatterSite site)
                    || !ledger.TryGetHeat(site, out float airKelvin, out float capacity) || capacity < LeastAirCapacity
                    || !tiles.TryGetHeat(cell, out float kelvin, out _) || Mathf.Abs(kelvin - airKelvin) < LeastGap)
                {
                    continue;
                }

                ledger.PostHeatLink(MatterSite.Floor(cell), site, FloorLiquidTileHeat.Conductance, seconds);
                posted++;
            }

            return posted;
        }
    }
}
