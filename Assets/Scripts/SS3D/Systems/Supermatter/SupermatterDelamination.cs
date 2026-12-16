using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// How big the delamination blast is (electricity.md §2, plan decision 45). /tg/ sizes its explosion by
    /// <c>explosion_power × max(gas_heat_power_generation, 0.205)</c>, so a hot plasma engine blows up four times as
    /// far as a cool N₂ one. SS3D's blast is a yield spread with a fixed falloff per tile, so that number is mapped
    /// in by a square root up to a cap: a plasma delamination wrecks Engineering and breaches the hull without
    /// ending the station (owner, 2026-12-12). The cap is the Syndicate bomb's yield, whose drain is profiled;
    /// the rig's <c>tune</c> step sets it from the scenario's drain time.
    /// </summary>
    public static class SupermatterDelamination
    {
        /// <summary>/tg/ <c>explosion_power</c>.</summary>
        public const float ExplosionPower = 35f;

        /// <summary>/tg/'s floor on the heat power share in <c>calculate_explosion</c>.</summary>
        public const float MinimumHeatPowerShare = 0.205f;

        /// <summary>Yield of the largest delamination, at /tg/ x = 35.</summary>
        public const float MaxBlastYield = 600f;

        /// <summary>Force lost per tile: the Syndicate bomb's, so the cap reaches ~20 tiles.</summary>
        public const float BlastFalloff = 30f;

        /// <summary>/tg/ <c>DETONATION_RADIATION_RANGE</c> (tiles).</summary>
        public const int RadiationRange = 20;

        /// <summary>/tg/ <c>calculate_explosion</c>: 7.2 for a cool crystal, 35 for one running on plasma.</summary>
        public static float TgExplosionSize(float heatPowerGeneration) =>
            ExplosionPower * Mathf.Max(heatPowerGeneration, MinimumHeatPowerShare);

        /// <summary>The blast yield for a crystal whose gas makes <paramref name="heatPowerGeneration"/>.</summary>
        public static float BlastYield(float heatPowerGeneration)
        {
            float share = Mathf.Clamp01(TgExplosionSize(heatPowerGeneration) / ExplosionPower);
            return MaxBlastYield * Mathf.Sqrt(share);
        }
    }
}
