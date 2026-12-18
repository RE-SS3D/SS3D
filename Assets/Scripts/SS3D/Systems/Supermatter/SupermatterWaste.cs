using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// What the crystal gives off, /tg/'s waste step in process_atmos: heat, plasma and oxygen in
    /// proportion to its power and waste multiplier, written into the absorbed gas before it goes back.
    /// </summary>
    public static class SupermatterWaste
    {
        public static void Apply(float[] moles, ref float temperature, float power, float wasteMultiplier)
        {
            float deviceEnergy = power * SupermatterConstants.ReactionPowerModifier;

            temperature += deviceEnergy * wasteMultiplier / SupermatterConstants.ThermalReleaseModifier;
            temperature = Mathf.Clamp(
                temperature,
                SupermatterConstants.CosmicBackgroundTemperature,
                SupermatterConstants.WasteTemperatureCapPerMultiplier * wasteMultiplier);

            moles[AtmosConstants.Plasma.Value] += Mathf.Max(deviceEnergy * wasteMultiplier / SupermatterConstants.PlasmaReleaseModifier, 0f);
            moles[AtmosConstants.Oxygen.Value] += Mathf.Max(
                (deviceEnergy + temperature * wasteMultiplier - SupermatterConstants.ZeroCelsius) / SupermatterConstants.OxygenReleaseModifier,
                0f);
        }
    }
}
