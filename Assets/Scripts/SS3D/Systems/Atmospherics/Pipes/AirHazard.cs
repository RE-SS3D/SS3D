using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// What counts as dangerous air, for everything that reacts to it: the air alarm's lights and siren, and the firelocks
    /// (design/atmospherics.md §5). Pure, so EditMode tests reach it.
    /// </summary>
    public static class AirHazard
    {
        /// <summary>What <paramref name="sample"/> gets wrong, or <see cref="AirAlarmState.None"/> for safe air.</summary>
        public static AirAlarmState Evaluate(AtmosAreaSample sample) => Evaluate(sample, 0f);

        /// <summary>
        /// As <see cref="Evaluate(AtmosAreaSample)"/>, but with every limit pulled in by
        /// <see cref="AirAlarmConstants.SafeMargin"/>: air that only just recovered still counts as dangerous, so a shut
        /// firelock doesn't open and shut on the threshold.
        /// </summary>
        public static AirAlarmState EvaluateWithMargin(AtmosAreaSample sample) => Evaluate(sample, AirAlarmConstants.SafeMargin);

        /// <summary>
        /// Whether the air in <paramref name="coord"/> is dangerous. A built tile with no air at all is low pressure, not
        /// "no reading". Walls, shut doorways (the air trapped in them is nobody's) and open space never are.
        /// </summary>
        public static bool TileIsDangerous(AtmosSimulation simulation, TileCoord coord, bool withMargin)
        {
            if (simulation == null || !simulation.TryGetCellIndex(coord, out int cell))
                return false;

            // Walls and open space, two of the four sides of any doorway: never dangerous, and slow to look up below.
            if (simulation.GetCellState(cell) is AtmosCellState.Blocked or AtmosCellState.Vacuum)
                return false;

            // The air first: it is cheap to read and nearly always safe, and what stands on the tile isn't.
            if (AtmosAreaSampler.TrySampleTile(coord, simulation, out AtmosAreaSample sample)
                && (withMargin ? EvaluateWithMargin(sample) : Evaluate(sample)) == AirAlarmState.None)
                return false;

            return simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info) && HasRoomAir(info.Occupancy);
        }

        /// <summary>
        /// The air in <paramref name="coord"/> as an alarm there reads it. A built tile with no gas at all reads as 0 kPa;
        /// false for walls, shut doorways and open space, which have no reading.
        /// </summary>
        public static bool TryRead(AtmosSimulation simulation, TileCoord coord, out AtmosAreaSample sample)
        {
            if (AtmosAreaSampler.TrySampleTile(coord, simulation, out sample)) return true;
            if (simulation == null || !simulation.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info) || !HasRoomAir(info.Occupancy)) return false;
            sample = AtmosAreaSample.Airless;
            return true;
        }

        /// <summary>Whether a tile holds air a person could be standing in: built, no wall, and no shut door on it.</summary>
        public static bool HasRoomAir(TileOccupancy occupancy) =>
            occupancy.HasPlenum && !occupancy.IsBarrier;

        private static AirAlarmState Evaluate(AtmosAreaSample sample, float margin)
        {
            float tighten = 1f - margin;
            float widen = 1f + margin;
            AirAlarmState state = AirAlarmState.None;
            if (sample.OxygenMoleFraction < AirAlarmConstants.LowOxygenMoleFraction * widen)
                state |= AirAlarmState.LowOxygen;
            if (sample.CarbonDioxideMoleFraction > AirAlarmConstants.HighCarbonDioxideMoleFraction * tighten)
                state |= AirAlarmState.HighCarbonDioxide;
            if (sample.AveragePressureKpa > AirAlarmConstants.HighPressureKpa * tighten)
                state |= AirAlarmState.HighPressure;
            if (sample.AveragePressureKpa < AirAlarmConstants.LowPressureKpa * widen)
                state |= AirAlarmState.LowPressure;
            if (sample.PlasmaMoleFraction > AirAlarmConstants.HighPlasmaMoleFraction * tighten)
                state |= AirAlarmState.HighPlasma;

            // Kelvin limits sit close to room temperature, so their margin is a share of the gap, not of the number.
            if (sample.TemperatureKelvin > Inward(AirAlarmConstants.HighTemperatureKelvin, margin))
                state |= AirAlarmState.HighTemperature;
            if (sample.TemperatureKelvin < Inward(AirAlarmConstants.LowTemperatureKelvin, margin))
                state |= AirAlarmState.LowTemperature;

            return state;
        }

        private static float Inward(float limitKelvin, float margin) =>
            limitKelvin + ((AtmosConstants.StandardTemperature - limitKelvin) * margin * 2f);
    }
}
