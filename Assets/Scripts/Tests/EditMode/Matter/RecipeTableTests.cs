using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>The compiled recipes (2026-12_matter-model.md Decisions 89–91, 95), on the shipped registry.</summary>
    public sealed class RecipeTableTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private RecipeTable _table;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
            _registry.Initialize();
            _table = new RecipeTable(_registry, _registry.Recipes);
        }

        [Test]
        public void EveryShippedRecipe_Compiles()
        {
            foreach (RecipeDefinition recipe in _registry.Recipes)
            {
                Assert.That(recipe.Validate(), Is.Null, recipe.Id);
                Assert.That(_table.Rows.Any(row => row.Recipe == recipe), Is.True, $"{recipe.Id} has a row");
            }
        }

        [Test]
        public void EveryReagentWithAFlashPoint_BurnsOnAFloor()
        {
            for (ushort reagent = 0; reagent < _registry.Count; reagent++)
            {
                bool flammable = !float.IsInfinity(_registry.Get(reagent).FlashPointKelvin);
                Assert.That(_table.TryGetFloorFire(reagent, out RecipeRow row), Is.EqualTo(flammable), _registry.IdOf(reagent));
                if (flammable)
                {
                    Assert.That(row.Ingredients[0].Reagent, Is.EqualTo(reagent));
                    Assert.That(row.Ingredients[0].Millilitres, Is.EqualTo(1000f));
                }
            }
        }

        [Test]
        public void ThePlasmaFire_IsTheOneAtmosIsTunedOn()
        {
            Assert.That(_table.Gas.Count, Is.EqualTo(1));
            RecipeRow fire = _table.Gas[0];
            Assert.That(_registry.IdOf(fire.Ingredients[0].Reagent), Is.EqualTo("plasma"));
            Assert.That(fire.Ingredients[1].Moles, Is.EqualTo(AtmosFluxConstants.OxygenPerPlasma));
            Assert.That(fire.JoulesPerBatch, Is.EqualTo(AtmosFluxConstants.FireEnergyPerMole));
            Assert.That(_table.ColdestGasKelvin, Is.EqualTo(AtmosFluxConstants.PlasmaIgnitionTemperature));

            foreach (float kelvin in new[] { 373.15f, 450f, 746.3f, 3000f })
            {
                float heat = Mathf.Clamp01((kelvin - AtmosFluxConstants.PlasmaIgnitionTemperature)
                    / AtmosFluxConstants.PlasmaIgnitionTemperature);
                float expected = 10f * AtmosFluxConstants.PlasmaBurnRate * (0.25f + heat) * AtmosConstants.TickInterval;
                Assert.That(fire.Rate.Batches(10f, kelvin, AtmosConstants.TickInterval), Is.EqualTo(expected).Within(1e-5f), $"{kelvin} K");
            }

            Assert.That(fire.Rate.RunsAt(373f), Is.False);
        }

        [Test]
        public void TheRate_NeverPassesTheFuel()
        {
            var rate = new ReactionRate(0f, float.PositiveInfinity, 0.06f, 0.04f, 1f, 0f);
            Assert.That(rate.Batches(1f, 293f, 1f), Is.EqualTo(0.1f).Within(1e-6f));
            Assert.That(rate.Batches(0.01f, 293f, 1f), Is.EqualTo(0.01f));
        }

        // A recipe from before joules a batch must not run at a wrong energy (Decision 90).
        [Test]
        public void ARecipeWithNoEnergyWritten_IsRefused()
        {
            RecipeDefinition recipe = ScriptableObject.CreateInstance<RecipeDefinition>();
            TestReagentRegistry.SetField(recipe, "_id", "old_recipe");
            TestReagentRegistry.SetField(recipe, "_ingredients", new[]
            {
                new RecipeDefinition.RecipeComponent { ReagentId = "water", Amount = 1f },
            });

            LogAssert.Expect(LogType.Warning, new Regex("old_recipe.*joules a batch.*never reacts"));
            var table = new RecipeTable(_registry, new List<RecipeDefinition> { recipe });

            Assert.That(table.Rows, Is.Empty);
            Object.DestroyImmediate(recipe);
        }
    }
}
