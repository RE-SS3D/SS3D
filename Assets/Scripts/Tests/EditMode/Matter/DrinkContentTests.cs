using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Substances;
using UnityEditor;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>The bar's drinks (chemistry.md §4a) in the shipped registry: every mix can be made from the two dispensers' taps.</summary>
    public sealed class DrinkContentTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const string DrinkRecipes = "Recipe_Drink_";

        private ReagentRegistry _registry;
        private ReactionResolver _resolver;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _resolver = new ReactionResolver(_registry, _registry.Recipes);
        }

        [Test]
        public void EveryMix_PouredTogetherColdFromTheTap_MakesItsDrink_AndNothingElse()
        {
            int mixes = 0;
            foreach (RecipeDefinition recipe in _registry.Recipes)
            {
                if (!recipe.name.StartsWith(DrinkRecipes))
                {
                    continue;
                }

                mixes++;
                var glass = new List<MixtureEntry>();
                foreach (RecipeDefinition.RecipeComponent part in recipe.Ingredients)
                {
                    MixtureOperations.Add(glass, _registry.IndexOf(part.ReagentId), part.Amount, float.PositiveInfinity);
                }

                float poured = MixtureOperations.TotalVolumeMl(glass);
                Settle(glass);
                Assert.That(MixtureOperations.GetVolume(glass, _registry.IndexOf(recipe.Results[0].ReagentId)),
                    Is.EqualTo(poured).Within(0.01f), recipe.name);
            }

            Assert.That(mixes, Is.EqualTo(65));
        }

        [Test]
        public void ACubaLibre_ComesFromARumAndCoke_WithLimeAddedLast()
        {
            var glass = new List<MixtureEntry> { Entry("rum", 30f), Entry("space_cola", 60f) };
            Settle(glass);
            glass.Add(Entry("lime_juice", 30f));
            Settle(glass);

            Assert.That(MixtureOperations.GetVolume(glass, _registry.IndexOf("cuba_libre")), Is.EqualTo(120f).Within(0.01f));
        }

        [Test]
        public void EveryDrink_IsWaterySoItPoursColdFromTheTap()
        {
            foreach (ReagentDefinition reagent in _registry.Definitions)
            {
                if (reagent.Category == ReagentCategory.Drink)
                {
                    Assert.That(reagent.FreezingPointKelvin, Is.LessThan(274.5f), reagent.Id);
                    Assert.That(reagent.MillilitersPerMole, Is.EqualTo(18f), reagent.Id);
                    Assert.That(reagent.HasGasForm && reagent.Id != "water", Is.False, reagent.Id);
                }
            }
        }

        private void Settle(List<MixtureEntry> glass)
        {
            for (int i = 0; i < SubstanceConstants.MaxChainedReactions; i++)
            {
                if (_resolver.Resolve(glass, 274.5f).Outcome != ReactionOutcome.Success)
                {
                    return;
                }
            }

            Assert.Fail("the mix never settles");
        }

        private MixtureEntry Entry(string id, float ml) => new(_registry.IndexOf(id), ml);
    }
}
