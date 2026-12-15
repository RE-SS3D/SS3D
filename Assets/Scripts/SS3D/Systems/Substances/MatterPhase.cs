using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// A reagent changing phase between two places, booked on the ledger (2026-12_matter-model.md Decisions 68–71). Drying
    /// moves no latent heat: the vapour leaves at the liquid's temperature and the joules between its liquid and gas heat go
    /// to the structure. Boiling takes real latent heat, at most what the liquid holds above its boiling point, and that heat
    /// goes to the structure too, so the air over a boiling pot gets the steam's heat and not the stove's.
    /// </summary>
    public static class MatterPhase
    {
        /// <summary>Below this the air gives up its vapour to the walls (/tg/'s <c>WATER_VAPOR_CONDENSATION_POINT</c>).</summary>
        public const float SinkBelowKelvin = 303.15f;

        /// <summary>Moles of vapour a cell gives up a second below <see cref="SinkBelowKelvin"/>: /tg/'s 0.25 mol a 0.2 s react.</summary>
        public const float SinkMolesPerSecond = 1.25f;

        /// <summary>A cell drops its excess over saturation as liquid only past this (2 × the floor's dry litres of water).</summary>
        public const float LeastCondensateMoles = 1.11f;

        /// <summary>What boils loses this share of itself a second, and these litres besides (#1786's floor rate).</summary>
        public const float BoilShare = 0.4f;

        public const float BoilLitres = 0.1f;

        private const float StandardKpa = 101.325f;
        private const float GasConstant = 8.314462f;

        /// <summary>
        /// Moles that boil: the rate's, or what the heat above <paramref name="boilKelvin"/> can turn to gas at
        /// <paramref name="latent"/> J/mol, whichever is less. None at or below the boiling point.
        /// </summary>
        public static float BoilMoles(float rateMoles, float kelvin, float boilKelvin, float capacity, float latent)
        {
            if (rateMoles <= 0f || kelvin <= boilKelvin || capacity <= 0f)
            {
                return 0f;
            }

            return latent > 0f ? Mathf.Min(rateMoles, (kelvin - boilKelvin) * capacity / latent) : rateMoles;
        }

        /// <summary>
        /// Moles of a condensing gas that saturate <paramref name="volumeLitres"/> at <paramref name="kelvin"/>: Clausius–Clapeyron
        /// from its boiling point at one atmosphere and its latent heat (Decision 70).
        /// </summary>
        public static float SaturationMoles(float kelvin, float boilKelvin, float latent, float volumeLitres)
        {
            if (kelvin <= 0f)
            {
                return 0f;
            }

            float kpa = StandardKpa * Mathf.Exp(latent / GasConstant * (1f / boilKelvin - 1f / kelvin));
            return kpa * volumeLitres / (GasConstant * kelvin);
        }

        /// <summary>
        /// Moves <paramref name="moles"/> from a liquid to <paramref name="to"/> as it dries, at <paramref name="kelvin"/>, the
        /// liquid's; the heat between the phases to the structure. Returns the moles moved.
        /// </summary>
        public static float Dry(MatterLedger ledger, MatterSite from, MatterSite to, ushort reagent, float moles, float kelvin) =>
            ledger.TransferNow(from, to, reagent, moles, kelvin);

        /// <summary>
        /// Boils <paramref name="moles"/> off a liquid into <paramref name="to"/>: their latent heat leaves the liquid for the
        /// structure, then they go at <paramref name="boilKelvin"/>. Returns the moles moved.
        /// </summary>
        public static float Boil(MatterLedger ledger, MatterSite from, MatterSite to, ushort reagent, float moles, float boilKelvin,
            float latent)
        {
            float held = Mathf.Min(moles, ledger.AvailableAt(from, reagent));
            if (held <= 0f)
            {
                return 0f;
            }

            if (latent > 0f)
            {
                ledger.HeatNow(from, MatterSite.External(MatterAccount.Structure), held * latent);
            }

            return ledger.TransferNow(from, to, reagent, held, boilKelvin);
        }
    }
}
