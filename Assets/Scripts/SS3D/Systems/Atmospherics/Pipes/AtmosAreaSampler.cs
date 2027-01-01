using SS3D.Systems.Tile;
using Unity.Collections;

namespace SS3D.Systems.Atmospherics.Pipes
{
    public readonly struct AtmosAreaSample
    {
        public readonly int CellCount;
        public readonly float AveragePressureKpa;
        public readonly float OxygenMoleFraction;
        public readonly float NitrogenMoleFraction;
        public readonly float CarbonDioxideMoleFraction;
        public readonly float PlasmaMoleFraction;
        public readonly float TemperatureKelvin;

        public AtmosAreaSample(
            int cellCount,
            float averagePressureKpa,
            float oxygenMoleFraction,
            float nitrogenMoleFraction,
            float carbonDioxideMoleFraction,
            float plasmaMoleFraction,
            float temperatureKelvin)
        {
            CellCount = cellCount;
            AveragePressureKpa = averagePressureKpa;
            OxygenMoleFraction = oxygenMoleFraction;
            NitrogenMoleFraction = nitrogenMoleFraction;
            CarbonDioxideMoleFraction = carbonDioxideMoleFraction;
            PlasmaMoleFraction = plasmaMoleFraction;
            TemperatureKelvin = temperatureKelvin;
        }

        public static AtmosAreaSample Empty => new(0, 0f, 0f, 0f, 0f, 0f, AtmosConstants.StandardTemperature);

        /// <summary>A tile people could stand in with all its gas gone: a reading, unlike <see cref="Empty"/>.</summary>
        public static AtmosAreaSample Airless => new(1, 0f, 0f, 0f, 0f, 0f, AtmosConstants.StandardTemperature);
    }

    /// <summary>
    /// Reads a tile's gas as mole fractions, pressure and temperature.
    /// </summary>
    public static class AtmosAreaSampler
    {
        public static bool TrySampleTile(TileCoord coord, AtmosSimulation simulation, out AtmosAreaSample sample)
        {
            sample = AtmosAreaSample.Empty;
            // By its cell, not TryGetCellDebugInfo: every air alarm and firelock reads here, and that looks up what stands on the tile.
            if (simulation == null || !simulation.TryGetCellIndex(coord, out int cell))
            {
                return false;
            }

            float totalMoles = simulation.GetCellMoles(cell);
            if (totalMoles <= 0f)
            {
                return false;
            }

            NativeArray<float>.ReadOnly moles = simulation.MolesRead;
            float oxygen = moles[GasMixture.GetMoleIndex(cell, AtmosConstants.Oxygen)];
            float nitrogen = moles[GasMixture.GetMoleIndex(cell, AtmosConstants.Nitrogen)];
            float carbonDioxide = moles[GasMixture.GetMoleIndex(cell, AtmosConstants.CarbonDioxide)];
            float plasma = moles[GasMixture.GetMoleIndex(cell, AtmosConstants.Plasma)];

            sample = new AtmosAreaSample(
                1,
                simulation.GetCellPressure(cell),
                oxygen / totalMoles,
                nitrogen / totalMoles,
                carbonDioxide / totalMoles,
                plasma / totalMoles,
                simulation.CellMeta[cell].Temperature);
            return true;
        }
    }
}
