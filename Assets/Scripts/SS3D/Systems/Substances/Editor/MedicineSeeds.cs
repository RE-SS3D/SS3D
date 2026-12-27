#if UNITY_EDITOR
namespace SS3D.Systems.Substances.Editor
{
    /// <summary>
    /// The chemist's base reagents, medicines and the steps between (chemistry.md §4, §8), for
    /// <see cref="ReagentRegistryGenerator"/>. Taps and parts are /tg/'s: <c>chem_dispenser.dm</c>
    /// (<c>default_dispensable_reagents</c>), <c>recipes/medicine.dm</c>, <c>cat2_medicines.dm</c> and <c>others.dm</c>.
    /// Doses are ours (chemist-medicines plan §5b), as the whole effect of one mL.
    /// </summary>
    public static class MedicineSeeds
    {
        private const float Never = float.PositiveInfinity;

        // Powders pour (chemistry.md §2), so they freeze well under room temperature; medicines boil above any recipe's heat.
        private const float PowderFreezes = 200f;
        private const float PowderBoils = 1500f;
        private const float MedicineBoils = 600f;

        public enum Matter
        {
            Gas,
            Liquid,
            Powder,
        }

        public readonly struct Chemical
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly ReagentCategory Category;
            public readonly string Colour;
            public readonly Matter Matter;
            public readonly float MolarMass;
            public readonly float BoilK;
            public readonly float FreezeK;
            public readonly float FlashK;

            public Chemical(string id, string displayName, ReagentCategory category, string colour, Matter matter, float molarMass,
                float boilK, float freezeK, float flashK = Never)
            {
                Id = id;
                DisplayName = displayName;
                Category = category;
                Colour = colour;
                Matter = matter;
                MolarMass = molarMass;
                BoilK = boilK;
                FreezeK = freezeK;
                FlashK = flashK;
            }
        }

        public readonly struct Recipe
        {
            public readonly string Id;
            public readonly float MinimumKelvin;
            public readonly (string Id, float Parts)[] From;
            public readonly (string Id, float Parts)[] Makes;

            public Recipe(string id, float minimumKelvin, (string Id, float Parts)[] from, params (string Id, float Parts)[] makes)
            {
                Id = id;
                MinimumKelvin = minimumKelvin;
                From = from;
                Makes = makes;
            }
        }

        /// <summary>What a reagent does in the blood, and how it leaves it.</summary>
        public sealed class Dose
        {
            public float Rate = 0.05f;
            public float OverdoseMl = 1000f;

            /// <summary>Its effects, each as the total one mL has by the time it is used up.</summary>
            public (BodyPool Pool, float PerMl)[] Effects = { };

            public float ToxinPerRemoved;
            public bool Medicine;
            public bool HoldsCritical;
            public float PainkillerFromMl;
            public float SedationMl;
            public float TripMl;
            public bool Stimulant;
            public AddictionKind Addiction;
            public float HooksAfterMl;
        }

        /// <summary>/tg/'s 25 base reagents, in its order.</summary>
        public static readonly string[] Taps =
        {
            "aluminium", "bromine", "carbon", "chlorine", "copper",
            "ethanol", "fluorine", "hydrogen", "iodine", "iron",
            "lithium", "mercury", "nitrogen", "oxygen", "phosphorus",
            "potassium", "radium", "silicon", "sodium", "stable_plasma",
            "sugar", "sulfur", "sulfuric_acid", "water", "welding_fuel",
        };

        public static readonly Chemical[] Chemicals =
        {
            Powder("aluminium", "Aluminium", "#a8a8a8", 27f),
            new("bromine", "Bromine", ReagentCategory.Element, "#d35415", Matter.Liquid, 160f, 332f, 200f),
            Powder("carbon", "Carbon", "#1e1e1e", 12f),
            new("chlorine", "Chlorine", ReagentCategory.Element, "#fffb89", Matter.Gas, 71f, 239f, 172f),
            Powder("copper", "Copper", "#6e3b08", 64f),

            // Real ethanol flashes at 286 K and boils at 351; these let it be heated to morphine's 480 K, as /tg/'s is (chemistry.md §5).
            new("ethanol", "Ethanol", ReagentCategory.Industrial, "#e8e8f0", Matter.Liquid, 46f, 520f, 159f, 500f),
            new("fluorine", "Fluorine", ReagentCategory.Element, "#e8e080", Matter.Gas, 38f, 85f, 53f),
            new("hydrogen", "Hydrogen", ReagentCategory.Element, "#d0d0d8", Matter.Gas, 2f, 20f, 14f),
            Powder("iodine", "Iodine", "#5a2d6e", 254f),
            Powder("iron", "Iron", "#606060", 56f),
            Powder("lithium", "Lithium", "#b8a8b0", 7f),
            new("mercury", "Mercury", ReagentCategory.Toxic, "#8a8a96", Matter.Liquid, 200f, 630f, 234f),
            Powder("phosphorus", "Phosphorus", "#832828", 31f),
            Powder("potassium", "Potassium", "#a0a0a0", 39f),
            Powder("radium", "Radium", "#7be07b", 226f),
            Powder("silicon", "Silicon", "#7a8478", 28f),
            Powder("sodium", "Sodium", "#c0c0c0", 23f),
            new("stable_plasma", "Stable Plasma", ReagentCategory.Element, "#c14bd6", Matter.Liquid, 78f, 700f, 200f),
            Powder("sulfur", "Sulfur", "#bf8c00", 32f),
            new("sulfuric_acid", "Sulfuric Acid", ReagentCategory.Toxic, "#c8e04a", Matter.Liquid, 98f, 610f, 200f),

            // The steps.
            new("ammonia", "Ammonia", ReagentCategory.Precursor, "#b0c4a8", Matter.Liquid, 17f, 400f, 195f),
            new("diethylamine", "Diethylamine", ReagentCategory.Precursor, "#604030", Matter.Liquid, 73f, 400f, 223f),
            new("acetone", "Acetone", ReagentCategory.Precursor, "#c8c8c0", Matter.Liquid, 58f, 329f, 178f, 500f),
            new("phenol", "Phenol", ReagentCategory.Precursor, "#e7ea91", Matter.Liquid, 94f, 455f, 200f),
            Powder("ash", "Ash", "#515151", 60f, ReagentCategory.Precursor),
            Powder("salt", "Salt", "#f4f4f4", 58f, ReagentCategory.Precursor),
            new("salt_water", "Saltwater", ReagentCategory.Precursor, "#c8dce8", Matter.Liquid, 18f, 375f, 268f),

            // The medicines.
            Medicine("libital", "Libital", "#ecec8d"),
            Medicine("aiuri", "Aiuri", "#8c93ff"),
            Medicine("convermol", "Convermol", "#ff6464"),
            Medicine("epinephrine", "Epinephrine", "#d2fffa"),
            Medicine("saline_glucose", "Saline-Glucose", "#dcdcdc"),
            Medicine("mannitol", "Mannitol", "#a0a0ff"),
            Medicine("morphine", "Morphine", "#a9fbfb"),

            // /tg/'s mindbreaker toxin, the drug in its "lsd" pill.
            new("lsd", "LSD", ReagentCategory.Toxic, "#b31008", Matter.Liquid, 18f, MedicineBoils, 250f),

            // What the smokes hold (smoking.md §2a, §2b). Nothing on the station makes either.
            new("nicotine", "Nicotine", ReagentCategory.Toxic, "#60a584", Matter.Liquid, 162f, 520f, 194f),
            Medicine("omnizine", "Omnizine", "#dcdcdc"),
        };

        public static readonly Recipe[] Recipes =
        {
            new("oil", 0f, new[] { ("welding_fuel", 1f), ("carbon", 1f), ("hydrogen", 1f) }, ("oil", 3f)),
            new("ammonia", 0f, new[] { ("hydrogen", 3f), ("nitrogen", 1f) }, ("ammonia", 4f)),
            new("diethylamine", 0f, new[] { ("ammonia", 1f), ("ethanol", 1f) }, ("diethylamine", 2f)),
            new("acetone", 0f, new[] { ("oil", 1f), ("welding_fuel", 1f), ("oxygen", 1f) }, ("acetone", 3f)),
            new("phenol", 0f, new[] { ("water", 1f), ("chlorine", 1f), ("oil", 1f) }, ("phenol", 3f)),

            // /tg/ makes ash at 480 K, which is where oil catches fire here.
            new("ash", 460f, new[] { ("oil", 1f) }, ("ash", 1f)),
            new("salt", 0f, new[] { ("sodium", 1f), ("chlorine", 1f) }, ("salt", 2f)),
            new("salt_water", 0f, new[] { ("water", 1f), ("salt", 1f) }, ("salt_water", 2f)),
            new("libital", 0f, new[] { ("phenol", 1f), ("oxygen", 1f), ("nitrogen", 1f) }, ("libital", 3f)),
            new("aiuri", 0f, new[] { ("ammonia", 1f), ("sulfuric_acid", 1f), ("hydrogen", 2f) }, ("aiuri", 4f)),
            new("antitoxin", 380f, new[] { ("ash", 1f), ("salt", 1f) }, ("antitoxin", 2f)),
            new("convermol", 370f, new[] { ("hydrogen", 1f), ("fluorine", 1f), ("oil", 1f) }, ("convermol", 3f)),
            new("epinephrine", 0f, new[]
            {
                ("phenol", 1f), ("acetone", 1f), ("diethylamine", 1f), ("oxygen", 1f), ("chlorine", 1f), ("hydrogen", 1f),
            }, ("epinephrine", 6f)),
            new("saline_glucose", 0f, new[] { ("salt_water", 2f), ("sugar", 1f) }, ("saline_glucose", 3f)),
            new("mannitol", 0f, new[] { ("sugar", 1f), ("hydrogen", 1f), ("water", 1f) }, ("mannitol", 3f)),

            // A batch makes what it used (RecipeTable), so the rest of /tg/'s six parts comes out as water.
            new("morphine", 480f, new[] { ("carbon", 2f), ("hydrogen", 2f), ("ethanol", 1f), ("oxygen", 1f) }, ("morphine", 2f), ("water", 4f)),

            // toxins.dm's mindbreaker, whose multiver is our antitoxin.
            new("lsd", 0f, new[] { ("silicon", 1f), ("hydrogen", 1f), ("antitoxin", 1f) }, ("lsd", 3f)),
        };

        /// <summary>The dose of <paramref name="id"/>, or null for one that does nothing.</summary>
        public static Dose DoseOf(string id) => id switch
        {
            "libital" => new Dose { Medicine = true, Rate = 0.03f, OverdoseMl = 30f, Effects = new[] { (BodyPool.Brute, -5f) } },
            "aiuri" => new Dose { Medicine = true, Rate = 0.03f, OverdoseMl = 30f, Effects = new[] { (BodyPool.Burn, -5f) } },

            // 10 mL takes 0.5 off the radiation load, as the medkit's antitoxin does at once.
            "antitoxin" => new Dose
            {
                Medicine = true, Rate = 0.05f, OverdoseMl = 30f,
                Effects = new[] { (BodyPool.Toxin, -0.04f), (BodyPool.Irradiation, -0.05f) },
            },

            // /tg/'s CONVERMOL_RATIO: a fifth of the oxygen debt it clears comes back as toxin.
            "convermol" => new Dose
            {
                Medicine = true, Rate = 0.05f, OverdoseMl = 35f, Effects = new[] { (BodyPool.OxyDebt, -0.04f) }, ToxinPerRemoved = 0.2f,
            },
            "epinephrine" => new Dose
            {
                Medicine = true, Rate = 0.0125f, OverdoseMl = 30f, Effects = new[] { (BodyPool.OxyDebt, -0.01f) }, HoldsCritical = true,
            },
            "saline_glucose" => new Dose { Medicine = true, Rate = 0.02f, OverdoseMl = 60f, Effects = new[] { (BodyPool.Blood, 0.01f) } },
            "mannitol" => new Dose { Medicine = true, Rate = 0.03f, OverdoseMl = 15f, Effects = new[] { (BodyPool.Brain, -3f) } },
            "morphine" => new Dose { Medicine = true, Rate = 0.01f, OverdoseMl = 30f, PainkillerFromMl = 2f, SedationMl = 10f, Addiction = AddictionKind.Opioid, HooksAfterMl = 30f },

            // Half as good as each of the four medicines it stands in for.
            "omnizine" => new Dose
            {
                Medicine = true, Rate = 0.01f, OverdoseMl = 30f,
                Effects = new[] { (BodyPool.Brute, -2.5f), (BodyPool.Burn, -2.5f), (BodyPool.Toxin, -0.02f), (BodyPool.OxyDebt, -0.02f) },
            },

            // /tg/'s drug_reagents.dm. It clears at the least there is, 0.05 mL a second: a cigarette's 7 mL is felt for over two minutes.
            "nicotine" => new Dose { Rate = 0.003f, OverdoseMl = 15f, Stimulant = true, Addiction = AddictionKind.Nicotine, HooksAfterMl = 10f },

            // No harm and no overdose, as /tg/'s: only the trip, about four minutes of it for 10 mL.
            "lsd" => new Dose { Rate = 0.01f, TripMl = 10f },

            // A healthy body clears 0.03 toxin a second meanwhile, so these are well above what a dose peaks at (plan §5b).
            "sulfuric_acid" => Poison(0.25f),
            "fluorine" or "radium" => Poison(0.2f),
            "mercury" => new Dose { Effects = new[] { (BodyPool.Toxin, 0.2f), (BodyPool.Brain, 0.5f) } },
            "chlorine" or "bromine" or "phenol" or "acetone" or "ammonia" or "diethylamine" or "welding_fuel" or "oil" => Poison(0.1f),
            "lithium" => Poison(0.07f),
            _ => null,
        };

        /// <summary>/tg/'s boozepwr of plain ethanol; it is a chemical here, not one of the bar's drinks.</summary>
        public const float EthanolStrength = 65f;

        private static Dose Poison(float toxinPerMl) => new() { Effects = new[] { (BodyPool.Toxin, toxinPerMl) } };

        private static Chemical Powder(string id, string name, string colour, float molarMass, ReagentCategory category = ReagentCategory.Element) =>
            new(id, name, category, colour, Matter.Powder, molarMass, PowderBoils, PowderFreezes);

        private static Chemical Medicine(string id, string name, string colour) =>
            new(id, name, ReagentCategory.Medicinal, colour, Matter.Liquid, 18f, MedicineBoils, 250f);
    }
}
#endif
