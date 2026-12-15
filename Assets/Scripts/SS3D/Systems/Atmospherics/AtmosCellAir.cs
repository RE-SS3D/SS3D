using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// A cell's air as a container sees it (<see cref="ICellAir"/>), by tile. Atmos and containers both count heat in joules
    /// (2026-12_matter-model.md, Decision 62), so a joule a beaker loses is a joule the cell gains.
    /// </summary>
    public sealed class AtmosCellAir : ICellAir
    {
        // A cell holding less than this many J/K (a near vacuum) takes no heat: it would swing wildly on a beaker.
        private const float MinimumHeatCapacity = 1.2673513f;

        // The coldest a cell gets by having heat taken from it.
        private const float CosmicBackgroundTemperature = 2.7f;

        private readonly AtmosSimulation _simulation;
        private readonly ITileQueryService _query;
        private readonly ReagentRegistry _registry;
        private readonly float[] _specificHeats;

        /// <param name="query">Finds the tile under a world position; null where only tile coordinates are used (tests).</param>
        public AtmosCellAir(AtmosSimulation simulation, ITileQueryService query, ReagentRegistry registry, float[] specificHeats)
        {
            _simulation = simulation;
            _query = query;
            _registry = registry;
            _specificHeats = specificHeats;
        }

        public AtmosSimulation Simulation => _simulation;

        public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
        {
            kelvin = 0f;
            heatCapacity = 0f;
            return TryGetTile(world, out TileCoord coord) && TryGetAir(coord, out kelvin, out heatCapacity);
        }

        public bool TryAddHeat(Vector3 world, float joules) => TryGetTile(world, out TileCoord coord) && TryAddHeat(coord, joules);

        public bool TryAddGas(Vector3 world, ushort reagent, float moles, float kelvin) =>
            TryGetTile(world, out TileCoord coord) && TryAddGas(coord, reagent, moles, kelvin);

        public void ExposeFlame(Vector3 world, float kelvin)
        {
            if (TryGetTile(world, out TileCoord coord))
                ExposeFlame(coord, kelvin);
        }

        /// <summary>A cell's temperature and its heat capacity in J/K; false where there is no cell or no gas in it.</summary>
        public bool TryGetAir(TileCoord coord, out float kelvin, out float heatCapacity)
        {
            heatCapacity = 0f;
            if (_simulation == null || !_simulation.TryGetCellTemperature(coord, out kelvin))
            {
                kelvin = 0f;
                return false;
            }

            float capacity = HeatCapacity(coord);
            if (capacity <= MinimumHeatCapacity)
                return false;

            heatCapacity = capacity;
            return true;
        }

        /// <summary>Puts <paramref name="joules"/> into a cell's air; false where it holds no gas to take it.</summary>
        public bool TryAddHeat(TileCoord coord, float joules)
        {
            if (_simulation == null || !_simulation.TryGetCellTemperature(coord, out float kelvin))
                return false;

            float capacity = HeatCapacity(coord);
            if (capacity <= MinimumHeatCapacity)
                return false;

            _simulation.SetTemperature(coord, Mathf.Max(CosmicBackgroundTemperature, kelvin + joules / capacity));
            return true;
        }

        /// <summary>Releases a reagent's gas form into a cell; false for one atmos doesn't carry.</summary>
        public bool TryAddGas(TileCoord coord, ushort reagent, float moles, float kelvin)
        {
            if (_simulation == null || _registry == null || !_registry.TryGet(reagent, out ReagentDefinition definition)
                || !_registry.TryGetGasIndex(definition, out int gasIndex) || gasIndex >= _simulation.GasTypeCount)
            {
                return false;
            }

            return _simulation.TryAddMolesAtTemperature(coord, new GasId((ushort)gasIndex), moles, kelvin);
        }

        /// <summary>A flame touching the cell: <see cref="AtmosIgnition"/>'s hotspot path.</summary>
        public bool ExposeFlame(TileCoord coord, float kelvin) => AtmosIgnition.TryExpose(_simulation, coord, kelvin);

        private bool TryGetTile(Vector3 world, out TileCoord coord)
        {
            coord = default;
            if (_query == null || _simulation == null)
                return false;

            coord = _query.WorldToTile(world, _simulation.MapId);
            return true;
        }

        private float HeatCapacity(TileCoord coord)
        {
            float heatCapacity = 0f;
            for (int id = 0; id < _simulation.GasTypeCount; id++)
                heatCapacity += _simulation.GetMoles(coord, new GasId((ushort)id)) * SpecificHeat(new GasId((ushort)id));

            return heatCapacity;
        }

        private float SpecificHeat(GasId gas)
        {
            if (_specificHeats != null && gas.Value < _specificHeats.Length && _specificHeats[gas.Value] > 0f)
                return _specificHeats[gas.Value];

            foreach (GasDefault core in GasDefaults.Core)
            {
                if (core.Id == gas.Value)
                    return core.SpecificHeat;
            }

            return 0f;
        }
    }
}
