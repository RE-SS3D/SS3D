#if UNITY_EDITOR
using static SS3D.Systems.Substances.Editor.MedicineSeeds;

namespace SS3D.Systems.Substances.Editor
{
    /// <summary>
    /// What hydroponics feeds its plants and what they put in their produce (botany.md §3–§4), for
    /// <see cref="ReagentRegistryGenerator"/>. Colours are /tg/'s; the doses are ours, on the medicines' scale.
    /// </summary>
    public static class BotanySeeds
    {
        // Watery things: they must not boil off on a warm day, and freeze as water does.
        private const float Boils = 373.15f;
        private const float Freezes = 273.15f;

        public static readonly Chemical[] Chemicals =
        {
            Watery("ez_nutriment", "E-Z Nutrient", ReagentCategory.Industrial, "#376400"),
            Watery("left_4_zed", "Left 4 Zed", ReagentCategory.Industrial, "#1A1E4D"),
            Watery("robust_harvest", "Robust Harvest", ReagentCategory.Industrial, "#9D9D00"),
            Watery("weed_killer", "Weed Killer", ReagentCategory.Toxic, "#4B004B"),
            Watery("pest_killer", "Pest Killer", ReagentCategory.Toxic, "#4B004B"),
            Watery("unstable_mutagen", "Unstable Mutagen", ReagentCategory.Toxic, "#00FF00"),
            Watery("nutriment", "Nutriment", ReagentCategory.Organic, "#664330"),
            Watery("vitamin", "Vitamin", ReagentCategory.Organic, "#E8D45A"),
            Watery("oculine", "Oculine", ReagentCategory.Medicinal, "#404040"),
            Watery("garlic_juice", "Garlic Juice", ReagentCategory.Organic, "#FEFEFE"),
            Watery("banana_juice", "Banana Juice", ReagentCategory.Drink, "#863333"),
            Watery("holy_water", "Holy Water", ReagentCategory.Drink, "#E0E8EF"),
            Watery("thc", "THC", ReagentCategory.Medicinal, "#059033"),
            Watery("cyanide", "Cyanide", ReagentCategory.Toxic, "#00B4FF"),
        };

        public static readonly Recipe[] Recipes =
        {
            // toxins.dm's mutagen.
            new("unstable_mutagen", 0f, new[] { ("radium", 1f), ("phosphorus", 1f), ("chlorine", 1f) }, ("unstable_mutagen", 3f)),
        };

        public static Dose DoseOf(string id) => id switch
        {
            // Good food mends a little.
            "vitamin" => new Dose { Rate = 0.03f, Effects = new[] { (BodyPool.Brute, -0.5f), (BodyPool.Burn, -0.5f) } },
            "thc" => new Dose { Rate = 0.01f, PainkillerFromMl = 5f, SedationMl = 40f },
            "cyanide" => Poison(0.5f),
            "unstable_mutagen" or "weed_killer" or "pest_killer" => Poison(0.1f),
            "ez_nutriment" or "left_4_zed" or "robust_harvest" => Poison(0.02f),
            _ => null,
        };

        private static Dose Poison(float toxinPerMl) => new() { Effects = new[] { (BodyPool.Toxin, toxinPerMl) } };

        private static Chemical Watery(string id, string name, ReagentCategory category, string colour) =>
            new(id, name, category, colour, Matter.Liquid, 18f, Boils, Freezes);
    }
}
#endif
