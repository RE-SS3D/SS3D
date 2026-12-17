using SS3D.Systems.Atmospherics.Canisters;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// When too much pressure bursts a pipe, and how fast a burst one vents (atmospherics.md §8). SS3D's own rules: neither
    /// /tg/ nor SS14 has pipes that burst.
    /// </summary>
    public static class PipeStress
    {
        /// <summary>
        /// What a pipe holds (owner, 2026-12-16). Twice a pump's highest target, and just above a 4,500 kPa line at a
        /// heater's highest setting (about 8,800 kPa), so it takes fire, the supermatter or gas pumped in cold to pass it.
        /// </summary>
        public const float RatingKpa = 9000f;

        /// <summary>From sound to burst at the rating; higher pressure is faster.</summary>
        public const float SecondsToRupture = 20f;

        /// <summary>The most that higher pressure speeds it up.</summary>
        public const float MaxPressureFactor = 4f;

        /// <summary>From about to burst to sound again, once the pressure is back under the rating.</summary>
        public const float SecondsToRecover = 40f;

        /// <summary>How much likelier a heat-exchange pipe is to be the one that gives way (owner, 2026-12-16).</summary>
        public const float HeatExchangeWeight = 10f;

        /// <summary>How much of <see cref="CanisterRelease.ReleaseMoles"/>'s flow a torn pipe lets through.</summary>
        public const float VentRate = 1f;

        private const float SlowestPopSeconds = 3f;
        private const float FastestPopSeconds = 0.5f;

        public static bool IsOver(float pressureKpa) => pressureKpa > RatingKpa;

        /// <summary>The strain (0 sound, 1 burst) after <paramref name="deltaTime"/> at this pressure.</summary>
        public static float StrainAfter(float strain, float pressureKpa, float deltaTime) =>
            Mathf.Clamp01(strain + (IsOver(pressureKpa)
                ? Mathf.Min(pressureKpa / RatingKpa, MaxPressureFactor) * deltaTime / SecondsToRupture
                : -deltaTime / SecondsToRecover));

        /// <summary>Seconds between pops: they quicken with the strain, so the ear can tell how long is left.</summary>
        public static float PopSeconds(float strain) => Mathf.Lerp(SlowestPopSeconds, FastestPopSeconds, strain);

        /// <summary>
        /// The moles that go through a torn pipe from the side at <paramref name="fromKpa"/> to the one at
        /// <paramref name="toKpa"/>. It is measured on the smaller of the two volumes, so a tick never passes the point where
        /// the pressures match, whichever side the gas comes from.
        /// </summary>
        public static float FlowMoles(float fromKpa, float fromKelvin, float toKpa, float smallerVolume, float deltaTime) =>
            CanisterRelease.ReleaseMoles(fromKpa, toKpa, fromKpa, smallerVolume, fromKelvin, VentRate, deltaTime);
    }
}
