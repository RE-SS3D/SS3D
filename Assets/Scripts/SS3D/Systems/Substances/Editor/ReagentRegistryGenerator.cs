#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Systems.Atmospherics;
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
        private static readonly Heat TestHeat = new(38f, 75f, 34f, 6000f, 40000f);

        /// <summary>
        /// The visual profiles the four gas assets carried before phase 1 (oxygen and nitrogen show no haze). Water vapour has
        /// none: it draws through its own texture (Decision 74).
        /// </summary>
        private static GasVisualProfile CoreGasProfile(GasId gas) =>
            gas.Value == AtmosConstants.Oxygen.Value || gas.Value == AtmosConstants.Nitrogen.Value
                || gas.Value == AtmosConstants.WaterVapour.Value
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
            // Phase 3's body slice: a plain poison and its cure, both watery.
            new("toxin", "Toxin", ReagentCategory.Toxic, new Color(0.25f, 0.45f, 0.1f, 0.7f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
            new("antitoxin", "Antitoxin", ReagentCategory.Medicinal, new Color(0.3f, 0.8f, 0.65f, 0.6f), 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity, WaterHeat),
        };

        /// <summary>
        /// What a reagent does in a body (2026-12_matter-model.md phase 3): the share of it a healthy liver clears a second, the
        /// mL in the blood past which it poisons, and its effects per mL a second. A reagent not listed clears 5 % a second,
        /// never overdoses and does nothing else.
        /// </summary>
        private static readonly Dictionary<string, (float Metabolism, float OverdoseMl, ReagentBodyEffect[] Effects)> BodySeeds = new()
        {
            // 10 mL drunk peaks at about 0.5 toxin after half a minute (sick, short of critical); 30 mL at about 3.8.
            ["toxin"] = (0.05f, 1000f, new[] { new ReagentBodyEffect(BodyPool.Toxin, 0.01f) }),
            // 10 mL clears about 0.4 toxin over its minute or so, as the medkit's antitoxin does at once.
            ["antitoxin"] = (0.05f, 30f, new[] { new ReagentBodyEffect(BodyPool.Toxin, -0.002f) }),
            // Breathed in (Decisions 78–79): fitted to phase 0's exposure pins, 0.5 plasma air builds 0.6 toxin in a minute and
            // pure 3.0, while a tenth never builds; it keeps rising a little after, until the liver clears it.
            ["plasma"] = (0.2f, 1000f, new[] { new ReagentBodyEffect(BodyPool.Toxin, 0.003f) }),
        };

        public static void CreateCoreRegistry()
        {
            EnsureFolder("Assets/Content/Systems", "Substances");
            EnsureFolder(RootFolder, "Reagents");
            EnsureFolder(RootFolder, "Recipes");

            var definitions = new List<ReagentDefinition>();
            foreach (ReagentSeed seed in CoreReagents)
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
                serialized.ApplyModifiedPropertiesWithoutUndo();
                definitions.Add(definition);
            }

            RecipeDefinition productC = CreateRecipe(
                $"{RecipesFolder}/Recipe_ProductC.asset",
                "product_c",
                new[] { ("precursor_a", 1f), ("precursor_b", 1f) },
                new[] { ("product_c", 1f) },
                catalyst: null,
                tMin: float.NegativeInfinity,
                tMax: float.PositiveInfinity,
                // 5 mol of precursors make 100 mL of product C (375 J/K): +5 K, as the flat +5 K it had before phase 2.
                energyPerMole: 375f,
                nearMiss: HazardKind.Foam);

            RecipeDefinition heatProduct = CreateRecipe(
                $"{RecipesFolder}/Recipe_HeatProduct.asset",
                "heat_product",
                new[] { ("heat_precursor", 1f), ("water", 1f) },
                new[] { ("heat_product", 1f) },
                catalyst: null,
                tMin: 350f,
                tMax: float.PositiveInfinity,
                // 2.5 mol of precursor and 2.78 of water make 100 mL of heat product (375 J/K): +40 K, as the flat +40 K before.
                energyPerMole: 2842.1f,
                nearMiss: HazardKind.GasRelease);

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
            recipes.arraySize = 2;
            recipes.GetArrayElementAtIndex(0).objectReferenceValue = productC;
            recipes.GetArrayElementAtIndex(1).objectReferenceValue = heatProduct;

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

        private static void WriteBody(SerializedObject serialized, string reagentId)
        {
            (float metabolism, float overdoseMl, ReagentBodyEffect[] effects) = BodySeeds.TryGetValue(reagentId, out var seed)
                ? seed
                : (0.05f, 1000f, System.Array.Empty<ReagentBodyEffect>());
            serialized.FindProperty("_metabolismRate").floatValue = metabolism;
            serialized.FindProperty("_overdoseThresholdMl").floatValue = overdoseMl;
            SerializedProperty array = serialized.FindProperty("_bodyEffects");
            array.arraySize = effects.Length;
            for (int i = 0; i < effects.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("Pool").enumValueIndex = (int)effects[i].Pool;
                element.FindPropertyRelative("PerMlSecond").floatValue = effects[i].PerMlSecond;
            }
        }

        private static RecipeDefinition CreateRecipe(
            string assetPath,
            string id,
            (string id, float amount)[] ingredients,
            (string id, float amount)[] results,
            string catalyst,
            float tMin,
            float tMax,
            float energyPerMole,
            HazardKind nearMiss)
        {
            RecipeDefinition recipe = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(assetPath);
            if (recipe == null)
            {
                recipe = ScriptableObject.CreateInstance<RecipeDefinition>();
                AssetDatabase.CreateAsset(recipe, assetPath);
            }

            var serialized = new SerializedObject(recipe);
            serialized.FindProperty("_id").stringValue = id;
            WriteComponents(serialized.FindProperty("_ingredients"), ingredients);
            WriteComponents(serialized.FindProperty("_results"), results);
            serialized.FindProperty("_catalystReagentId").stringValue = catalyst ?? string.Empty;
            serialized.FindProperty("_minimumTemperatureKelvin").floatValue = tMin;
            serialized.FindProperty("_maximumTemperatureKelvin").floatValue = tMax;
            serialized.FindProperty("_energyPerMole").floatValue = energyPerMole;
            serialized.FindProperty("_nearMissHazard").enumValueIndex = (int)nearMiss;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return recipe;
        }

        private static void WriteComponents(SerializedProperty array, (string id, float amount)[] components)
        {
            array.arraySize = components.Length;
            for (int i = 0; i < components.Length; i++)
            {
                SerializedProperty element = array.GetArrayElementAtIndex(i);
                element.FindPropertyRelative("ReagentId").stringValue = components[i].id;
                element.FindPropertyRelative("RelativeAmount").floatValue = components[i].amount;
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
