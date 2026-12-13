using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Heat in and out of a turf cell, for things that trade heat with the room (HE pipes, the supermatter rig): built on
    /// <see cref="AtmosSimulation"/>'s own accessors so the simulation class doesn't grow.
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

        /// <summary>
        /// Adds <paramref name="joules"/> of heat to a cell's gas (negative takes it away). Does nothing
        /// to a vacuum, which has no gas to hold it.
        /// </summary>
        public static void AddHeat(this AtmosSimulation simulation, TileCoord coord, float joules)
        {
            if (joules == 0f
                || !simulation.TryGetCellHeat(coord, out float temperature, out float heatCapacity, out bool isVacuum)
                || isVacuum)
            {
                return;
            }

            simulation.SetTemperature(coord, Mathf.Max(0f, temperature + joules / heatCapacity));
        }

        public static void DebugAddHeat(this AtmosSimulation simulation, TileCoord coord, float deltaKelvin)
        {
            if (simulation.TryGetCellTemperature(coord, out float temperature))
                simulation.SetTemperature(coord, Mathf.Max(0f, temperature + deltaKelvin));
        }
    }
}
