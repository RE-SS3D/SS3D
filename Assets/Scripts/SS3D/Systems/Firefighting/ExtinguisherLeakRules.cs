using SS3D.Systems.Atmospherics;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>How a holed fire extinguisher empties: its charge drives the water out, and both run down together.</summary>
    public static class ExtinguisherLeakRules
    {
        /// <summary>A full bottle's charge over the room's pressure: 8 atm, as a real water extinguisher's.</summary>
        public const float ChargeKpa = AtmosConstants.StandardPressure * 8f;

        public const int MaxHoles = 4;

        /// <summary>Units of water a second out of one hole of a full bottle: it is empty in about 9 s, as a holed gas tank is.</summary>
        public const float FullRate = 34f;

        /// <summary>The last of it still dribbles out.</summary>
        public const float LastRate = 2f;

        public static float GaugeKpa(int water) => ChargeKpa * Mathf.Clamp01(water / (float)ExtinguisherSpray.MaxWater);

        /// <summary>Units of water a second out of all the holes.</summary>
        public static float Rate(int water, int holes) => water <= 0 || holes <= 0
            ? 0f
            : Mathf.Lerp(LastRate, FullRate, water / (float)ExtinguisherSpray.MaxWater) * Mathf.Min(holes, MaxHoles);
    }
}
