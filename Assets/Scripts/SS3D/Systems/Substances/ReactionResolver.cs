using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    public readonly struct ReactionResult
    {
        public ReactionOutcome Outcome { get; }
        public HazardKind Hazard { get; }

        /// <summary>Joules the reaction released into the mix (negative: took in), for the container's heat.</summary>
        public float EnergyJoules { get; }

        public string RecipeId { get; }

        /// <summary>A near miss only on temperature: the ratio is right, so warming or cooling the mix can still set it off.</summary>
        public bool AwaitsTemperature { get; }

        public ReactionResult(ReactionOutcome outcome, HazardKind hazard, float energyJoules, string recipeId, bool awaitsTemperature = false)
        {
            Outcome = outcome;
            Hazard = hazard;
            EnergyJoules = energyJoules;
            RecipeId = recipeId;
            AwaitsTemperature = awaitsTemperature;
        }

        public static ReactionResult Idle => new(ReactionOutcome.Idle, HazardKind.None, 0f, null);
    }

    /// <summary>
    /// Fixed-ratio recipe resolution with temperature/catalyst gates, near-miss, and incompatible pairs.
    /// Recipes and pairs are resolved to reagent indices once, when it is made; a recipe naming a reagent the registry
    /// doesn't hold is skipped. Indexed by sorted ingredient-index key, not a full table scan per call.
    /// </summary>
    [ReagentIdBoundary("compiles authored recipes and pairs to indices once, when it is built")]
    public sealed class ReactionResolver
    {
        private readonly ReagentRegistry _registry;
        private readonly Dictionary<string, List<Compiled>> _recipesByIngredientKey = new(StringComparer.Ordinal);
        private readonly List<Compiled> _allRecipes = new();
        private readonly List<(ushort A, ushort B, HazardKind Hazard)> _incompatible = new();

        /// <summary>A recipe with its reagents as indices.</summary>
        private sealed class Compiled
        {
            public RecipeDefinition Recipe;
            public ushort[] Ingredients;
            public float[] IngredientAmounts;
            public ushort[] Results;
            public float[] ResultAmounts;
            public ushort Catalyst = ReagentRegistry.None;
        }

        public ReactionResolver(ReagentRegistry registry, IEnumerable<RecipeDefinition> recipes)
        {
            _registry = registry;
            if (registry == null)
            {
                return;
            }

            foreach (ReagentRegistry.IncompatiblePair pair in registry.IncompatiblePairs)
            {
                if (registry.TryGetIndex(pair.ReagentIdA, out ushort a) && registry.TryGetIndex(pair.ReagentIdB, out ushort b))
                {
                    _incompatible.Add((a, b, pair.Hazard));
                }
            }

            if (recipes == null)
            {
                return;
            }

            foreach (RecipeDefinition recipe in recipes)
            {
                if (recipe == null || recipe.Ingredients == null || recipe.Ingredients.Length == 0
                    || !TryCompile(registry, recipe, out Compiled compiled))
                {
                    continue;
                }

                _allRecipes.Add(compiled);
                string key = BuildKey(compiled.Ingredients);
                if (!_recipesByIngredientKey.TryGetValue(key, out List<Compiled> list))
                {
                    list = new List<Compiled>();
                    _recipesByIngredientKey[key] = list;
                }

                list.Add(compiled);
            }
        }

        public ReactionResult Resolve(List<MixtureEntry> mixture, float temperatureKelvin)
        {
            if (mixture == null || mixture.Count == 0 || _registry == null)
            {
                return ReactionResult.Idle;
            }

            if (TryFindIncompatible(mixture, out HazardKind incompatibleHazard))
            {
                return new ReactionResult(ReactionOutcome.Incompatible, incompatibleHazard, 0f, null);
            }

            string presentKey = BuildPresentIngredientKey(mixture);
            if (_recipesByIngredientKey.TryGetValue(presentKey, out List<Compiled> candidates))
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    Compiled compiled = candidates[i];
                    RecipeDefinition recipe = compiled.Recipe;
                    if (!HasCatalyst(mixture, compiled))
                    {
                        continue;
                    }

                    if (!RatiosMatch(mixture, compiled, SubstanceConstants.RecipeRatioEpsilon))
                    {
                        if (RatiosMatch(mixture, compiled, SubstanceConstants.NearMissRatioEpsilon))
                        {
                            return new ReactionResult(
                                ReactionOutcome.NearMiss,
                                recipe.NearMissHazard,
                                0f,
                                recipe.Id);
                        }

                        continue;
                    }

                    if (!recipe.TemperatureSatisfied(temperatureKelvin))
                    {
                        return new ReactionResult(
                            ReactionOutcome.NearMiss,
                            recipe.NearMissHazard,
                            0f,
                            recipe.Id,
                            awaitsTemperature: true);
                    }

                    float molesUsed = ApplyRecipe(mixture, compiled);
                    return new ReactionResult(
                        ReactionOutcome.Success,
                        HazardKind.None,
                        molesUsed * recipe.EnergyPerMole,
                        recipe.Id);
                }
            }

            // Near-miss across recipes that share the same reagent set but different key build edge cases.
            for (int i = 0; i < _allRecipes.Count; i++)
            {
                Compiled compiled = _allRecipes[i];
                if (!ContainsAllIngredients(mixture, compiled))
                {
                    continue;
                }

                if (!HasCatalyst(mixture, compiled))
                {
                    continue;
                }

                if (RatiosMatch(mixture, compiled, SubstanceConstants.NearMissRatioEpsilon)
                    && !RatiosMatch(mixture, compiled, SubstanceConstants.RecipeRatioEpsilon))
                {
                    return new ReactionResult(
                        ReactionOutcome.NearMiss,
                        compiled.Recipe.NearMissHazard,
                        0f,
                        compiled.Recipe.Id);
                }
            }

            return ReactionResult.Idle;
        }

        private static bool TryCompile(ReagentRegistry registry, RecipeDefinition recipe, out Compiled compiled)
        {
            compiled = new Compiled { Recipe = recipe };
            if (!TryResolve(registry, recipe.Ingredients, out compiled.Ingredients, out compiled.IngredientAmounts)
                || !TryResolve(registry, recipe.Results ?? Array.Empty<RecipeDefinition.RecipeComponent>(), out compiled.Results, out compiled.ResultAmounts))
            {
                Debug.LogWarning($"Recipe {recipe.Id} names a reagent the registry doesn't hold; it never reacts.");
                return false;
            }

            if (recipe.RequiresCatalyst && !registry.TryGetIndex(recipe.CatalystReagentId, out compiled.Catalyst))
            {
                Debug.LogWarning($"Recipe {recipe.Id}'s catalyst {recipe.CatalystReagentId} isn't in the registry; it never reacts.");
                return false;
            }

            return true;
        }

        private static bool TryResolve(
            ReagentRegistry registry,
            RecipeDefinition.RecipeComponent[] components,
            out ushort[] reagents,
            out float[] amounts)
        {
            var reagentList = new List<ushort>(components.Length);
            var amountList = new List<float>(components.Length);
            foreach (RecipeDefinition.RecipeComponent component in components)
            {
                // An empty id was skipped before indices too.
                if (string.IsNullOrEmpty(component.ReagentId))
                {
                    continue;
                }

                if (!registry.TryGetIndex(component.ReagentId, out ushort index))
                {
                    reagents = null;
                    amounts = null;
                    return false;
                }

                reagentList.Add(index);
                amountList.Add(component.RelativeAmount);
            }

            reagents = reagentList.ToArray();
            amounts = amountList.ToArray();
            return true;
        }

        private bool TryFindIncompatible(List<MixtureEntry> mixture, out HazardKind hazard)
        {
            hazard = HazardKind.None;
            for (int p = 0; p < _incompatible.Count; p++)
            {
                (ushort a, ushort b, HazardKind pairHazard) = _incompatible[p];
                if (MixtureOperations.GetVolume(mixture, a) > SubstanceConstants.VolumeEpsilonMl
                    && MixtureOperations.GetVolume(mixture, b) > SubstanceConstants.VolumeEpsilonMl)
                {
                    hazard = pairHazard == HazardKind.None ? HazardKind.Foam : pairHazard;
                    return true;
                }
            }

            return false;
        }

        private static bool HasCatalyst(List<MixtureEntry> mixture, Compiled compiled)
        {
            if (compiled.Catalyst == ReagentRegistry.None)
            {
                return true;
            }

            return MixtureOperations.GetVolume(mixture, compiled.Catalyst) > SubstanceConstants.VolumeEpsilonMl;
        }

        private static bool ContainsAllIngredients(List<MixtureEntry> mixture, Compiled compiled)
        {
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                if (MixtureOperations.GetVolume(mixture, compiled.Ingredients[i]) <= SubstanceConstants.VolumeEpsilonMl)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool RatiosMatch(List<MixtureEntry> mixture, Compiled compiled, float epsilon)
        {
            float totalRelative = 0f;
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                totalRelative += compiled.IngredientAmounts[i];
            }

            if (totalRelative <= 0f)
            {
                return false;
            }

            float totalPresent = 0f;
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                totalPresent += MixtureOperations.GetVolume(mixture, compiled.Ingredients[i]);
            }

            if (totalPresent <= SubstanceConstants.VolumeEpsilonMl)
            {
                return false;
            }

            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                float expectedFraction = compiled.IngredientAmounts[i] / totalRelative;
                float actualFraction = MixtureOperations.GetVolume(mixture, compiled.Ingredients[i]) / totalPresent;
                if (Mathf.Abs(expectedFraction - actualFraction) > epsilon)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Runs the recipe as far as its ingredients go; returns the moles of ingredients it used.</summary>
        private float ApplyRecipe(List<MixtureEntry> mixture, Compiled compiled)
        {
            float totalRelativeIn = 0f;
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                totalRelativeIn += compiled.IngredientAmounts[i];
            }

            float limitingBatches = float.PositiveInfinity;
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                float have = MixtureOperations.GetVolume(mixture, compiled.Ingredients[i]);
                float batches = have / (compiled.IngredientAmounts[i] / totalRelativeIn);
                if (batches < limitingBatches)
                {
                    limitingBatches = batches;
                }
            }

            if (float.IsInfinity(limitingBatches) || limitingBatches <= SubstanceConstants.VolumeEpsilonMl)
            {
                return 0f;
            }

            // Consume ingredients proportional to one "batch" volume of the mixture of ingredients.
            float consumeVolume = limitingBatches;
            float molesUsed = 0f;
            for (int i = 0; i < compiled.Ingredients.Length; i++)
            {
                float fraction = compiled.IngredientAmounts[i] / totalRelativeIn;
                float removed = MixtureOperations.Remove(mixture, compiled.Ingredients[i], consumeVolume * fraction);
                if (_registry.TryGet(compiled.Ingredients[i], out ReagentDefinition ingredient))
                {
                    molesUsed += ingredient.VolumeMlToMoles(removed);
                }
            }

            float totalRelativeOut = 0f;
            for (int i = 0; i < compiled.Results.Length; i++)
            {
                totalRelativeOut += compiled.ResultAmounts[i];
            }

            if (totalRelativeOut <= 0f)
            {
                return molesUsed;
            }

            for (int i = 0; i < compiled.Results.Length; i++)
            {
                float fraction = compiled.ResultAmounts[i] / totalRelativeOut;
                MixtureOperations.Add(mixture, compiled.Results[i], consumeVolume * fraction, float.PositiveInfinity);
            }

            return molesUsed;
        }

        private static string BuildKey(ushort[] reagents)
        {
            var sorted = new List<ushort>(reagents);
            sorted.Sort();
            return string.Join("|", sorted);
        }

        private static string BuildPresentIngredientKey(List<MixtureEntry> mixture)
        {
            var present = new List<ushort>(mixture.Count);
            for (int i = 0; i < mixture.Count; i++)
            {
                if (mixture[i].VolumeMl > SubstanceConstants.VolumeEpsilonMl
                    && mixture[i].Reagent != ReagentRegistry.None)
                {
                    present.Add(mixture[i].Reagent);
                }
            }

            present.Sort();
            return string.Join("|", present);
        }
    }
}
