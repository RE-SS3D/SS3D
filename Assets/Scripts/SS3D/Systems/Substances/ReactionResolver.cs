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

        /// <summary>The recipe it ran, or null.</summary>
        public RecipeRow Row { get; }

        /// <summary>How many batches of it ran.</summary>
        public float Batches { get; }

        /// <summary>Everything a recipe needs is here but its temperature, so warming or cooling the mix can still set it off.</summary>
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

        public static ReactionResult Waiting => new(ReactionOutcome.Idle, HazardKind.None, awaitsTemperature: true);
    }

    /// <summary>
    /// What a container's mix does: react by an instant recipe, or go bad (chemistry §4, §6). /tg/'s rule (owner, 2026-12-22):
    /// a recipe runs until one of its ingredients is gone, at whatever ratio they were poured, and the rest of the mix stays
    /// as it was. The recipe with the most ingredients goes first. One call runs one recipe; what it makes may feed another.
    /// </summary>
    [ReagentIdBoundary("resolves authored incompatible pairs to indices once, when it is built")]
    public sealed class ReactionResolver
    {
        private readonly List<RecipeRow> _rows = new();
        private readonly List<(ushort A, ushort B, HazardKind Hazard)> _incompatible = new();

        public ReactionResolver(ReagentRegistry registry, IEnumerable<RecipeDefinition> recipes)
            : this(registry, new RecipeTable(registry, recipes))
        {
        }

        public ReactionResolver(ReagentRegistry registry, RecipeTable table)
        {
            // Most ingredients first, then as authored: a stable order, so a mix always does the same.
            _rows.AddRange(table.Container);
            _rows.Sort((x, y) => x.Ingredients.Count != y.Ingredients.Count
                ? y.Ingredients.Count.CompareTo(x.Ingredients.Count)
                : x.Index.CompareTo(y.Index));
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

            bool waits = false;
            for (int i = 0; i < _rows.Count; i++)
            {
                RecipeRow row = _rows[i];
                if (!HasCatalyst(mixture, row) || !TryGetBatches(mixture, row, out float batches))
                {
                    continue;
                }

                if (!row.Rate.RunsAt(temperatureKelvin))
                {
                    waits = true;
                    continue;
                }

                Apply(mixture, row, batches);
                return new ReactionResult(ReactionOutcome.Success, HazardKind.None, row, batches);
            }

            return waits ? ReactionResult.Waiting : ReactionResult.Idle;
        }

        /// <summary>The recipe <paramref name="mixture"/> has everything for but heat, the one that needs least; or null.</summary>
        public RecipeRow WaitingForHeat(IReadOnlyList<MixtureEntry> mixture, float temperatureKelvin)
        {
            RecipeRow least = null;
            foreach (RecipeRow row in _rows)
            {
                if (row.Rate.MinimumKelvin > temperatureKelvin && (least == null || row.Rate.MinimumKelvin < least.Rate.MinimumKelvin)
                    && HasCatalyst(mixture, row) && TryGetBatches(mixture, row, out _))
                {
                    least = row;
                }
            }

            return least;
        }

        private static bool Holds(IReadOnlyList<MixtureEntry> mixture, ushort reagent) =>
            MixtureOperations.GetVolume(mixture, reagent) > SubstanceConstants.VolumeEpsilonMl;

        private static bool HasCatalyst(IReadOnlyList<MixtureEntry> mixture, RecipeRow row) =>
            row.Catalyst == ReagentRegistry.None || Holds(mixture, row.Catalyst);

        /// <summary>How many batches the scarcest ingredient is enough for; false when one is missing.</summary>
        private static bool TryGetBatches(IReadOnlyList<MixtureEntry> mixture, RecipeRow row, out float batches)
        {
            batches = float.PositiveInfinity;
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                float volume = MixtureOperations.GetVolume(mixture, row.Ingredients[i].Reagent);
                if (volume <= SubstanceConstants.VolumeEpsilonMl)
                {
                    batches = 0f;
                    return false;
                }

                batches = Mathf.Min(batches, volume / row.Ingredients[i].Millilitres);
            }

            return true;
        }

        private static void Apply(List<MixtureEntry> mixture, RecipeRow row, float batches)
        {
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                MixtureOperations.Remove(mixture, row.Ingredients[i].Reagent, batches * row.Ingredients[i].Millilitres);
            }

            for (int i = 0; i < row.Results.Count; i++)
            {
                MixtureOperations.Add(mixture, row.Results[i].Reagent, batches * row.Results[i].Millilitres, float.PositiveInfinity);
            }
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
