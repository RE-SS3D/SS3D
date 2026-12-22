using NUnit.Framework;
using SS3D.Systems.Substances;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Volume-first mixture math and reaction resolution (no FishNet host required).</summary>
public class SubstanceContainerTests
{
    private const ushort Beer = 0;
    private const ushort Water = 1;

    private TestReagentRegistry _reagents;

    [SetUp]
    public void SetUp()
    {
        _reagents = new TestReagentRegistry(
            "precursor_a", "precursor_b", "product_c", "heat_precursor", "water", "heat_product", "volatile_x", "volatile_y");
    }

    [TearDown]
    public void TearDown() => _reagents.Dispose();

    [Test]
    public void CantAddMoreWhenFull()
    {
        var entries = new List<MixtureEntry>();
        float accepted = MixtureOperations.Add(entries, Beer, 99999f, remainingCapacityMl: 100f);
        Assert.AreEqual(100f, accepted);
        Assert.AreEqual(100f, MixtureOperations.TotalVolumeMl(entries));
        float second = MixtureOperations.Add(entries, Beer, 10f, remainingCapacityMl: 0f);
        Assert.AreEqual(0f, second);
    }

    [Test]
    public void CantAddNoReagent()
    {
        var entries = new List<MixtureEntry>();
        Assert.AreEqual(0f, MixtureOperations.Add(entries, ReagentRegistry.None, 10f, remainingCapacityMl: 100f));
        Assert.IsEmpty(entries);
    }

    [Test]
    public void CantRemoveWhenEmpty()
    {
        var entries = new List<MixtureEntry>();
        float removed = MixtureOperations.Remove(entries, Beer, 10f);
        Assert.AreEqual(0f, removed);
    }

    [Test]
    public void RemoveProportionalKeepsRatio()
    {
        var entries = new List<MixtureEntry>
        {
            new(Beer, 10f),
            new(Water, 5f),
        };

        List<MixtureEntry> removed = MixtureOperations.RemoveProportional(entries, 1.5f);
        Assert.AreEqual(9f, MixtureOperations.GetVolume(entries, Beer), 0.001f);
        Assert.AreEqual(4.5f, MixtureOperations.GetVolume(entries, Water), 0.001f);
        Assert.AreEqual(1.5f, MixtureOperations.TotalVolumeMl(removed), 0.001f);
    }

    [Test]
    public void ARecipeNamingAnUnknownReagent_NeverReacts()
    {
        RecipeDefinition recipe = CreateRecipe(
            "unknown",
            new[] { Comp("precursor_a", 1f), Comp("not_a_reagent", 1f) },
            new[] { Comp("product_c", 1f) },
            tMin: float.NegativeInfinity,
            joulesPerBatch: 100f);

        UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("never reacts"));
        var resolver = new ReactionResolver(_reagents.Registry, new[] { recipe });
        var mixture = new List<MixtureEntry> { _reagents.Entry("precursor_a", 10f) };

        Assert.AreEqual(ReactionOutcome.Idle, resolver.Resolve(mixture, 293f).Outcome);
        Object.DestroyImmediate(recipe);
    }

    [Test]
    public void ExactRecipeProducesYieldAndEnergy()
    {
        ReagentRegistry registry = _reagents.Registry;
        RecipeDefinition recipe = CreateRecipe(
            "product_c",
            new[] { Comp("precursor_a", 1f), Comp("precursor_b", 1f) },
            new[] { Comp("product_c", 1f) },
            tMin: float.NegativeInfinity,
            joulesPerBatch: 100f);

        var resolver = new ReactionResolver(registry, new[] { recipe });
        var mixture = new List<MixtureEntry>
        {
            _reagents.Entry("precursor_a", 10f),
            _reagents.Entry("precursor_b", 10f),
        };

        ReactionResult result = resolver.Resolve(mixture, temperatureKelvin: 293f);
        Assert.AreEqual(ReactionOutcome.Success, result.Outcome);
        // Ten batches of 1 + 1 mL at 100 J each.
        Assert.AreEqual(1000f, result.EnergyJoules, 0.01f);
        Assert.AreEqual(0f, MixtureOperations.GetVolume(mixture, _reagents["precursor_a"]), 0.01f);
        Assert.AreEqual(0f, MixtureOperations.GetVolume(mixture, _reagents["precursor_b"]), 0.01f);
        Assert.Greater(MixtureOperations.GetVolume(mixture, _reagents["product_c"]), 0f);
    }

    [Test]
    public void AHeatGatedRecipe_WaitsWhileCold_WithoutAHazard()
    {
        RecipeDefinition recipe = CreateRecipe(
            "heat_product",
            new[] { Comp("heat_precursor", 1f), Comp("water", 1f) },
            new[] { Comp("heat_product", 1f) },
            tMin: 350f,
            joulesPerBatch: 300f);

        var resolver = new ReactionResolver(_reagents.Registry, new[] { recipe });
        var mixture = new List<MixtureEntry> { _reagents.Entry("heat_precursor", 10f), _reagents.Entry("water", 10f) };

        ReactionResult result = resolver.Resolve(mixture, temperatureKelvin: 293f);
        Assert.AreEqual(ReactionOutcome.Idle, result.Outcome);
        Assert.AreEqual(HazardKind.None, result.Hazard);
        Assert.IsTrue(result.AwaitsTemperature, "everything is there: warming it still sets it off");
        Object.DestroyImmediate(recipe);
    }

    // /tg/'s rule (chemistry.md §4, owner 2026-12-22): no ratio is wrong, and what the recipe doesn't use stays.
    [Test]
    public void AWrongRatio_ReactsUntilOneIngredientIsGone_AndLeavesTheRest()
    {
        RecipeDefinition recipe = CreateRecipe(
            "product_c",
            new[] { Comp("precursor_a", 1f), Comp("precursor_b", 2f) },
            new[] { Comp("product_c", 3f) },
            tMin: float.NegativeInfinity,
            joulesPerBatch: 0f);
        var resolver = new ReactionResolver(_reagents.Registry, new[] { recipe });
        var mixture = new List<MixtureEntry>
        {
            _reagents.Entry("precursor_a", 30f),
            _reagents.Entry("precursor_b", 20f),
            _reagents.Entry("water", 5f),
        };

        ReactionResult result = resolver.Resolve(mixture, 293f);
        Assert.AreEqual(ReactionOutcome.Success, result.Outcome);
        Assert.AreEqual(HazardKind.None, result.Hazard);
        Assert.AreEqual(20f, MixtureOperations.GetVolume(mixture, _reagents["precursor_a"]), 1e-3f);
        Assert.AreEqual(0f, MixtureOperations.GetVolume(mixture, _reagents["precursor_b"]), 1e-3f);
        Assert.AreEqual(30f, MixtureOperations.GetVolume(mixture, _reagents["product_c"]), 1e-3f);
        Assert.AreEqual(5f, MixtureOperations.GetVolume(mixture, _reagents["water"]), 1e-3f);
        Assert.AreEqual(ReactionOutcome.Idle, resolver.Resolve(mixture, 293f).Outcome, "spent");
        Object.DestroyImmediate(recipe);
    }

    [Test]
    public void TheRecipeWithMoreIngredients_GoesFirst()
    {
        RecipeDefinition two = CreateRecipe("two", new[] { Comp("precursor_a", 1f), Comp("precursor_b", 1f) },
            new[] { Comp("product_c", 1f) }, float.NegativeInfinity, 0f);
        RecipeDefinition three = CreateRecipe("three",
            new[] { Comp("precursor_a", 1f), Comp("precursor_b", 1f), Comp("water", 1f) },
            new[] { Comp("heat_product", 1f) }, float.NegativeInfinity, 0f);
        var resolver = new ReactionResolver(_reagents.Registry, new[] { two, three });
        var mixture = new List<MixtureEntry>
        {
            _reagents.Entry("precursor_a", 10f), _reagents.Entry("precursor_b", 10f), _reagents.Entry("water", 10f),
        };

        Assert.AreEqual("three", resolver.Resolve(mixture, 293f).RecipeId);
        Object.DestroyImmediate(two);
        Object.DestroyImmediate(three);
    }

    [Test]
    public void IncompatiblePairRaisesHazard()
    {
        ReagentRegistry registry = _reagents.Registry;
        SetField(registry, "_incompatiblePairs", new[]
        {
            new ReagentRegistry.IncompatiblePair
            {
                ReagentIdA = "volatile_x",
                ReagentIdB = "volatile_y",
                Hazard = HazardKind.SmallBlast,
            },
        });

        var resolver = new ReactionResolver(registry, System.Array.Empty<RecipeDefinition>());
        var mixture = new List<MixtureEntry>
        {
            _reagents.Entry("volatile_x", 5f),
            _reagents.Entry("volatile_y", 5f),
        };

        ReactionResult result = resolver.Resolve(mixture, 293f);
        Assert.AreEqual(ReactionOutcome.Incompatible, result.Outcome);
        Assert.AreEqual(HazardKind.SmallBlast, result.Hazard);
    }

    // Its catalyst used to count as a bystander, so no catalysed recipe could ever match (Decision 94).
    [Test]
    public void ACatalysedRecipe_ReactsOnlyWithItsCatalyst_AndKeepsIt()
    {
        RecipeDefinition recipe = CreateRecipe(
            "catalysed",
            new[] { Comp("precursor_a", 1f), Comp("precursor_b", 1f) },
            new[] { Comp("product_c", 1f) },
            tMin: float.NegativeInfinity,
            joulesPerBatch: 100f);
        SetField(recipe, "_catalystReagentId", "water");
        var resolver = new ReactionResolver(_reagents.Registry, new[] { recipe });
        var without = new List<MixtureEntry> { _reagents.Entry("precursor_a", 10f), _reagents.Entry("precursor_b", 10f) };
        var with = new List<MixtureEntry>(without) { _reagents.Entry("water", 3f) };
        var bystander = new List<MixtureEntry>(with) { _reagents.Entry("volatile_x", 3f) };

        Assert.AreEqual(ReactionOutcome.Idle, resolver.Resolve(without, 293f).Outcome);
        Assert.AreEqual(ReactionOutcome.Success, resolver.Resolve(with, 293f).Outcome);
        Assert.AreEqual(ReactionOutcome.Success, resolver.Resolve(bystander, 293f).Outcome, "what the recipe doesn't name is ignored");
        Assert.AreEqual(3f, MixtureOperations.GetVolume(with, _reagents["water"]), 1e-4f);
        Assert.AreEqual(20f, MixtureOperations.GetVolume(with, _reagents["product_c"]), 1e-3f);
        Object.DestroyImmediate(recipe);
    }

    private static RecipeDefinition.RecipeComponent Comp(string id, float amount) =>
        new() { ReagentId = id, Amount = amount };

    private static RecipeDefinition CreateRecipe(
        string id,
        RecipeDefinition.RecipeComponent[] ingredients,
        RecipeDefinition.RecipeComponent[] results,
        float tMin,
        float joulesPerBatch)
    {
        RecipeDefinition recipe = ScriptableObject.CreateInstance<RecipeDefinition>();
        SetField(recipe, "_id", id);
        SetField(recipe, "_ingredients", ingredients);
        SetField(recipe, "_results", results);
        SetField(recipe, "_minimumTemperatureKelvin", tMin);
        SetField(recipe, "_maximumTemperatureKelvin", float.PositiveInfinity);
        SetField(recipe, "_joulesPerBatch", joulesPerBatch);
        return recipe;
    }

    private static void SetField(object target, string fieldName, object value) => TestReagentRegistry.SetField(target, fieldName, value);
}
