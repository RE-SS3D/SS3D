using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// The running crystal's radiation (electricity.md §2, /tg/ <c>supermatter_extra_effects.dm</c>
    /// <c>emit_radiation</c>): one pulse every step, reaching 8 tiles. A healthy N₂ crystal at 1500 MeV pulses with a
    /// threshold of 0.7, so an ordinary wall (insulation 0.7) stops it and glass doesn't; lost integrity raises both
    /// the power it counts and the chance, from 3% to 40%.
    /// </summary>
    public static class SupermatterRadiation
    {
        public const int Range = 8;

        /// <summary>/tg/ <c>MAX_ACCEPTED_POWER_OUTPUT</c> (MeV).</summary>
        public const float MaxAcceptedPower = 5000f;

        /// <summary>/tg/ <c>THRESHOLD_EQUATION_SLOPE</c>.</summary>
        public const float ThresholdSlope = -1f / MaxAcceptedPower;

        /// <summary>/tg/ <c>INTEGRITY_EXPONENTIAL_DEGREE</c>.</summary>
        public const float IntegrityExponent = 2f;

        /// <summary>/tg/ <c>INTEGRITY_MAX_POWER_NUDGE</c> (MeV): power a wrecked crystal counts even when it has none.</summary>
        public const float MaxPowerNudge = 1500f;

        /// <summary>/tg/ <c>INTEGRITY_MIN_NUDGABLE_AMOUNT</c>: below this integrity the nudge starts.</summary>
        public const float MinNudgableIntegrity = 0.7f;

        /// <summary>/tg/ <c>RADIATION_CHANCE_AT_FULL_INTEGRITY</c>.</summary>
        public const float ChanceAtFullIntegrity = 0.03f;

        /// <summary>/tg/ <c>RADIATION_CHANCE_AT_ZERO_INTEGRITY</c>.</summary>
        public const float ChanceAtZeroIntegrity = 0.4f;

        /// <summary>Integrity as /tg/ reads it here, 0–1.</summary>
        public static float Integrity(float damage) => 1f - Mathf.Clamp01(damage / SupermatterConstants.ExplosionPoint);

        /// <summary>The insulation a line must keep for the pulse to land.</summary>
        public static float Threshold(float power, float damage)
        {
            float integrity = Integrity(damage);
            float nudge = Mathf.Lerp(MaxPowerNudge, 0f,
                Mathf.Clamp01((integrity - MinNudgableIntegrity) / (1f - MinNudgableIntegrity)));
            float powerFactor = Mathf.Max(Mathf.Min(power, MaxAcceptedPower), nudge);

            if (integrity <= 0f)
                return powerFactor > 0f ? 0f : 1f;

            float baseThreshold = ThresholdSlope * powerFactor + 1f;
            if (integrity >= 1f)
                return baseThreshold;

            return Mathf.Pow(baseThreshold, Mathf.Pow(1f / integrity, IntegrityExponent));
        }

        /// <summary>The pulse's chance (percent), from integrity alone.</summary>
        public static float ChancePercent(float damage) =>
            100f * ((ChanceAtZeroIntegrity - ChanceAtFullIntegrity) * (1f - Integrity(damage)) + ChanceAtFullIntegrity);
    }
}
