#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Substances.Editor
{
    /// <summary>
    /// Generates core <see cref="ReagentDefinition"/> assets and <see cref="ReagentRegistry"/>. How a reagent lies on a floor
    /// (<see cref="FloorLiquidTraits"/>) is tuned on its asset, and kept as it is there. The four core gases come first, in
    /// <see cref="AtmosGasTable.CoreReagentIds"/> order, and take their molar mass, specific heat and panel look from
    /// <see cref="GasDefaults"/> (2026-12_matter-model.md phase 1).
    /// Tier B — no MenuItem; call from batch or substances content recipes.
    /// BatchMode: <c>-executeMethod SS3D.Systems.Substances.Editor.ReagentRegistryGenerator.CreateCoreRegistry</c>
    /// </summary>
    public static class ReagentRegistryGenerator
    {
        private const string RootFolder = "Assets/Content/Systems/Substances";
        private const string ReagentsFolder = RootFolder + "/Reagents";
        private const string RecipesFolder = RootFolder + "/Recipes";
        private const string RegistryPath = RootFolder + "/CoreReagentRegistry.asset";

        private readonly struct ReagentSeed
        {
            public readonly string Id;
            public readonly string DisplayName;
            public readonly ReagentCategory Category;
            public readonly Color Color;
            public readonly float MolarMass;
            public readonly float MlPerMole;
            public readonly float BoilK;
            public readonly float FreezeK;
            public readonly float FlashK;
            public readonly Heat Heat;

            public ReagentSeed(
                string id,
                string displayName,
                ReagentCategory category,
                Color color,
                float molarMass,
                float mlPerMole,
                float boilK,
                float freezeK,
                float flashK,
                Heat heat)
            {
                Id = id;
                DisplayName = displayName;
                Category = category;
                Color = color;
                MolarMass = molarMass;
                MlPerMole = mlPerMole;
                BoilK = boilK;
                FreezeK = freezeK;
                FlashK = flashK;
                Heat = heat;
            }
        }

        /// <summary>
        /// Heat capacity per phase in J/(mol·K), and latent heats in J/mol. Liquid and solid ones are real-world; a gas atmos
        /// carries keeps its tuned atmos specific heat (<see cref="GasDefaults"/>), and the rest have their real one.
        /// </summary>
        private readonly struct Heat
        {
            public readonly float Solid;
            public readonly float Liquid;
            public readonly float Gas;
            public readonly float Fusion;
            public readonly float Vaporisation;

            public Heat(float solid, float liquid, float gas, float fusion, float vaporisation)
            {
                Solid = solid;
                Liquid = liquid;
                Gas = gas;
                Fusion = fusion;
                Vaporisation = vaporisation;
            }
        }

        private static readonly Heat WaterHeat = new(38f, 75.3f, 33.6f, 6010f, 40650f);

        /// <summary>Water itself: its vapour is atmos gas 4 at /tg/'s tuned heat (Decision 74), not the real 33.6.</summary>
        private static readonly Heat WaterVapourHeat = new(38f, 75.3f, 50.694052f, 6010f, 40650f);
        private static readonly Heat PowderHeat = new(25f, 30f, 20f, 8000f, 200000f);
        private static readonly Heat ColdGasHeat = new(30f, 50f, 30f, 1000f, 10000f);
        private static readonly Heat TestHeat = new(38f, 75f, 34f, 6000f, 40000f);

        /// <summary>
        /// The visual profiles the four gas assets carried before phase 1 (oxygen and nitrogen show no haze). Water vapour and
        /// tobacco smoke have none: they draw through a texture of their own (Decision 74).
        /// </summary>
        private static GasVisualProfile CoreGasProfile(GasId gas) =>
            gas.Value == AtmosConstants.Oxygen.Value || gas.Value == AtmosConstants.Nitrogen.Value
                || gas.Value == AtmosConstants.WaterVapour.Value || gas.Value == AtmosConstants.TobaccoSmoke.Value
                ? GasVisualProfile.Invisible
                : GasVisualProfileBuilder.CoreDefaultProfile(gas.Value);

        private static readonly ReagentSeed[] CoreReagents =
        {
            new("oxygen", "Oxygen", ReagentCategory.Element, new Color(0.55f, 0.76f, 0.83f, 0.33f), 32f, 22.4f, 90f, 54f, float.PositiveInfinity, new Heat(46f, 53f, 2.5347026f, 444f, 6820f)),
            new("nitrogen", "Nitrogen", ReagentCategory.Element, new Color(0.8f, 0.84f, 0.9f, 0.2f), 28f, 22.4f, 77f, 63f, float.PositiveInfinity, new Heat(46f, 57f, 25.347026f, 720f, 5560f)),
            // Sublimes at 1 atm: frozen below 195 K and a gas above; its two latent heats add up to sublimation's.
            new("carbon_dioxide", "Carbon Dioxide", ReagentCategory.Element, new Color(0.7f, 0.72f, 0.75f, 0.2f), 44f, 22.4f, 195f, 195f, float.PositiveInfinity, new Heat(47f, 85f, 3.8020539f, 9020f, 16200f)),
            // Its molar mass is the gas's (78), which atmos uses; the 40 it had as a reagent was read by nothing.
            new("plasma", "Plasma", ReagentCategory.Element, new Color(0.85f, 0.2f, 0.85f, 0.4f), 78f, 22.4f, 400f, 100f, 350f, new Heat(40f, 60f, 12.673513f, 4000f, 20000f)),
            new("water", "Water", ReagentCategory.Drink, new Color(0.4f, 0.6f, 0.9f, 0.35f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterVapourHeat),
            new("blood", "Blood", ReagentCategory.Organic, new Color(0.45f, 0.05f, 0.08f, 0.9f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("welding_fuel", "Welding Fuel", ReagentCategory.Fuel, new Color(0.35f, 0.3f, 0.1f, 0.85f), 200f, 250f, 520f, 230f, 330f, new Heat(70f, 112f, 65f, 4900f, 38600f)),
            new("space_cola", "Space Cola", ReagentCategory.Drink, new Color(0.2f, 0.1f, 0.03f, 0.9f), 20f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("precursor_a", "Precursor A", ReagentCategory.Precursor, new Color(0.7f, 0.85f, 0.3f, 0.5f), 30f, 20f, 400f, 250f, float.PositiveInfinity, TestHeat),
            new("precursor_b", "Precursor B", ReagentCategory.Precursor, new Color(0.3f, 0.5f, 0.9f, 0.5f), 30f, 20f, 400f, 250f, float.PositiveInfinity, TestHeat),
            new("product_c", "Product C", ReagentCategory.Medicinal, new Color(0.2f, 0.8f, 0.5f, 0.55f), 40f, 20f, 400f, 250f, float.PositiveInfinity, TestHeat),
            new("heat_precursor", "Heat Precursor", ReagentCategory.Precursor, new Color(0.9f, 0.5f, 0.2f, 0.5f), 30f, 20f, 400f, 250f, float.PositiveInfinity, TestHeat),
            new("heat_product", "Heat Product", ReagentCategory.Industrial, new Color(0.95f, 0.7f, 0.2f, 0.55f), 40f, 20f, 400f, 250f, 360f, TestHeat),
            new("volatile_x", "Volatile X", ReagentCategory.Toxic, new Color(0.9f, 0.1f, 0.1f, 0.6f), 25f, 20f, 350f, 200f, 300f, TestHeat),
            new("volatile_y", "Volatile Y", ReagentCategory.Toxic, new Color(0.1f, 0.9f, 0.2f, 0.6f), 25f, 20f, 350f, 200f, 300f, TestHeat),
            new("oil", "Oil", ReagentCategory.Industrial, new Color(0.08f, 0.07f, 0.05f, 0.95f), 250f, 280f, 620f, 250f, 480f, new Heat(400f, 500f, 300f, 30000f, 70000f)),
            new("lube", "Space Lube", ReagentCategory.Industrial, new Color(0f, 0.61f, 0.66f, 0.6f), 90f, 72f, 560f, 255f, float.PositiveInfinity, new Heat(110f, 135f, 100f, 10000f, 45000f)),
            new("vomit", "Vomit", ReagentCategory.Organic, new Color(0.88f, 0.82f, 0.4f, 0.95f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("urine", "Urine", ReagentCategory.Organic, new Color(0.9f, 0.78f, 0.2f, 0.5f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("feces", "Feces", ReagentCategory.Organic, new Color(0.3f, 0.19f, 0.08f, 1f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            // Phase 3's body slice: a plain poison and its cure, both watery; the cure boils above the 380 K it is made at.
            new("toxin", "Toxin", ReagentCategory.Toxic, new Color(0.25f, 0.45f, 0.1f, 0.7f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("antitoxin", "Antitoxin", ReagentCategory.Medicinal, new Color(0.3f, 0.8f, 0.65f, 0.6f), 18f, 18f, 600f, 273.15f, float.PositiveInfinity, WaterHeat),
            // /tg/'s space_cleaner, #A5F0EE: what the janitor's spray bottle holds. Watery, and it doesn't slip.
            new("space_cleaner", "Space Cleaner", ReagentCategory.Industrial, new Color(0.647f, 0.941f, 0.933f, 0.5f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            // What a smoke gives off as it burns (smoking.md §6a). Only ever a gas: it boils and freezes where oxygen does.
            new("tobacco_smoke", "Tobacco Smoke", ReagentCategory.Organic, new Color(0.66f, 0.64f, 0.6f, 0.35f), 30f, 22.4f, 90f, 54f, float.PositiveInfinity, new Heat(46f, 53f, 25.347026f, 444f, 6820f)),
        };

        /// <summary>
        /// What a reagent does in a body (2026-12_matter-model.md phase 3): the share of it a healthy liver clears a second, the
        /// mL in the blood past which it poisons, and its effects per mL a second. A reagent not listed clears 5 % a second,
        /// never overdoses and does nothing else.
        /// </summary>
        private static readonly Dictionary<string, (float Metabolism, float OverdoseMl, ReagentBodyEffect[] Effects)> BodySeeds = new()
        {
            // Slower than most, so water drunk with a drink is still there to dilute it (chemistry.md §8a).
            ["water"] = (0.01f, 1000f, System.Array.Empty<ReagentBodyEffect>()),
            // 10 mL drunk peaks at about 0.5 toxin after half a minute (sick, short of critical); 30 mL at about 3.8.
            ["toxin"] = (0.05f, 1000f, new[] { new ReagentBodyEffect(BodyPool.Toxin, 0.01f) }),
            // Poisonous to drink, as /tg/'s is, a third as much as the plain toxin.
            ["space_cleaner"] = (0.05f, 1000f, new[] { new ReagentBodyEffect(BodyPool.Toxin, 0.0033f) }),
            // Breathed in (Decision 102): any plasma in the air builds, as in /tg/, as nothing recovers while it is in the blood.
            // Critical in about 9 minutes at 5 % of the air, 2 at 22 %, 1 at half and half a minute pure.
            ["plasma"] = (0.2f, 1000f, new[] { new ReagentBodyEffect(BodyPool.Toxin, 0.001f, stopsToxinRecovery: true) }),
        };

        public static void CreateCoreRegistry()
        {
            EnsureFolder("Assets/Content/Systems", "Substances");
            EnsureFolder(RootFolder, "Reagents");
            EnsureFolder(RootFolder, "Recipes");

            var definitions = new List<ReagentDefinition>();
            foreach (ReagentSeed seed in AllSeeds())
            {
                string assetPath = $"{ReagentsFolder}/Reagent_{seed.Id}.asset";
                ReagentDefinition definition = AssetDatabase.LoadAssetAtPath<ReagentDefinition>(assetPath);
                if (definition == null)
                {
                    definition = ScriptableObject.CreateInstance<ReagentDefinition>();
                    AssetDatabase.CreateAsset(definition, assetPath);
                }

                var serialized = new SerializedObject(definition);
                serialized.FindProperty("_id").stringValue = seed.Id;
                serialized.FindProperty("_displayName").stringValue = seed.DisplayName;
                serialized.FindProperty("_category").enumValueIndex = (int)seed.Category;
                serialized.FindProperty("_color").colorValue = seed.Color;
                serialized.FindProperty("_molarMass").floatValue = seed.MolarMass;
                serialized.FindProperty("_millilitersPerMole").floatValue = seed.MlPerMole;
                serialized.FindProperty("_boilingPointKelvin").floatValue = seed.BoilK;
                serialized.FindProperty("_freezingPointKelvin").floatValue = seed.FreezeK;
                serialized.FindProperty("_flashPointKelvin").floatValue = seed.FlashK;
                serialized.FindProperty("_solidHeatCapacity").floatValue = seed.Heat.Solid;
                serialized.FindProperty("_liquidHeatCapacity").floatValue = seed.Heat.Liquid;
                serialized.FindProperty("_gasHeatCapacity").floatValue = seed.Heat.Gas;
                serialized.FindProperty("_latentHeatOfFusion").floatValue = seed.Heat.Fusion;
                serialized.FindProperty("_latentHeatOfVaporisation").floatValue = seed.Heat.Vaporisation;
                WriteGasForm(serialized, seed.Id);
                WriteBody(serialized, seed.Id);
                WriteDrink(serialized, seed.Id);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                definitions.Add(definition);
            }

            var recipeAssets = new List<RecipeDefinition>(CreateCoreRecipes());
            foreach (DrinkSeeds.Mix mix in DrinkSeeds.Mixes)
            {
                recipeAssets.Add(CreateMix(mix));
            }

            foreach (MedicineSeeds.Recipe recipe in MedicineSeeds.Recipes.Concat(BotanySeeds.Recipes))
            {
                recipeAssets.Add(CreateRecipe($"Chem_{recipe.Id}", recipe.Id, 0f, System.Array.ConvertAll(recipe.From, part => Ml(part.Id, part.Parts)),
                    System.Array.ConvertAll(recipe.Makes, part => Ml(part.Id, part.Parts)),
                    recipe.MinimumKelvin > 0f ? recipe.MinimumKelvin : float.NegativeInfinity));
            }

            ReagentRegistry registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            if (registry == null)
            {
                registry = ScriptableObject.CreateInstance<ReagentRegistry>();
                AssetDatabase.CreateAsset(registry, RegistryPath);
            }

            var registrySerialized = new SerializedObject(registry);
            SerializedProperty array = registrySerialized.FindProperty("_definitions");
            array.arraySize = definitions.Count;
            for (int i = 0; i < definitions.Count; i++)
            {
                array.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
            }

            SerializedProperty recipes = registrySerialized.FindProperty("_recipes");
            recipes.arraySize = recipeAssets.Count;
            for (int i = 0; i < recipeAssets.Count; i++)
            {
                recipes.GetArrayElementAtIndex(i).objectReferenceValue = recipeAssets[i];
            }

            SerializedProperty pairs = registrySerialized.FindProperty("_incompatiblePairs");
            pairs.arraySize = 1;
            SerializedProperty pair0 = pairs.GetArrayElementAtIndex(0);
            pair0.FindPropertyRelative("ReagentIdA").stringValue = "volatile_x";
            pair0.FindPropertyRelative("ReagentIdB").stringValue = "volatile_y";
            pair0.FindPropertyRelative("Hazard").enumValueIndex = (int)HazardKind.SmallBlast;
            registrySerialized.ApplyModifiedPropertiesWithoutUndo();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ReagentRegistryGenerator] Wrote {definitions.Count} reagents and registry at {RegistryPath}.");
        }

        /// <summary>
        /// The core gases' gas form from <see cref="GasDefaults"/>, which must agree with the seed's molar mass and gas heat
        /// capacity; every other reagent has none.
        /// </summary>
        private static void WriteGasForm(SerializedObject serialized, string reagentId)
        {
            SerializedProperty form = serialized.FindProperty("_gasForm");
            int slot = System.Array.IndexOf(AtmosGasTable.CoreReagentIds, reagentId);
            form.FindPropertyRelative("_enabled").boolValue = slot >= 0;
            if (slot < 0)
            {
                return;
            }

            GasDefault gas = GasDefaults.Core[slot];
            if (!Mathf.Approximately(serialized.FindProperty("_molarMass").floatValue, gas.MolarMass)
                || !Mathf.Approximately(serialized.FindProperty("_gasHeatCapacity").floatValue, gas.SpecificHeat))
            {
                Debug.LogError($"[ReagentRegistryGenerator] {reagentId}'s seed disagrees with GasDefaults' {gas.DisplayName}.");
            }

            form.FindPropertyRelative("_symbol").stringValue = gas.Symbol;
            form.FindPropertyRelative("_panelColor").colorValue = gas.PanelColor;
            form.FindPropertyRelative("_toxic").boolValue = gas.Toxic;
            form.FindPropertyRelative("_condenses").boolValue = gas.Condenses;
            GasVisualProfile profile = CoreGasProfile(new GasId(gas.Id));
            SerializedProperty visual = form.FindPropertyRelative("_visualProfile");
            visual.FindPropertyRelative("ScatterColor").colorValue = profile.ScatterColor;
            visual.FindPropertyRelative("ScatterStrength").floatValue = profile.ScatterStrength;
            visual.FindPropertyRelative("EmissionColor").colorValue = profile.EmissionColor;
            visual.FindPropertyRelative("EmissionIntensity").floatValue = profile.EmissionIntensity;
            visual.FindPropertyRelative("DistortionScale").floatValue = profile.DistortionScale;
            visual.FindPropertyRelative("TurbulenceScale").floatValue = profile.TurbulenceScale;
            visual.FindPropertyRelative("GroundPool").floatValue = profile.GroundPool;
        }

        // The core reagents keep their places; the drinks, the chemist's and then hydroponics' follow. Every drink is watery, so it warms,
        // chills and freezes as water does.
        private static IEnumerable<ReagentSeed> AllSeeds()
        {
            foreach (ReagentSeed seed in CoreReagents)
            {
                yield return seed;
            }

            foreach (DrinkSeeds.Drink drink in DrinkSeeds.Drinks)
            {
                if (!ColorUtility.TryParseHtmlString(drink.Colour, out Color colour))
                {
                    Debug.LogError($"[ReagentRegistryGenerator] {drink.Id}'s colour {drink.Colour} isn't one.");
                }

                colour.a = drink.Opacity;
                yield return new ReagentSeed(drink.Id, drink.DisplayName, ReagentCategory.Drink, colour, 18f, 18f, 373.15f, 273.15f,
                    float.PositiveInfinity, WaterHeat);
            }

            foreach (MedicineSeeds.Chemical chemical in MedicineSeeds.Chemicals.Concat(BotanySeeds.Chemicals))
            {
                if (!ColorUtility.TryParseHtmlString(chemical.Colour, out Color colour))
                {
                    Debug.LogError($"[ReagentRegistryGenerator] {chemical.Id}'s colour {chemical.Colour} isn't one.");
                }

                (float mlPerMole, float opacity, Heat heat) = chemical.Matter switch
                {
                    MedicineSeeds.Matter.Gas => (22.4f, 0.35f, ColdGasHeat),
                    MedicineSeeds.Matter.Powder => (10f, 1f, PowderHeat),
                    _ => (18f, 0.6f, WaterHeat),
                };
                colour.a = opacity;
                yield return new ReagentSeed(chemical.Id, chemical.DisplayName, chemical.Category, colour, chemical.MolarMass, mlPerMole,
                    chemical.BoilK, chemical.FreezeK, chemical.FlashK, heat);
            }
        }

        private static void WriteDrink(SerializedObject serialized, string reagentId)
        {
            DrinkSeeds.Drink drink = System.Array.Find(DrinkSeeds.Drinks, d => d.Id == reagentId);
            float strength = reagentId == "ethanol" ? MedicineSeeds.EthanolStrength : drink.AlcoholStrength;
            serialized.FindProperty("_alcoholStrength").floatValue = strength;
            if (strength > 0f)
            {
                serialized.FindProperty("_metabolismRate").floatValue = SS3D.Systems.Health.Drunkenness.AlcoholMetabolismRate;
            }
        }

        private static RecipeDefinition CreateMix(DrinkSeeds.Mix mix)
        {
            float parts = 0f;
            foreach ((string _, float share) in mix.From)
            {
                parts += share;
            }

            return CreateRecipe($"Drink_{mix.Makes}", mix.Makes, 0f, System.Array.ConvertAll(mix.From, part => Ml(part.Id, part.Parts)),
                new[] { Ml(mix.Makes, parts) }, float.NegativeInfinity);
        }

        private static void WriteBody(SerializedObject serialized, string reagentId)
        {
            (float metabolism, float overdoseMl, ReagentBodyEffect[] effects) = BodySeeds.TryGetValue(reagentId, out var seed)
                ? seed
                : (0.05f, 1000f, System.Array.Empty<ReagentBodyEffect>());
            MedicineSeeds.Dose dose = MedicineSeeds.DoseOf(reagentId) ?? BotanySeeds.DoseOf(reagentId);
            if (dose != null)
            {
                metabolism = dose.Rate;
                overdoseMl = dose.OverdoseMl;
                effects = System.Array.ConvertAll(dose.Effects,
                    effect => new ReagentBodyEffect(effect.Pool, effect.PerMl * dose.Rate) { ToxinPerRemoved = dose.ToxinPerRemoved });
            }

            serialized.FindProperty("_clearsWithoutLiver").boolValue = dose is { Medicine: true };
            serialized.FindProperty("_holdsCritical").boolValue = dose is { HoldsCritical: true };
            serialized.FindProperty("_painkillerFromMl").floatValue = dose?.PainkillerFromMl ?? 0f;
            serialized.FindProperty("_sedationMl").floatValue = dose?.SedationMl ?? 0f;
            serialized.FindProperty("_tripMl").floatValue = dose?.TripMl ?? 0f;
            serialized.FindProperty("_isStimulant").boolValue = dose is { Stimulant: true };
            serialized.FindProperty("_addiction").enumValueIndex = (int)(dose?.Addiction ?? AddictionKind.None);
            serialized.FindProperty("_hooksAfterMl").floatValue = dose?.HooksAfterMl ?? 0f;
            serialized.FindProperty("_metabolismRate").floatValue = metabolism;
            serialized.FindProperty("_overdoseThresholdMl").floatValue = overdoseMl;
            SerializedProperty array = serialized.FindProperty("_bodyEffects");
            array.arraySize = effects.Length;
            for (int i = 0; i < effects.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Pool").enumValueIndex = (int)effects[i].Pool;
                element.FindPropertyRelative("PerMlSecond").floatValue = effects[i].PerMlSecond;
                element.FindPropertyRelative("StopsToxinRecovery").boolValue = effects[i].StopsToxinRecovery;
                element.FindPropertyRelative("ToxinPerRemoved").floatValue = effects[i].ToxinPerRemoved;
            }
        }

        /// <summary>The recipes, each a batch as written (2026-12_matter-model.md Decision 90).</summary>
        private static RecipeDefinition[] CreateCoreRecipes() => new[]
        {
            // 100 mL of product C holds 375 J/K: +5 K, as before phase 2.
            CreateRecipe("ProductC", "product_c", 1875f, new[] { Ml("precursor_a", 50f), Ml("precursor_b", 50f) },
                new[] { Ml("product_c", 100f) }, float.NegativeInfinity),

            // 100 mL of heat product holds 375 J/K: +40 K, as before phase 2.
            CreateRecipe("HeatProduct", "heat_product", 15000f, new[] { Ml("heat_precursor", 50f), Ml("water", 50f) },
                new[] { Ml("heat_product", 100f) }, 350f),

            CreateRecipe("PlasmaFire", "plasma_fire", AtmosFluxConstants.FireEnergyPerMole,
                new[] { Mol("plasma", 1f), Mol("oxygen", AtmosFluxConstants.OxygenPerPlasma) }, new[] { Mol("carbon_dioxide", 1f) },
                AtmosFluxConstants.PlasmaIgnitionTemperature, RecipePlaces.Gas, share: AtmosFluxConstants.PlasmaBurnRate,
                scaleAtMinimum: AtmosFluxConstants.PlasmaScaleAtIgnition, ramp: AtmosFluxConstants.PlasmaIgnitionTemperature),

            CreateRecipe("FuelFire", "fuel_fire", FuelFire.JoulesPerLitre,
                new[] { Ml(RecipeDefinition.AnyFlammable, 1000f), Mol("oxygen", FuelFire.OxygenPerLitre) },
                new[] { Mol("carbon_dioxide", FuelFire.OxygenPerLitre) }, float.NegativeInfinity, RecipePlaces.Floor, share: FuelFire.SharePerSecond,
                flat: FuelFire.LitresPerSecond),
        };

        private static RecipeDefinition.RecipeComponent Ml(string id, float amount) =>
            new() { ReagentId = id, Amount = amount, Unit = RecipeUnit.Millilitres };

        private static RecipeDefinition.RecipeComponent Mol(string id, float amount) =>
            new() { ReagentId = id, Amount = amount, Unit = RecipeUnit.Moles };

        private static RecipeDefinition CreateRecipe(
            string assetName,
            string id,
            float joulesPerBatch,
            RecipeDefinition.RecipeComponent[] ingredients,
            RecipeDefinition.RecipeComponent[] results,
            float minimumKelvin,
            RecipePlaces places = RecipePlaces.Container,
            float share = 0f,
            float flat = 0f,
            float scaleAtMinimum = 1f,
            float ramp = 0f)
        {
            string assetPath = $"{RecipesFolder}/Recipe_{assetName}.asset";
            RecipeDefinition recipe = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(assetPath);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<RecipeDefinition>();
                AssetDatabase.CreateAsset(recipe, assetPath);
            }

            var serialized = new SerializedObject(recipe);
            serialized.FindProperty("_id").stringValue = id;
            serialized.FindProperty("_mode").enumValueIndex = (int)(places == RecipePlaces.Container ? RecipeMode.Instant : RecipeMode.Rate);
            serialized.FindProperty("_places").intValue = (int)places;
            WriteComponents(serialized.FindProperty("_ingredients"), ingredients);
            WriteComponents(serialized.FindProperty("_results"), results);
            serialized.FindProperty("_catalystReagentId").stringValue = string.Empty;
            serialized.FindProperty("_minimumTemperatureKelvin").floatValue = minimumKelvin;
            serialized.FindProperty("_maximumTemperatureKelvin").floatValue = float.PositiveInfinity;
            serialized.FindProperty("_joulesPerBatch").floatValue = joulesPerBatch;
            serialized.FindProperty("_needsFlame").boolValue = places == RecipePlaces.Floor;
            serialized.FindProperty("_sharePerSecond").floatValue = share;
            serialized.FindProperty("_flatBatchesPerSecond").floatValue = flat;
            serialized.FindProperty("_scaleAtMinimum").floatValue = scaleAtMinimum;
            serialized.FindProperty("_rampKelvin").floatValue = ramp;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (recipe.Validate() is string wrong)
            {
                Debug.LogError($"[ReagentRegistryGenerator] Recipe {id} {wrong}.");
            }

            return recipe;
        }

        private static void WriteComponents(SerializedProperty array, RecipeDefinition.RecipeComponent[] components)
        {
            array.arraySize = components.Length;
            for (int i = 0; i < components.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("ReagentId").stringValue = components[i].ReagentId;
                element.FindPropertyRelative("Amount").floatValue = components[i].Amount;
                element.FindPropertyRelative("Unit").enumValueIndex = (int)components[i].Unit;
            }
        }

        private static void EnsureFolder(string parent, string name)
        {
            string path = $"{parent}/{name}";
            if (!AssetDatabase.IsValidFolder(path))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
#endif
