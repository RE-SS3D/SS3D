using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// A turf cell's heat as something that trades with it reads it (HE pipes): built on <see cref="AtmosSimulation"/>'s own
    /// accessors so the simulation class doesn't grow. The heat itself moves through the ledger.
    /// </summary>
    public static class AtmosCellHeat
    {
        /// <summary>
        /// A cell's temperature and heat capacity (J/K), for something that trades heat with it.
        /// False for a cell this map doesn't simulate or one a wall fills.
        /// </summary>
        public static bool TryGetCellHeat(this AtmosSimulation simulation, TileCoord coord, out float temperature,
            out float heatCapacity, out bool isVacuum)
        {
            temperature = 0f;
            heatCapacity = 0f;
            isVacuum = false;
            if (!simulation.TryGetCellIndex(coord, out int cellIndex))
                return false;

            AtmosCellState state = simulation.GetCellState(cellIndex);
            if (state is AtmosCellState.Blocked)
                return false;

            simulation.TryGetCellTemperature(coord, out temperature);
            heatCapacity = simulation.GetCellHeatCapacity(cellIndex);
            isVacuum = state is AtmosCellState.Vacuum || heatCapacity <= 0f;
            return true;
        }
    }
}
