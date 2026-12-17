using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using Unity.Collections;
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
                    Assert.That(row.Ingredients[1].Moles, Is.EqualTo(FuelFire.OxygenPerLitre));
                    Assert.That(row.JoulesPerBatch, Is.EqualTo(FuelFire.JoulesPerLitre));
                    Assert.That(row.Rate.Batches(1f, 0f, 1f), Is.EqualTo(FuelFire.Rate.Batches(1f, 0f, 1f)), "the floor burns the same with no ledger");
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

        // Two fires after the same oxygen take turns, the second on what the first left: never more than there is.
        [Test]
        public void TwoGasRecipes_ShareTheirOxygen()
        {
            RecipeDefinition fire = _table.Gas[0].Recipe;
            var table = new RecipeTable(_registry, new List<RecipeDefinition> { fire, fire });
            const int slots = AtmosConstants.MaxGasTypes;
            using var moles = new NativeArray<float>(slots, Allocator.TempJob);
            using var meta = new NativeArray<AtmosCellMeta>(1, Allocator.TempJob);
            using var burn = new NativeArray<float>(1, Allocator.TempJob);
            using var active = new NativeArray<int>(1, Allocator.TempJob);
            using var heats = new NativeArray<float>(AtmosGasTable.SpecificHeats(_registry), Allocator.TempJob);
            using AtmosGasReactions reactions = AtmosGasReactions.From(table, _registry);
            Cell(moles, meta, plasma: 100f, oxygen: 10f);

            // Two seconds at 1,000 K would burn all the plasma in one go; the oxygen is enough for 5 mol.
            reactions.Run(active, moles, meta, burn, heats, AtmosGasTable.SlotCount(_registry), 2f);

            Assert.That(reactions.Count, Is.EqualTo(2));
            Assert.That(moles[AtmosConstants.Oxygen.Value], Is.EqualTo(0f).Within(1e-4f));
            Assert.That(moles[AtmosConstants.Plasma.Value], Is.EqualTo(95f).Within(1e-3f));
            Assert.That(moles[AtmosConstants.CarbonDioxide.Value], Is.EqualTo(5f).Within(1e-3f));

            // Short steps: the second recipe burns the same share of what the first left, so two act as a faster one.
            Cell(moles, meta, plasma: 10f, oxygen: 200f);
            reactions.Run(active, moles, meta, burn, heats, AtmosGasTable.SlotCount(_registry), AtmosConstants.TickInterval);
            float burned = 10f - moles[AtmosConstants.Plasma.Value];
            Assert.That(200f - moles[AtmosConstants.Oxygen.Value], Is.EqualTo(2f * burned).Within(1e-3f));
            Assert.That(moles[AtmosConstants.CarbonDioxide.Value], Is.EqualTo(burned).Within(1e-4f));
        }

        private static void Cell(NativeArray<float> moles, NativeArray<AtmosCellMeta> meta, float plasma, float oxygen)
        {
            for (int slot = 0; slot < moles.Length; slot++)
            {
                moles[slot] = 0f;
            }

            moles[AtmosConstants.Plasma.Value] = plasma;
            moles[AtmosConstants.Oxygen.Value] = oxygen;
            meta[0] = new AtmosCellMeta { Temperature = 1000f, Volume = AtmosConstants.CellVolume, State = AtmosCellState.Active };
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
