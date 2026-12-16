using SS3D.Systems.Atmospherics;

namespace SS3D.Systems.Supermatter
{
    /// <summary>
    /// What one gas does to the crystal at 100% of the absorbed mix, /tg/'s <c>/datum/sm_gas</c>
    /// (<c>SM/supermatter_gas.dm</c>). Values are verbatim.
    /// </summary>
    public readonly struct SupermatterGasEffect
    {
        /// <summary>Added to the waste multiplier (/tg/ <c>heat_modifier</c>).</summary>
        public readonly float HeatModifier;

        /// <summary>Added to 1 in the zap transmission rate (/tg/ <c>power_transmission</c>).</summary>
        public readonly float PowerTransmission;

        /// <summary>Multiples of 313.15 K added to the temperature limit (/tg/ <c>heat_resistance</c>).</summary>
        public readonly float HeatResistance;

        /// <summary>Share of the gas temperature turned into power, before the [0, 1] clamp.</summary>
        public readonly float HeatPowerGeneration;

        /// <summary>Share of power decay cancelled, before the [0, 1] clamp.</summary>
        public readonly float PowerlossInhibition;

        public SupermatterGasEffect(
            float heatModifier,
            float powerTransmission,
            float heatResistance,
            float heatPowerGeneration,
            float powerlossInhibition)
        {
            HeatModifier = heatModifier;
            PowerTransmission = powerTransmission;
            HeatResistance = heatResistance;
            HeatPowerGeneration = heatPowerGeneration;
            PowerlossInhibition = powerlossInhibition;
        }
    }

    /// <summary>
    /// The gases SS3D has (atmospherics.md §3). Pluoxium is out, so CO₂ doesn't turn into it
    /// (plan decision 20). Any other gas id counts toward the moles and has no effect.
    /// </summary>
    public static class SupermatterGasTable
    {
        public static readonly SupermatterGasEffect Oxygen = new(0f, 0.15f, 0f, 1f, 0f);
        public static readonly SupermatterGasEffect Nitrogen = new(-2.5f, 0f, 0f, -1f, 0f);
        public static readonly SupermatterGasEffect CarbonDioxide = new(1f, 0f, 0f, 1f, 1f);
        public static readonly SupermatterGasEffect Plasma = new(14f, 0.4f, 0f, 1f, 0f);
        public static readonly SupermatterGasEffect WaterVapour = new(11f, -0.25f, 0f, 1f, 0f);

        public static bool TryGet(int gasId, out SupermatterGasEffect effect)
        {
            if (gasId == AtmosConstants.Oxygen.Value)
                effect = Oxygen;
            else if (gasId == AtmosConstants.Nitrogen.Value)
                effect = Nitrogen;
            else if (gasId == AtmosConstants.CarbonDioxide.Value)
                effect = CarbonDioxide;
            else if (gasId == AtmosConstants.Plasma.Value)
                effect = Plasma;
            else if (gasId == AtmosConstants.WaterVapour.Value)
                effect = WaterVapour;
            else
            {
                effect = default;
                return false;
            }

            return true;
        }
    }
}
