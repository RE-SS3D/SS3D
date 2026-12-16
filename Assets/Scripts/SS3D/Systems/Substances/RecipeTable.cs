using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>A recipe with its reagents as registry indices and its batch in both units.</summary>
    public sealed class RecipeRow
    {
        internal RecipeRow(RecipeDefinition recipe, int index)
        {
            Recipe = recipe;
            Index = index;
            Rate = recipe.Rate;
            JoulesPerBatch = recipe.JoulesPerBatch;
        }

        public RecipeDefinition Recipe { get; }

        /// <summary>Its place in <see cref="RecipeTable.Rows"/>.</summary>
        public int Index { get; }

        public ReactionRate Rate { get; }

        public float JoulesPerBatch { get; }

        public IReadOnlyList<Part> Ingredients { get; internal set; }

        public IReadOnlyList<Part> Results { get; internal set; }

        public ushort Catalyst { get; internal set; } = ReagentRegistry.None;

        /// <summary>One reagent's share of a batch.</summary>
        public readonly struct Part
        {
            public readonly ushort Reagent;
            public readonly float Millilitres;
            public readonly float Moles;

            public Part(ushort reagent, float millilitres, float moles)
            {
                Reagent = reagent;
                Millilitres = millilitres;
                Moles = moles;
            }
        }
    }

    /// <summary>
    /// Every recipe the registry holds, compiled once (2026-12_matter-model.md Decision 89): the one place a reaction comes from,
    /// whichever reservoir runs it. A recipe that is wrong, or names a reagent the registry lacks, is left out with a warning. A
    /// recipe for any flammable becomes a row for each reagent with a flash point (Decision 95).
    /// </summary>
    [ReagentIdBoundary("compiles authored recipes to indices once, when it is built")]
    public sealed class RecipeTable
    {
        private readonly ReagentRegistry _registry;
        private readonly List<RecipeRow> _rows = new();
        private readonly List<RecipeRow> _container = new();
        private readonly List<RecipeRow> _gas = new();
        private readonly Dictionary<ushort, RecipeRow> _floorFires = new();

        public RecipeTable(ReagentRegistry registry, IEnumerable<RecipeDefinition> recipes)
        {
            _registry = registry;
            ColdestGasKelvin = float.PositiveInfinity;
            if (registry == null || recipes == null)
            {
                return;
            }

            foreach (RecipeDefinition recipe in recipes)
            {
                if (recipe == null)
                {
                    continue;
                }

                string wrong = recipe.Validate() ?? Compile(recipe);
                if (wrong != null)
                {
                    Debug.LogWarning($"Recipe {recipe.Id} {wrong}; it never reacts.");
                }
            }
        }

        public IReadOnlyList<RecipeRow> Rows => _rows;

        /// <summary>Instant recipes, for <see cref="ReactionResolver"/>.</summary>
        public IReadOnlyList<RecipeRow> Container => _container;

        /// <summary>Rate recipes for cells, pipe networks, canisters and tanks, in the order they run.</summary>
        public IReadOnlyList<RecipeRow> Gas => _gas;

        /// <summary>No gas recipe runs colder than this, so a reservoir under it needs no look.</summary>
        public float ColdestGasKelvin { get; private set; }

        /// <summary>Reagents that burn on a floor.</summary>
        public IReadOnlyCollection<ushort> FloorFuels => _floorFires.Keys;

        /// <summary>How <paramref name="fuel"/> burns on a lit floor tile.</summary>
        public bool TryGetFloorFire(ushort fuel, out RecipeRow row) => _floorFires.TryGetValue(fuel, out row);

        // Adds the recipe's row or rows; returns what is wrong with it, or null.
        private string Compile(RecipeDefinition recipe)
        {
            if (recipe.BurnsAnyFlammable)
            {
                for (ushort fuel = 0; fuel < _registry.Count; fuel++)
                {
                    ReagentDefinition definition = _registry.Get(fuel);
                    if (definition == null || float.IsInfinity(definition.FlashPointKelvin))
                    {
                        continue;
                    }

                    string wrong = Add(recipe, fuel);
                    if (wrong != null)
                    {
                        return wrong;
                    }
                }

                return null;
            }

            return Add(recipe, ReagentRegistry.None);
        }

        private string Add(RecipeDefinition recipe, ushort flammable)
        {
            var row = new RecipeRow(recipe, _rows.Count);
            string wrong = Resolve(recipe.Ingredients, flammable, out RecipeRow.Part[] ingredients)
                ?? Resolve(recipe.Results, flammable, out _);
            if (wrong != null)
            {
                return wrong;
            }

            Resolve(recipe.Results, flammable, out RecipeRow.Part[] results);
            if (recipe.Mode == RecipeMode.Instant)
            {
                YieldTheVolumeUsed(ingredients, results);
            }

            if (recipe.RequiresCatalyst)
            {
                if (!_registry.TryGetIndex(recipe.CatalystReagentId, out ushort catalyst))
                {
                    return $"needs {recipe.CatalystReagentId}, which isn't in the registry";
                }

                row.Catalyst = catalyst;
            }

            row.Ingredients = ingredients;
            row.Results = results;
            if ((recipe.Places & RecipePlaces.Floor) != 0 && _floorFires.TryGetValue(ingredients[0].Reagent, out RecipeRow burns))
            {
                return $"burns {_registry.IdOf(ingredients[0].Reagent)} on a floor, which {burns.Recipe.Id} does already";
            }

            if ((recipe.Places & RecipePlaces.Gas) != 0)
            {
                foreach (RecipeRow.Part part in AllParts(row))
                {
                    if (!_registry.TryGetGasIndex(_registry.Get(part.Reagent), out _))
                    {
                        return $"runs in gas, which {_registry.IdOf(part.Reagent)} has no form of";
                    }
                }

                _gas.Add(row);
                ColdestGasKelvin = Mathf.Min(ColdestGasKelvin, row.Rate.MinimumKelvin);
            }

            if ((recipe.Places & RecipePlaces.Container) != 0)
            {
                _container.Add(row);
            }

            if ((recipe.Places & RecipePlaces.Floor) != 0)
            {
                _floorFires[ingredients[0].Reagent] = row;
            }

            _rows.Add(row);
            return null;
        }

        // An instant recipe's results share out the volume it uses, so a container never overflows or shrinks by a reaction.
        private static void YieldTheVolumeUsed(RecipeRow.Part[] ingredients, RecipeRow.Part[] results)
        {
            float used = 0f;
            float made = 0f;
            foreach (RecipeRow.Part part in ingredients)
            {
                used += part.Millilitres;
            }

            foreach (RecipeRow.Part part in results)
            {
                made += part.Millilitres;
            }

            for (int i = 0; i < results.Length && made > 0f; i++)
            {
                float share = used / made;
                results[i] = new RecipeRow.Part(results[i].Reagent, results[i].Millilitres * share, results[i].Moles * share);
            }
        }

        private static IEnumerable<RecipeRow.Part> AllParts(RecipeRow row)
        {
            foreach (RecipeRow.Part part in row.Ingredients)
            {
                yield return part;
            }

            foreach (RecipeRow.Part part in row.Results)
            {
                yield return part;
            }
        }

        private string Resolve(RecipeDefinition.RecipeComponent[] components, ushort flammable, out RecipeRow.Part[] parts)
        {
            components ??= Array.Empty<RecipeDefinition.RecipeComponent>();
            parts = new RecipeRow.Part[components.Length];
            for (int i = 0; i < components.Length; i++)
            {
                RecipeDefinition.RecipeComponent component = components[i];
                ushort reagent = flammable;
                if (component.ReagentId != RecipeDefinition.AnyFlammable && !_registry.TryGetIndex(component.ReagentId, out reagent))
                {
                    return $"names {component.ReagentId}, which isn't in the registry";
                }

                ReagentDefinition definition = _registry.Get(reagent);
                parts[i] = component.Unit == RecipeUnit.Moles
                    ? new RecipeRow.Part(reagent, definition.MolesToVolumeMl(component.Amount), component.Amount)
                    : new RecipeRow.Part(reagent, component.Amount, definition.VolumeMlToMoles(component.Amount));
            }

            return null;
        }
    }
}
