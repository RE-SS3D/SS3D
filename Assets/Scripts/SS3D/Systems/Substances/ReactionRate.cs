using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// How fast a rate recipe runs and at what temperatures, in batches (2026-12_matter-model.md Decisions 89, 91). Blittable, so
    /// atmos's Burst job and the managed reservoirs run the one rate law.
    /// </summary>
    public readonly struct ReactionRate
    {
        /// <summary>Moles under which an ingredient is as good as gone and a step isn't worth taking (/tg/ <c>MINIMUM_MOLE_COUNT</c>).</summary>
        public const float LeastMoles = 0.01f;

        public readonly float MinimumKelvin;
        public readonly float MaximumKelvin;
        public readonly float SharePerSecond;
        public readonly float FlatPerSecond;
        public readonly float ScaleAtMinimum;
        public readonly float RampKelvin;

        public ReactionRate(float minimumKelvin, float maximumKelvin, float sharePerSecond, float flatPerSecond, float scaleAtMinimum,
            float rampKelvin)
        {
            MinimumKelvin = minimumKelvin;
            MaximumKelvin = maximumKelvin;
            SharePerSecond = sharePerSecond;
            FlatPerSecond = flatPerSecond;
            ScaleAtMinimum = scaleAtMinimum;
            RampKelvin = rampKelvin;
        }

        public bool RunsAt(float kelvin) => kelvin >= MinimumKelvin && kelvin <= MaximumKelvin;

        /// <summary>
        /// Batches it runs in <paramref name="seconds"/> with fuel for <paramref name="fuelBatches"/>, never more than that; the
        /// caller holds it to its other ingredients.
        /// </summary>
        public float Batches(float fuelBatches, float kelvin, float seconds)
        {
            float scale = RampKelvin > 0f ? ScaleAtMinimum + Mathf.Clamp01((kelvin - MinimumKelvin) / RampKelvin) : 1f;
            return Mathf.Min(fuelBatches, (FlatPerSecond + SharePerSecond * scale * fuelBatches) * seconds);
        }
    }
}
