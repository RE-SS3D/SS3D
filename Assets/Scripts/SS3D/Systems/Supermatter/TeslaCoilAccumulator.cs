using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// A tesla coil's store, /tg/'s <c>energy_accumulator</c> (<c>code/modules/power/energy_accumulator.dm</c>,
    /// <c>tesla/coil.dm</c>). An arc leaves a quarter of its energy here, and the store pays out by
    /// dE/dt = −0.04 E − 2000 W, solved in closed form, so the result doesn't depend on how often it's asked.
    /// Bursty arcs come out as steady power: half of a steady input after ~17 s, 90% after ~1 min. /tg/'s own
    /// header says 40 s and 2 min, which fits an older 4%-per-2-s-tick release, not the closed form it now runs.
    /// </summary>
    public sealed class TeslaCoilAccumulator
    {
        /// <summary>/tg/ <c>ACCUMULATOR_PROPORTIONAL_COEFFICIENT</c> (1/s).</summary>
        public const float ProportionalCoefficient = 0.04f;

        /// <summary>/tg/ <c>ACCUMULATOR_CONSTANT_COEFFICIENT</c> (W).</summary>
        public const float ConstantCoefficient = 2000f;

        /// <summary>/tg/'s stock coil: one T1 capacitor gives <c>max(tier / 8, 0.25)</c>.</summary>
        public const float CaptureShare = 0.25f;

        /// <summary>Joules waiting to go out.</summary>
        public double StoredJoules { get; private set; }

        /// <summary>
        /// An arc reaches the coil (/tg/ <c>tesla_coil/zap_act</c>). On a grid it keeps
        /// <see cref="CaptureShare"/>; off one it keeps nothing. Returns what the arc carries on with.
        /// </summary>
        public float Capture(float joules, bool onGrid)
        {
            if (joules <= 0f)
                return 0f;

            float kept = onGrid ? joules * CaptureShare : 0f;
            StoredJoules += kept;
            return joules - kept;
        }

        /// <summary>Takes out what the store releases over <paramref name="seconds"/> (J).</summary>
        public float Release(float seconds)
        {
            float released = (float)EnergyOutput(StoredJoules, seconds);
            StoredJoules = System.Math.Max(0d, StoredJoules - released);
            return released;
        }

        /// <summary>/tg/ <c>calculate_energy_output</c>: what a store of <paramref name="stored"/> J releases in <paramref name="seconds"/>.</summary>
        public static double EnergyOutput(double stored, float seconds)
        {
            if (stored <= 0d || seconds <= 0f)
                return 0d;

            const double k = ProportionalCoefficient;
            const double c = ConstantCoefficient;
            double remaining = ((k * stored + c) * System.Math.Exp(-k * seconds) - c) / k;
            return System.Math.Min(stored, stored - remaining);
        }

        /// <summary>The power (W) that would hold the store where it is (/tg/ <c>calculate_sustainable_power</c>).</summary>
        public float SustainablePower => (float)(ProportionalCoefficient * StoredJoules + ConstantCoefficient);

        public void Clear() => StoredJoules = 0d;

        /// <summary>Watts to the grid's kilowatts.</summary>
        public static float ToKilowatts(float joules, float seconds) => seconds > 0f ? Mathf.Max(0f, joules) / seconds / 1000f : 0f;
    }
}
