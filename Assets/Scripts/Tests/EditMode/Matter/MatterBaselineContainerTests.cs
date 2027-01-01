using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's container baselines (2026-12_matter-model.md, phase 0): every reagent's physical numbers, which phase
    /// 1 keeps while it moves the gases onto reagents, and what the two real recipes do to a 100 mL batch, which phase 2's
    /// energy per mole matches: the energy over the batch's own heat capacity after it reacts.
    /// </summary>
    public sealed class MatterBaselineContainerTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        // Id, molar mass, mL per mole, boiling, freezing and flash points (K); +inf where it has none.
        private static readonly (string Id, float MolarMass, float MlPerMole, float Boils, float Freezes, float Flash)[] Reagents =
        {
            ("oxygen", 32f, 22.4f, 90f, 54f, float.PositiveInfinity),
            // Phase 1 added nitrogen and carbon dioxide as the gases became reagents.
            ("nitrogen", 28f, 22.4f, 77f, 63f, float.PositiveInfinity),
            ("carbon_dioxide", 44f, 22.4f, 195f, 195f, float.PositiveInfinity),
            // Phase 1: the gas's molar mass (78), which atmos reads; the reagent's 40 was read by nothing.
            ("plasma", 78f, 22.4f, 400f, 100f, 350f),
            ("water", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            ("blood", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            // Phase 4 (owner, 2026-12-15): 250 mL a mole, a fuel's density; #1786's 1 made a litre 1,000 mol and 27 times water's heat.
            ("welding_fuel", 200f, 250f, 520f, 230f, 330f),
            ("space_cola", 20f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            ("precursor_a", 30f, 20f, 400f, 250f, float.PositiveInfinity),
            ("precursor_b", 30f, 20f, 400f, 250f, float.PositiveInfinity),
            ("product_c", 40f, 20f, 400f, 250f, float.PositiveInfinity),
            ("heat_precursor", 30f, 20f, 400f, 250f, float.PositiveInfinity),
            ("heat_product", 40f, 20f, 400f, 250f, 360f),
            ("volatile_x", 25f, 20f, 350f, 200f, 300f),
            ("volatile_y", 25f, 20f, 350f, 200f, 300f),
            ("lube", 90f, 72f, 560f, 255f, float.PositiveInfinity),
            ("oil", 250f, 280f, 620f, 250f, 480f),
            ("vomit", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            ("urine", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            ("feces", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            // Phase 3 added a toxin and an antitoxin for the body slice; the chemist makes antitoxin at 380 K, so it boils above that.
            ("toxin", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            ("antitoxin", 18f, 18f, 600f, 273.15f, float.PositiveInfinity),
            // The janitor's spray bottle (2026-12-22): water, as far as physics goes.
            ("space_cleaner", 18f, 18f, 373.15f, 273.15f, float.PositiveInfinity),
            // What cigarettes give off (2026-12-26): only ever a gas.
            ("tobacco_smoke", 30f, 22.4f, 90f, 54f, float.PositiveInfinity),
        };

        private ReagentRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
        }

        [Test]
        public void EveryReagent_KeepsItsPhysicalNumbers()
        {
            var byId = new Dictionary<string, ReagentDefinition>();
            foreach (ReagentDefinition reagent in _registry.Definitions)
            {
                // The bar's drinks are checked by DrinkContentTests, the chemist's reagents by MedicineContentTests, the crops' by BotanyContentTests.
                if (System.Array.Exists(Reagents, r => r.Id == reagent.Id) || (reagent.Category != ReagentCategory.Drink
                    && !System.Array.Exists(SS3D.Systems.Substances.Editor.MedicineSeeds.Chemicals, c => c.Id == reagent.Id)
                    && !System.Array.Exists(SS3D.Systems.Substances.Editor.BotanySeeds.Chemicals, c => c.Id == reagent.Id)))
                {
                    byId[reagent.Id] = reagent;
                }
            }

            Assert.That(byId.Keys, Is.EquivalentTo(System.Array.ConvertAll(Reagents, r => r.Id)), "a reagent was added or removed: pin it here");
            foreach ((string id, float molarMass, float mlPerMole, float boils, float freezes, float flash) in Reagents)
            {
                ReagentDefinition reagent = byId[id];
                Assert.That(reagent.MolarMass, Is.EqualTo(molarMass), id);
                Assert.That(reagent.MillilitersPerMole, Is.EqualTo(mlPerMole), id);
                Assert.That(reagent.BoilingPointKelvin, Is.EqualTo(boils), id);
                Assert.That(reagent.FreezingPointKelvin, Is.EqualTo(freezes), id);
                Assert.That(reagent.FlashPointKelvin, Is.EqualTo(flash), id);
            }
        }

        [Test]
        public void ProductC_From100Ml_WarmsByWhatItDoesToday()
        {
            var mixture = new List<MixtureEntry> { Entry("precursor_a", 50f), Entry("precursor_b", 50f) };

            ReactionResult result = Resolver().Resolve(mixture, temperatureKelvin: 293.15f);

            Assert.That(result.Outcome, Is.EqualTo(ReactionOutcome.Success));
            MatterPin.Within("recipe.product_c.kelvin", KelvinOver(result, mixture), 5f, 0.01f);
            MatterPin.Near("recipe.product_c.ml", MixtureOperations.GetVolume(mixture, _registry.IndexOf("product_c")), 100f, 0.1f);
            MatterPin.Near("recipe.product_c.total_ml", MixtureOperations.TotalVolumeMl(mixture), 100f, 0.1f);
        }

        [Test]
        public void HeatProduct_From100Ml_WarmsByWhatItDoesToday_AndWaitsBelowItsHeat()
        {
            var hot = new List<MixtureEntry> { Entry("heat_precursor", 50f), Entry("water", 50f) };
            var cold = new List<MixtureEntry> { Entry("heat_precursor", 50f), Entry("water", 50f) };

            ReactionResult warmed = Resolver().Resolve(hot, temperatureKelvin: 360f);
            ReactionResult missed = Resolver().Resolve(cold, temperatureKelvin: 340f);

            Assert.That(warmed.Outcome, Is.EqualTo(ReactionOutcome.Success));
            MatterPin.Within("recipe.heat_product.kelvin", KelvinOver(warmed, hot), 40f, 0.01f);
            MatterPin.Near("recipe.heat_product.ml", MixtureOperations.GetVolume(hot, _registry.IndexOf("heat_product")), 100f, 0.1f);
            Assert.That(missed.Outcome, Is.EqualTo(ReactionOutcome.Idle));
            Assert.That(missed.AwaitsTemperature, Is.True);
            Assert.That(MixtureOperations.TotalVolumeMl(cold), Is.EqualTo(100f).Within(1e-3f), "waiting changes nothing");
        }

        private ReactionResolver Resolver() => new(_registry, _registry.Recipes);

        /// <summary>What the reaction's energy does to the batch's temperature, vessel aside.</summary>
        private float KelvinOver(ReactionResult result, List<MixtureEntry> mixture) =>
            result.EnergyJoules / ContainerHeat.ContentsHeatCapacity(mixture, _registry);

        private MixtureEntry Entry(string id, float volumeMl) => new(_registry.IndexOf(id), volumeMl);
    }
}
