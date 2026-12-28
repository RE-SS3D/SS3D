using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Plain metadata for a gas: the core gases when atmos runs without a reagent registry (EditMode simulations), and
    /// what the reagent generator writes onto the oxygen, nitrogen, carbon dioxide, plasma, water and tobacco smoke reagents' gas
    /// forms.
    /// </summary>
    public readonly struct GasDefault
    {
        public readonly ushort Id;
        public readonly string DisplayName;
        public readonly float MolarMass;
        public readonly float SpecificHeat;
        public readonly string Symbol;
        public readonly Color32 PanelColor;
        public readonly bool Toxic;

        /// <summary>It turns back into its liquid in cold or saturated air (water vapour; plasma never does).</summary>
        public readonly bool Condenses;

        public GasDefault(
            ushort id,
            string displayName,
            float molarMass,
            float specificHeat,
            string symbol,
            Color32 panelColor,
            bool toxic = false,
            bool condenses = false)
        {
            Id = id;
            DisplayName = displayName;
            MolarMass = molarMass;
            SpecificHeat = specificHeat;
            Symbol = symbol;
            PanelColor = panelColor;
            Toxic = toxic;
            Condenses = condenses;
        }
    }

    public static class GasDefaults
    {
        /// <summary>
        /// Our joules in one of /tg/'s: its specific heats (nitrogen 20) times this are ours. A heat capacity or heat taken from
        /// /tg/ code is multiplied by it, so it moves gas by as many kelvin as there.
        /// </summary>
        public const float JoulesPerTgJoule = 1.2673513f;

        /// <summary>
        /// Core SS13 gases. Molar mass, and specific heat in J/(mol·K): tuned for play as /tg/'s are, not real (O₂ is 21 J/(mol·K)
        /// at constant volume). 2026-12_matter-model.md Decision 62 put them on the joule containers count by one factor
        /// (1/0.789 of the old 2, 20, 3 and 10), so every ratio, and every temperature in atmos, is kept.
        /// </summary>
        public static readonly GasDefault[] Core =
        {
            new(0, "Oxygen", 32f, 2.5347026f, "O2", new Color32(111, 159, 216, 255)),
            new(1, "Nitrogen", 28f, 25.347026f, "N2", new Color32(185, 188, 194, 255)),
            new(2, "Carbon Dioxide", 44f, 3.8020539f, "CO2", new Color32(125, 131, 139, 255)),
            new(3, "Plasma", 78f, 12.673513f, "Plasma", new Color32(196, 111, 214, 255), toxic: true),
            // Water's gas form (Decision 74): /tg/'s water vapour, twice nitrogen's heat. It shows as a haze of its own, not in
            // the composition.
            new(4, "Water Vapour", 18f, 50.694052f, "H2O", new Color32(176, 196, 222, 255), condenses: true),
            // What cigarettes give off (smoking.md §6a): as hard to warm as nitrogen, harmless, and a haze of its own as well.
            new(5, "Tobacco Smoke", 30f, 25.347026f, "Smoke", new Color32(168, 162, 152, 255)),
        };

        public static int CoreGasCount => Core.Length;
    }
}
