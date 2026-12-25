using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>The chemical heater's arithmetic (/tg/ <c>chem_heater.dm</c>), apart from the machine so it tests offline.</summary>
    public static class HeaterRules
    {
        public const float ZeroCelsius = 273.15f;
        public const int LowestCelsius = -20;
        public const int HighestCelsius = 300;

        /// <summary>Share of the gap to its target it closes each second, heating or cooling.</summary>
        public const float SharePerSecond = 0.1f;

        /// <summary>Within this of the target it settles on it.</summary>
        public const float SettlesWithinKelvin = 1f;

        public static int ClampTarget(int celsius) => Mathf.Clamp(celsius, LowestCelsius, HighestCelsius);

        /// <summary>The temperature <paramref name="seconds"/> later.</summary>
        public static float Step(float kelvin, float targetKelvin, float seconds)
        {
            float gap = targetKelvin - kelvin;
            return Mathf.Abs(gap) <= SettlesWithinKelvin
                ? targetKelvin
                : kelvin + gap * (1f - Mathf.Pow(1f - SharePerSecond, Mathf.Max(0f, seconds)));
        }
    }
}
