using SS3D.Attributes;
using System;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Moles per gas inside a <see cref="GasTankItemExtension"/>, at one temperature. There is no pressure model: a tank
    /// is a finite supply with a mix (armor.md §3).
    /// </summary>
    [Serializable]
    [MatterState]
    public struct GasTankMix
    {
        public float OxygenMoles;
        public float PlasmaMoles;

        /// <summary>What a burn in the tank leaves; it only dilutes a breath.</summary>
        public float CarbonDioxideMoles;

        /// <summary>The gas's temperature; 0 (an older prefab) reads as 20 °C.</summary>
        public float Kelvin;

        public float Temperature => Kelvin > 0f ? Kelvin : 293.15f;

        public float TotalMoles => OxygenMoles + PlasmaMoles + CarbonDioxideMoles;

        public float OxygenFraction => TotalMoles > 0f ? OxygenMoles / TotalMoles : 0f;

        public float PlasmaFraction => TotalMoles > 0f ? PlasmaMoles / TotalMoles : 0f;

        /// <summary>The mix left after drawing <paramref name="moles"/> evenly across its gases.</summary>
        public GasTankMix Without(float moles)
        {
            float total = TotalMoles;
            if (total <= moles)
            {
                return default;
            }

            float kept = (total - moles) / total;
            return new GasTankMix
            {
                OxygenMoles = OxygenMoles * kept,
                PlasmaMoles = PlasmaMoles * kept,
                CarbonDioxideMoles = CarbonDioxideMoles * kept,
                Kelvin = Kelvin,
            };
        }
    }
}
