using SS3D.Systems.Atmospherics.Pipes;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Canisters
{
    /// <summary>
    /// How fast a canister gives gas to the tile it stands on, after /tg/ (gas-canisters.plan.md): the valve is
    /// <c>release_gas_to(turf, release_pressure)</c> and a damaged casing is the <c>gas_leaker</c> component.
    /// </summary>
    public static class CanisterRelease
    {
        public const float AtmosphereKpa = AtmosConstants.StandardPressure;

        /// <summary>/tg/ <c>CAN_MIN_RELEASE_PRESSURE</c>, a tenth of an atmosphere.</summary>
        public const float MinReleaseKpa = AtmosphereKpa * 0.1f;

        /// <summary>/tg/ <c>CAN_MAX_RELEASE_PRESSURE</c>, 25 atmospheres.</summary>
        public const float MaxReleaseKpa = AtmosphereKpa * 25f;

        /// <summary>/tg/ canister default <c>release_pressure</c>, one atmosphere.</summary>
        public const float DefaultReleaseKpa = AtmosphereKpa;

        /// <summary>The panel's release pressure step.</summary>
        public const float ReleaseStepKpa = 50f;

        /// <summary>/tg/ <c>release_gas_to</c>: "Need at least 10 KPa difference to overcome friction in the mechanism".</summary>
        public const float FrictionKpa = 10f;

        /// <summary>/tg/ <c>SSair</c> wait. Its per-tick amounts are scaled to SS3D's shorter tick.</summary>
        public const float TgTickSeconds = 0.5f;

        /// <summary>/tg/ <c>gas_leaker</c> <c>integrity_leak_percent</c>: the casing holds above this share of integrity.</summary>
        public const float LeakStartIntegrity = 0.9f;

        /// <summary>/tg/ canister: <c>gas_leaker leak_rate = 0.01</c>, <c>integrity_failure = 0.4</c>.</summary>
        public const float CanisterLeakRate = 0.01f;
        public const float CanisterFailureIntegrity = 0.4f;

        /// <summary>/tg/ large tank: <c>gas_leaker leak_rate = 0.05</c>, <c>integrity_failure = 0.2</c>.</summary>
        public const float TankLeakRate = 0.05f;
        public const float TankFailureIntegrity = 0.2f;

        /// <summary>
        /// A holed casing leaks at least this share of the device's leak rate, so the first round through the casing
        /// hisses even while /tg/'s formula alone would still hold (SS3D's 3D addition). The floor doesn't grow with
        /// more holes: /tg/'s curve overtakes it around the fourth round and keeps speeding the leak up to the burst.
        /// </summary>
        public const float HoleLeakShare = 0.2f;

        public const int MaxHoles = 4;

        /// <summary>
        /// /tg/ <c>release_gas_to</c>: the moles that move from a source at <paramref name="sourceKpa"/> into an output pool
        /// at <paramref name="outputKpa"/> of <paramref name="outputVolume"/>, aiming the output at
        /// <paramref name="targetKpa"/> but never past halfway to the source, times <paramref name="rate"/>, scaled from
        /// /tg/'s 0.5 s tick to <paramref name="deltaTime"/>.
        /// </summary>
        public static float ReleaseMoles(float sourceKpa, float outputKpa, float targetKpa, float outputVolume,
            float sourceTemperature, float rate, float deltaTime)
        {
            if (rate <= 0f || deltaTime <= 0f || outputVolume <= 0f)
                return 0f;

            if (outputKpa >= Mathf.Min(targetKpa, sourceKpa - FrictionKpa))
                return 0f;

            float target = outputKpa + Mathf.Min(targetKpa - outputKpa, (sourceKpa - outputKpa) * 0.5f);
            float moles = AtmosPipeThermo.GetMolesForPressure(target - outputKpa, sourceTemperature, outputVolume);
            return moles * Mathf.Min(rate, 1f) * Mathf.Min(1f, deltaTime / TgTickSeconds);
        }

        /// <summary>
        /// SS3D's casing breaks at zero integrity; /tg/'s at <paramref name="failureIntegrity"/>. This maps the first onto
        /// the second so /tg/'s leak formula reads the same damage.
        /// </summary>
        public static float TgIntegrity(float integrityFraction, float failureIntegrity) =>
            failureIntegrity + ((1f - failureIntegrity) * Mathf.Clamp01(integrityFraction));

        /// <summary>
        /// /tg/ <c>gas_leaker</c>: <c>(1 - integrity) * leak_rate</c> once integrity is below 90%, and at least
        /// <see cref="HoleLeakShare"/> of the leak rate once the casing has a hole.
        /// </summary>
        public static float LeakRate(float integrityFraction, float failureIntegrity, float leakRate, int holes)
        {
            float tg = TgIntegrity(integrityFraction, failureIntegrity);
            float rate = tg < LeakStartIntegrity ? (1f - tg) * leakRate : 0f;
            float holeRate = holes > 0 ? leakRate * HoleLeakShare : 0f;
            return Mathf.Max(rate, holeRate);
        }

        public static float ClampReleaseKpa(float kpa) => Mathf.Clamp(kpa, MinReleaseKpa, MaxReleaseKpa);
    }
}
