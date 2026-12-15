using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Atmos's cell index as floor liquid sees it (<see cref="IFloorLiquidGrid"/>), through the simulation's public members
    /// only: atmos gains no line for liquids (2026-12_matter-model.md, Decision 46). A cell's index is its chunk's place in
    /// <see cref="AtmosSimulation.Chunks"/> times <see cref="AtmosConstants.CellsPerChunk"/>, plus its row and column there.
    /// </summary>
    public sealed class AtmosFloorLiquidGrid : IFloorLiquidGrid
    {
        private readonly AtmosSimulation _simulation;
        private readonly AtmosCellAir _air;

        /// <param name="air">Reads a cell's air; null where nothing has heat (the grid then has no air anywhere).</param>
        public AtmosFloorLiquidGrid(AtmosSimulation simulation, AtmosCellAir air)
        {
            _simulation = simulation;
            _air = air;
        }

        public object Source => _simulation;

        /// <summary>
        /// The grid on atmos's simulation as it is now (2026-12_matter-model.md, Decision 46): <paramref name="current"/> while
        /// it is still on it, a new one for a new simulation, null while there is none. Server only.
        /// </summary>
        public static AtmosFloorLiquidGrid OnCurrent(AtmosFloorLiquidGrid current)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
            {
                return null;
            }

            if (current != null && current._simulation == atmos.Simulation)
            {
                return current;
            }

            AtmosCellAir air = SubSystems.TryGet(out SubstancesSubSystem substances) ? substances.CellAir as AtmosCellAir : null;
            return new AtmosFloorLiquidGrid(atmos.Simulation, air != null && air.Simulation == atmos.Simulation ? air : null);
        }

        public int CellCount => _simulation.CellCount;

        public bool TryGetIndex(TileCoord coord, out int cell) => _simulation.TryGetCellIndex(coord, out cell);

        public TileCoord CoordOf(int cell)
        {
            TileChunkRef chunk = _simulation.Chunks[cell / AtmosConstants.CellsPerChunk];
            int local = cell % AtmosConstants.CellsPerChunk;
            return new TileCoord(chunk.MapId,
                chunk.ChunkKey.x * AtmosConstants.ChunkSize + local % AtmosConstants.ChunkSize,
                chunk.ChunkKey.y * AtmosConstants.ChunkSize + local / AtmosConstants.ChunkSize);
        }

        public int Beside(int cell, int side) =>
            _simulation.TryGetCellIndex(FloorLiquidTiles.Beside(CoordOf(cell), side), out int next) ? next : -1;

        public Vector2 WindAt(int cell)
        {
            Vector3 wind = AtmosWind.SampleCell(_simulation, cell);
            return new Vector2(wind.x, wind.z);
        }

        public void FillWind(NativeList<int> cells, NativeArray<Vector2> wind)
        {
            new WindJob
            {
                Cells = cells.AsArray(),
                Meta = _simulation.CellMeta,
                Flows = _simulation.EdgeFlow,
                Neighbours = _simulation.Neighbours,
                Moles = _simulation.MolesRead,
                GasTypes = _simulation.GasTypeCount,
                Wind = wind,
            }.Run();
        }

        public bool TryGetAir(int cell, out float kelvin, out float heatCapacity)
        {
            if (_air == null)
            {
                kelvin = 0f;
                heatCapacity = 0f;
                return false;
            }

            return _air.TryGetAir(CoordOf(cell), out kelvin, out heatCapacity);
        }

        // AtmosWind.SampleCell over the last finished atmos tick, in Burst (2026-12_matter-model.md, Decision 49).
        [BurstCompile]
        private struct WindJob : IJob
        {
            private const float StationCellMoles = AtmosConstants.StationOxygenMoles + AtmosConstants.StationNitrogenMoles;

            [ReadOnly] public NativeArray<int> Cells;
            public NativeArray<AtmosCellMeta>.ReadOnly Meta;
            public NativeArray<AtmosEdgeFlow>.ReadOnly Flows;
            public NativeArray<AtmosNeighbours>.ReadOnly Neighbours;
            public NativeArray<float>.ReadOnly Moles;
            public int GasTypes;
            public NativeArray<Vector2> Wind;

            public void Execute()
            {
                for (int i = 0; i < Cells.Length; i++)
                {
                    int cell = Cells[i];
                    AtmosCellMeta meta = Meta[cell];
                    if (meta.State == AtmosCellState.Blocked || meta.State == AtmosCellState.Vacuum)
                    {
                        Wind[cell] = Vector2.zero;
                        continue;
                    }

                    AtmosEdgeFlow own = Flows[cell];
                    AtmosNeighbours neighbours = Neighbours[cell];
                    int south = neighbours.Get(2);
                    int west = neighbours.Get(3);
                    float north = own.North + (south >= 0 ? Flows[south].North : 0f);
                    float east = own.East + (west >= 0 ? Flows[west].East : 0f);

                    float moles = 0f;
                    int first = cell * AtmosConstants.MaxGasTypes;
                    for (int gas = 0; gas < GasTypes; gas++)
                    {
                        moles += Moles[first + gas];
                    }

                    float density = Mathf.Max(moles, AtmosWind.MinDensityMoles);
                    float push = Mathf.Sqrt(Mathf.Min(moles / StationCellMoles, 1f));
                    Wind[cell] = Vector2.ClampMagnitude(new Vector2(east, north) * (0.5f * AtmosWind.AirSpeedGain * push / density), AtmosWind.MaxSpeed);
                }
            }
        }
    }
}
