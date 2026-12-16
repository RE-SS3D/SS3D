using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// One crystal step against the turf grid: run the model on 15% of the tile's gas, then put what it changed into the tile,
    /// the waste gas and the heat, from the supermatter account of the exchange ledger (/tg/ process_atmos steps 2 and 5; /tg/
    /// takes the share out and gives it back, which comes to the same). The crystal and the balance tests share it.
    /// </summary>
    public sealed class SupermatterTurfExchange
    {
        private static readonly Vector2Int[] Cardinals = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        // Less waste than this (mol) isn't worth a transfer.
        private const float LeastWasteMoles = 1e-6f;

        private readonly float[] _absorbed = new float[AtmosConstants.MaxGasTypes];
        private float _pendingSeconds;

        /// <summary>
        /// Runs a step for every <see cref="SupermatterConstants.StepSeconds"/> of atmos time that has passed,
        /// so a paused atmos holds the crystal. Returns how many steps ran.
        /// </summary>
        public int Advance(AtmosLedgerSite cells, TileCoord coord, SupermatterModel model, float deltaTime)
        {
            AddTime(deltaTime);
            int steps = 0;
            while (TryTakeStep())
            {
                Step(cells, coord, model);
                steps++;
            }

            return steps;
        }

        /// <summary>Banks atmos time; <see cref="TryTakeStep"/> spends it a step at a time.</summary>
        public void AddTime(float deltaTime) => _pendingSeconds += deltaTime;

        /// <summary>True, and spends a step's time, when a step is due.</summary>
        public bool TryTakeStep()
        {
            if (_pendingSeconds < SupermatterConstants.StepSeconds)
                return false;

            _pendingSeconds -= SupermatterConstants.StepSeconds;
            return true;
        }

        public void Step(AtmosLedgerSite cells, TileCoord coord, SupermatterModel model)
        {
            AtmosSimulation turf = cells.Simulation;
            int gasCount = turf.GasTypeCount;
            System.Array.Clear(_absorbed, 0, _absorbed.Length);

            bool hasGasCell = turf.TryGetCellIndex(coord, out int cellIndex)
                && turf.CellMeta[cellIndex].State is not (AtmosCellState.Vacuum or AtmosCellState.Blocked);
            float temperature = hasGasCell ? turf.CellMeta[cellIndex].Temperature : AtmosConstants.SpaceTemperature;
            float pressure = hasGasCell ? turf.GetCellPressure(coord) : 0f;

            float absorbedCapacity = 0f;
            for (int id = 0; hasGasCell && id < gasCount; id++)
            {
                _absorbed[id] = turf.GetMoles(coord, new GasId((ushort)id)) * SupermatterConstants.AbsorptionRatio;
                absorbedCapacity += _absorbed[id] * cells.SpecificHeat(id);
            }

            float before = temperature;
            model.Step(_absorbed, gasCount, ref temperature, IsSpaced(turf, coord), pressure);

            if (!hasGasCell)
                return;

            // The model only ever adds gas: what it holds past the share it took in is waste.
            for (int id = 0; id < gasCount; id++)
                _absorbed[id] -= turf.GetMoles(coord, new GasId((ushort)id)) * SupermatterConstants.AbsorptionRatio;

            cells.AddHeatNow(coord, (temperature - before) * absorbedCapacity, MatterAccount.Supermatter);
            for (int id = 0; id < gasCount; id++)
            {
                if (_absorbed[id] > LeastWasteMoles)
                    cells.GiveGasNow(coord, new GasId((ushort)id), _absorbed[id], temperature, MatterAccount.Supermatter);
            }
        }

        /// <summary>
        /// /tg/: the crystal's tile or an open neighbour is space. Here that's a cell with no floor, or one
        /// past the simulated map; a wall next to it is not.
        /// </summary>
        public static bool IsSpaced(AtmosSimulation turf, TileCoord coord)
        {
            if (IsSpace(turf, coord))
                return true;

            foreach (Vector2Int step in Cardinals)
            {
                if (IsSpace(turf, new TileCoord(coord.MapId, coord.Grid.x + step.x, coord.Grid.y + step.y)))
                    return true;
            }

            return false;
        }

        private static bool IsSpace(AtmosSimulation turf, TileCoord coord) =>
            !turf.TryGetCellIndex(coord, out int index) || turf.CellMeta[index].State is AtmosCellState.Vacuum;
    }
}
