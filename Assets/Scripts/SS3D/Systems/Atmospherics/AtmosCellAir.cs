using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// A cell's air as a container sees it (<see cref="ICellAir"/>), by tile. Containers count heat in real joules, atmos in
    /// its own tuned units (Σ moles × tuned specific heat), so heat crosses at <see cref="AtmosHeatPerJoule"/>: the ratio of
    /// station air's heat capacity in atmos's units to its real one at constant volume, 5/2 R a mole of a diatomic gas
    /// (2026-12_matter-model.md, Decision 31). A joule a beaker loses then warms a station cell as much as it would warm real
    /// air of the same moles. Phase 5 puts both on one scale and removes the conversion.
    /// </summary>
    public sealed class AtmosCellAir : ICellAir
    {
        /// <summary>Real heat capacity of a mole of a diatomic gas at constant volume, 5/2 R, in J/(mol·K).</summary>
        public const float DiatomicHeatCapacity = 2.5f * AtmosConstants.GasConstant;

        // A cell holding less than this in atmos's heat units (a near vacuum) takes no heat: it would swing wildly on a beaker.
        private const float MinimumHeatCapacity = 1f;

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
            AtmosHeatPerJoule = HeatScale(SpecificHeat(AtmosConstants.Oxygen), SpecificHeat(AtmosConstants.Nitrogen));
        }

        public AtmosSimulation Simulation => _simulation;

        /// <summary>Atmos heat units a real joule is worth: about 0.79 with oxygen at 2 and nitrogen at 20.</summary>
        public float AtmosHeatPerJoule { get; }

        /// <summary>Station air's heat capacity in atmos's units over its real one.</summary>
        public static float HeatScale(float oxygenSpecificHeat, float nitrogenSpecificHeat)
        {
            float tuned = AtmosConstants.StationOxygenMoles * oxygenSpecificHeat + AtmosConstants.StationNitrogenMoles * nitrogenSpecificHeat;
            float real = (AtmosConstants.StationOxygenMoles + AtmosConstants.StationNitrogenMoles) * DiatomicHeatCapacity;
            return tuned / real;
        }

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

        /// <summary>A cell's temperature and its heat capacity in real J/K; false where there is no cell or no gas in it.</summary>
        public bool TryGetAir(TileCoord coord, out float kelvin, out float heatCapacity)
        {
            heatCapacity = 0f;
            if (_simulation == null || !_simulation.TryGetCellTemperature(coord, out kelvin))
            {
                kelvin = 0f;
                return false;
            }

            float tuned = TunedHeatCapacity(coord);
            if (tuned <= MinimumHeatCapacity)
                return false;

            heatCapacity = tuned / AtmosHeatPerJoule;
            return true;
        }

        /// <summary>Puts real <paramref name="joules"/> into a cell's air, as atmos heat; false where it holds no gas to take it.</summary>
        public bool TryAddHeat(TileCoord coord, float joules)
        {
            if (_simulation == null || !_simulation.TryGetCellTemperature(coord, out float kelvin))
                return false;

            float tuned = TunedHeatCapacity(coord);
            if (tuned <= MinimumHeatCapacity)
                return false;

            _simulation.SetTemperature(coord, Mathf.Max(CosmicBackgroundTemperature, kelvin + joules * AtmosHeatPerJoule / tuned));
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

        private float TunedHeatCapacity(TileCoord coord)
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
