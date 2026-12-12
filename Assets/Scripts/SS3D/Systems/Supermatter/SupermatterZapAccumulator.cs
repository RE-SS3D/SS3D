using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The crystal's arc energy, /tg/'s <c>zap_energy_accumulation</c>: power fills a normal and a
    /// high-energy pool, and each step may discharge part of them as arcs (<c>SM/supermatter.dm</c>
    /// process_atmos, <c>supermatter_extra_effects.dm</c> handle_high_power). Where the arcs land is the
    /// arc code's job; this only says how many and how strong.
    /// </summary>
    public sealed class SupermatterZapAccumulator
    {
        public const int MaxHighZaps = 5;

        private readonly float[] _highZapEnergies = new float[MaxHighZaps];
        private float _lastNormalZapTime = float.NegativeInfinity;

        /// <summary>Joules waiting in the normal pool.</summary>
        public float NormalPool { get; private set; }

        /// <summary>Joules waiting in the high-energy pool.</summary>
        public float HighPool { get; private set; }

        /// <summary>Energy (J) of the normal arc fired this step, 0 if none.</summary>
        public float NormalZapEnergy { get; private set; }

        /// <summary>High-energy arcs fired this step.</summary>
        public int HighZapCount { get; private set; }

        /// <summary>Arcs weaker than this (J) stop, for this step's high-energy arcs.</summary>
        public float HighZapCutoff { get; private set; }

        /// <summary>Reach (tiles) of this step's high-energy arcs.</summary>
        public float HighZapRange { get; private set; }

        public float HighZapEnergy(int index) => _highZapEnergies[index];

        /// <summary>
        /// Fills the pools and fires what's due. <paramref name="now"/> is the crystal's own clock (s).
        /// </summary>
        public void Step(
            float power,
            float transmissionRate,
            float damage,
            float absorbedMoles,
            float absorbedTemperature,
            float pressureKpa,
            float now,
            float deltaSeconds,
            System.Random random)
        {
            NormalZapEnergy = 0f;
            HighZapCount = 0;

            // /tg/ calculate_internal_energy: an unpowered crystal keeps restarting the arc clock, so the first arc
            // after it wakes comes a full interval later, not on the first powered step.
            if (power <= 0f)
                _lastNormalZapTime = now;

            NormalPool += power * transmissionRate * deltaSeconds;
            float interval = SupermatterConstants.ZapBaseIntervalSeconds - power * SupermatterConstants.ZapIntervalPerMeV;
            if (NormalPool > 0f && _lastNormalZapTime + interval < now)
            {
                _lastNormalZapTime = now;
                NormalZapEnergy = NormalPool * SupermatterConstants.ZapEnergyDischargePortion;
                NormalPool -= NormalZapEnergy;
            }

            if (power <= SupermatterConstants.HighPowerThreshold && damage <= SupermatterConstants.DangerPoint)
                return;

            HighPool += Mathf.Clamp(power * 3200f, 6.4e6f, 3.2e7f) * deltaSeconds;
            HighZapCutoff = Mathf.Clamp(
                SupermatterConstants.HighPowerZapCutoffMax - power * absorbedMoles * 40f / Mathf.Max(absorbedTemperature, 1f),
                SupermatterConstants.HighPowerZapCutoffMin,
                SupermatterConstants.HighPowerZapCutoffMax);
            HighZapRange = Mathf.Clamp(power / Mathf.Max(pressureKpa, 1f) * 10f, 2f, 7f);

            int count = HighPowerZapCount(power);
            if (damage > SupermatterConstants.DangerPoint && random.NextDouble() < 0.2)
                count++;

            if (count == 0)
                return;

            // Each of n arcs takes 1 − 0.9^(1/n) of what's left, so together they take 10%.
            float portion = 1f - Mathf.Pow(1f - SupermatterConstants.ZapEnergyDischargePortion, 1f / count);
            for (int i = 0; i < count; i++)
            {
                _highZapEnergies[i] = HighPool * portion;
                HighPool -= _highZapEnergies[i];
            }

            HighZapCount = count;
        }

        /// <summary>/tg/'s power bands: 2 arcs above 5000 MeV, 3 above 7000, 4 above 9000.</summary>
        public static int HighPowerZapCount(float power)
        {
            if (power > 9000f)
                return 4;
            if (power > 7000f)
                return 3;
            if (power > SupermatterConstants.HighPowerThreshold)
                return 2;

            return 0;
        }
    }
}
