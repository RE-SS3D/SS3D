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
        public float EnergyJoules => Row != null ? Batches * Row.JoulesPerBatch : 0f;

        public string RecipeId => Row?.Recipe.Id;

        /// <summary>The recipe it ran or nearly ran, or null.</summary>
        public RecipeRow Row { get; }

        /// <summary>How many batches of it ran.</summary>
        public float Batches { get; }

        /// <summary>A near miss only on temperature: the ratio is right, so warming or cooling the mix can still set it off.</summary>
        public bool AwaitsTemperature { get; }

        public ReactionResult(ReactionOutcome outcome, HazardKind hazard, RecipeRow row = null, float batches = 0f, bool awaitsTemperature = false)
        {
            Outcome = outcome;
            Hazard = hazard;
            Row = row;
            Batches = batches;
            AwaitsTemperature = awaitsTemperature;
        }

        public static ReactionResult Idle => new(ReactionOutcome.Idle, HazardKind.None);
    }

    /// <summary>
    /// What a container's mix does: react by an instant recipe, miss one, or go bad (chemistry §4, §6). It judges the whole mix
    /// against <see cref="RecipeTable"/>'s container rows, so a reagent the recipe doesn't name blocks it; its catalyst doesn't.
    /// </summary>
    [ReagentIdBoundary("resolves authored incompatible pairs to indices once, when it is built")]
    public sealed class ReactionResolver
    {
        private readonly RecipeTable _table;
        private readonly List<(ushort A, ushort B, HazardKind Hazard)> _incompatible = new();

        public ReactionResolver(ReagentRegistry registry, IEnumerable<RecipeDefinition> recipes)
            : this(registry, new RecipeTable(registry, recipes))
        {
        }

        public ReactionResolver(ReagentRegistry registry, RecipeTable table)
        {
            _table = table;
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
        }

        public ReactionResult Resolve(List<MixtureEntry> mixture, float temperatureKelvin)
        {
            if (mixture == null || mixture.Count == 0)
            {
                return ReactionResult.Idle;
            }

            if (TryFindIncompatible(mixture, out HazardKind incompatibleHazard))
            {
                return new ReactionResult(ReactionOutcome.Incompatible, incompatibleHazard);
            }

            IReadOnlyList<RecipeRow> rows = _table.Container;
            for (int i = 0; i < rows.Count; i++)
            {
                RecipeRow row = rows[i];
                if (!ContainsAllIngredients(mixture, row) || !HasCatalyst(mixture, row) || !HoldsNothingElse(mixture, row))
                {
                    continue;
                }

                if (RatiosMatch(mixture, row, SubstanceConstants.RecipeRatioEpsilon))
                {
                    if (!row.Rate.RunsAt(temperatureKelvin))
                    {
                        return new ReactionResult(ReactionOutcome.NearMiss, row.Recipe.NearMissHazard, row, awaitsTemperature: true);
                    }

                    return new ReactionResult(ReactionOutcome.Success, HazardKind.None, row, Apply(mixture, row));
                }
            }

            // Near misses go by the ingredients alone, whatever else is in the mix.
            for (int i = 0; i < rows.Count; i++)
            {
                RecipeRow row = rows[i];
                if (ContainsAllIngredients(mixture, row) && HasCatalyst(mixture, row)
                    && RatiosMatch(mixture, row, SubstanceConstants.NearMissRatioEpsilon)
                    && !RatiosMatch(mixture, row, SubstanceConstants.RecipeRatioEpsilon))
                {
                    return new ReactionResult(ReactionOutcome.NearMiss, row.Recipe.NearMissHazard, row);
                }
            }

            return ReactionResult.Idle;
        }

        private static bool Holds(List<MixtureEntry> mixture, ushort reagent) =>
            MixtureOperations.GetVolume(mixture, reagent) > SubstanceConstants.VolumeEpsilonMl;

        private static bool HasCatalyst(List<MixtureEntry> mixture, RecipeRow row) =>
            row.Catalyst == ReagentRegistry.None || Holds(mixture, row.Catalyst);

        private static bool ContainsAllIngredients(List<MixtureEntry> mixture, RecipeRow row)
        {
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                if (!Holds(mixture, row.Ingredients[i].Reagent))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HoldsNothingElse(List<MixtureEntry> mixture, RecipeRow row)
        {
            for (int i = 0; i < mixture.Count; i++)
            {
                MixtureEntry entry = mixture[i];
                if (entry.VolumeMl <= SubstanceConstants.VolumeEpsilonMl || entry.Reagent == ReagentRegistry.None
                    || entry.Reagent == row.Catalyst)
                {
                    continue;
                }

                bool isIngredient = false;
                for (int part = 0; part < row.Ingredients.Count && !isIngredient; part++)
                {
                    isIngredient = row.Ingredients[part].Reagent == entry.Reagent;
                }

                if (!isIngredient)
                {
                    return false;
                }
            }

            return true;
        }

        private static float TotalMl(IReadOnlyList<RecipeRow.Part> parts)
        {
            float total = 0f;
            for (int i = 0; i < parts.Count; i++)
            {
                total += parts[i].Millilitres;
            }

            return total;
        }

        private static bool RatiosMatch(List<MixtureEntry> mixture, RecipeRow row, float epsilon)
        {
            float totalPresent = 0f;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                totalPresent += MixtureOperations.GetVolume(mixture, row.Ingredients[i].Reagent);
            }

            if (totalPresent <= SubstanceConstants.VolumeEpsilonMl)
            {
                return false;
            }

            float batch = TotalMl(row.Ingredients);
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                float expected = row.Ingredients[i].Millilitres / batch;
                float actual = MixtureOperations.GetVolume(mixture, row.Ingredients[i].Reagent) / totalPresent;
                if (Mathf.Abs(expected - actual) > epsilon)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Runs the recipe as far as its ingredients go; returns the batches it ran.</summary>
        private static float Apply(List<MixtureEntry> mixture, RecipeRow row)
        {
            float batches = float.PositiveInfinity;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                batches = Mathf.Min(batches, MixtureOperations.GetVolume(mixture, row.Ingredients[i].Reagent) / row.Ingredients[i].Millilitres);
            }

            if (batches * TotalMl(row.Ingredients) <= SubstanceConstants.VolumeEpsilonMl)
            {
                return 0f;
            }

            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                MixtureOperations.Remove(mixture, row.Ingredients[i].Reagent, batches * row.Ingredients[i].Millilitres);
            }

            for (int i = 0; i < row.Results.Count; i++)
            {
                MixtureOperations.Add(mixture, row.Results[i].Reagent, batches * row.Results[i].Millilitres, float.PositiveInfinity);
            }

            return batches;
        }

        private bool TryFindIncompatible(List<MixtureEntry> mixture, out HazardKind hazard)
        {
            hazard = HazardKind.None;
            for (int p = 0; p < _incompatible.Count; p++)
            {
                (ushort a, ushort b, HazardKind pairHazard) = _incompatible[p];
                if (Holds(mixture, a) && Holds(mixture, b))
                {
                    hazard = pairHazard == HazardKind.None ? HazardKind.Foam : pairHazard;
                    return true;
                }
            }

            return false;
        }
    }
}
