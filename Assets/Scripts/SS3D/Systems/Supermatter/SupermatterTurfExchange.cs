using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// One crystal step against the turf grid: take 15% of the tile's gas, run the model on it, and give it
    /// all back with the waste (/tg/ process_atmos steps 2 and 5). The crystal and the balance tests share it.
    /// </summary>
    public sealed class SupermatterTurfExchange
    {
        private static readonly Vector2Int[] Cardinals = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        private readonly float[] _absorbed = new float[AtmosConstants.MaxGasTypes];
        private float _pendingSeconds;

        /// <summary>
        /// Runs a step for every <see cref="SupermatterConstants.StepSeconds"/> of atmos time that has passed,
        /// so a paused atmos holds the crystal. Returns how many steps ran.
        /// </summary>
        public int Advance(AtmosSimulation turf, TileCoord coord, SupermatterModel model, float deltaTime)
        {
            AddTime(deltaTime);
            int steps = 0;
            while (TryTakeStep())
            {
                Step(turf, coord, model);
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

        public void Step(AtmosSimulation turf, TileCoord coord, SupermatterModel model)
        {
            int gasCount = turf.GasTypeCount;
            System.Array.Clear(_absorbed, 0, _absorbed.Length);

            bool hasGasCell = turf.TryGetCellIndex(coord, out int cellIndex)
                && turf.CellMeta[cellIndex].State is not (AtmosCellState.Vacuum or AtmosCellState.Blocked);
            float temperature = hasGasCell ? turf.CellMeta[cellIndex].Temperature : AtmosConstants.SpaceTemperature;
            float pressure = hasGasCell ? turf.GetCellPressure(coord) : 0f;

            if (hasGasCell)
            {
                for (int id = 0; id < gasCount; id++)
                {
                    var gas = new GasId((ushort)id);
                    float available = turf.GetMoles(coord, gas);
                    if (available > 0f && turf.TryRemoveMoles(coord, gas, available * SupermatterConstants.AbsorptionRatio, out float removed, out _))
                        _absorbed[id] = removed;
                }
            }

            model.Step(_absorbed, gasCount, ref temperature, IsSpaced(turf, coord), pressure);

            if (!hasGasCell)
                return;

            for (int id = 0; id < gasCount; id++)
            {
                if (_absorbed[id] > 0f)
                    turf.TryAddMolesAtTemperature(coord, new GasId((ushort)id), _absorbed[id], temperature);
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
