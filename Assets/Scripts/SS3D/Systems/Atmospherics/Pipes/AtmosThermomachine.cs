using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// A thermomachine's heat transfer, after /tg/'s <c>thermomachine.dm</c> at stock parts: each
    /// /tg/ atmos tick the gas in its pipe conducts with a body held at the target temperature.
    /// </summary>
    public static class AtmosThermomachine
    {
        /// <summary>The machine's own heat capacity (J/K): /tg/'s 5000 × (bin tiers − 1)² with two tier-1 bins, on our joule.</summary>
        public const float HeatCapacity = 5000f * GasDefaults.JoulesPerTgJoule;

        /// <summary>Coldest target (K): /tg/'s 273.15 − (170 + 15 × lasers) with two tier-1 lasers.</summary>
        public const float MinTargetTemperature = 73.15f;

        /// <summary>Hottest target (K): /tg/'s 293.15 + 140 × lasers with two tier-1 lasers.</summary>
        public const float MaxTargetTemperature = 573.15f;

        public static float ClampTarget(float kelvin) => Mathf.Clamp(kelvin, MinTargetTemperature, MaxTargetTemperature);

        /// <summary>
        /// Heat (J) the machine puts into its network in one tick of <paramref name="deltaTime"/> seconds; negative when it cools.
        /// </summary>
        public static float HeatFlow(float networkTemperature, float networkCapacity, float targetTemperature, float deltaTime)
        {
            if (networkCapacity <= 0f)
                return 0f;

            float share = Mathf.Clamp01(deltaTime / AtmosPipeHeatExchange.ReferenceTickSeconds);
            float combined = networkCapacity * HeatCapacity / (networkCapacity + HeatCapacity);
            return (ClampTarget(targetTemperature) - networkTemperature) * combined * share;
        }
    }
}
