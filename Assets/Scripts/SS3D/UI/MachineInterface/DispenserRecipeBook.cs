using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>One recipe as the chem dispenser's book shows it: what, what it does, from what, and at what heat.</summary>
    public readonly struct DispenserRecipeRow
    {
        public readonly string Name;
        public readonly string Does;
        public readonly string Parts;

        /// <summary>"107 °C", or empty when it needs no heat.</summary>
        public readonly string Heat;

        public DispenserRecipeRow(string name, string does, string parts, string heat)
        {
            Name = name;
            Does = does;
            Parts = parts;
            Heat = heat;
        }
    }

    /// <summary>
    /// The chem dispenser's recipe book (chemistry §10), read off the registry: every recipe that makes a medicine or a drug, and every one
    /// that makes a part of those.
    /// </summary>
    [ReagentIdBoundary("reads authored recipes to words for a panel")]
    public static class DispenserRecipeBook
    {
        private const int LongList = 5;

        public static (DispenserRecipeRow[] Medicines, DispenserRecipeRow[] Steps) Of(ReagentRegistry registry)
        {
            var medicines = new List<DispenserRecipeRow>();
            var steps = new List<DispenserRecipeRow>();
            if (registry == null)
            {
                return (medicines.ToArray(), steps.ToArray());
            }

            RecipeDefinition[] mixes = registry.Recipes.Where(recipe => recipe != null && recipe.Mode == RecipeMode.Instant
                && recipe.Results is { Length: > 0 } && recipe.Ingredients is { Length: > 0 }).ToArray();
            var needed = new Queue<string>();
            var seen = new HashSet<string>();
            foreach (RecipeDefinition recipe in mixes)
            {
                ReagentDefinition made = registry.Get(recipe.Results[0].ReagentId);
                if (made != null && (made.ClearsWithoutLiver || made.TripMl > 0f))
                {
                    medicines.Add(Row(registry, recipe, made));
                    // One that goes into another (antitoxin into LSD) is listed once.
                    seen.Add(made.Id);
                    Need(recipe, needed);
                }
            }

            while (needed.Count > 0)
            {
                string id = needed.Dequeue();
                RecipeDefinition recipe = seen.Add(id) ? mixes.FirstOrDefault(mix => mix.Results[0].ReagentId == id) : null;
                if (recipe != null)
                {
                    steps.Add(Row(registry, recipe, registry.Get(id)));
                    Need(recipe, needed);
                }
            }

            return (medicines.ToArray(), steps.ToArray());
        }

        private static void Need(RecipeDefinition recipe, Queue<string> needed)
        {
            foreach (RecipeDefinition.RecipeComponent part in recipe.Ingredients)
            {
                needed.Enqueue(part.ReagentId);
            }
        }

        private static DispenserRecipeRow Row(ReagentRegistry registry, RecipeDefinition recipe, ReagentDefinition made)
        {
            float heat = recipe.Rate.MinimumKelvin;
            return new DispenserRecipeRow(made.DisplayName, Does(made), Parts(registry, recipe.Ingredients),
                heat > SubstanceConstants.DefaultAmbientKelvin ? ReagentDispenserInterfaceSnapshotMapper.WholeCelsius(heat) : string.Empty);
        }

        // "2 carbon · 1 ethanol", or for a long list of equal parts "1 each: phenol, acetone, …".
        private static string Parts(ReagentRegistry registry, RecipeDefinition.RecipeComponent[] parts)
        {
            string Name(RecipeDefinition.RecipeComponent part) => (registry.Get(part.ReagentId)?.DisplayName ?? part.ReagentId).ToLowerInvariant();
            string Amount(RecipeDefinition.RecipeComponent part) => part.Amount.ToString("0.#", CultureInfo.InvariantCulture);
            return parts.Length >= LongList && parts.All(part => Mathf.Approximately(part.Amount, parts[0].Amount))
                ? $"{Amount(parts[0])} each: {string.Join(", ", parts.Select(Name))}"
                : string.Join(" · ", parts.Select(part => $"{Amount(part)} {Name(part)}"));
        }

        // What a medicine is for, off its own effects: the first is its main one.
        private static string Does(ReagentDefinition made)
        {
            if (made.HoldsCritical)
            {
                return "Keeps the dying alive";
            }

            if (made.PainkillerFromMl > 0f)
            {
                return "Dulls pain, then sleep";
            }

            if (made.TripMl > 0f)
            {
                return "Makes you hallucinate";
            }

            if (!made.ClearsWithoutLiver || made.BodyEffects.Count == 0)
            {
                return string.Empty;
            }

            return made.BodyEffects[0].Pool switch
            {
                BodyPool.Brute => "Heals wounds",
                BodyPool.Burn => "Heals burns",
                BodyPool.Toxin => "Clears poison",
                BodyPool.OxyDebt => "Restores oxygen",
                BodyPool.Blood => "Restores blood",
                BodyPool.Brain => "Heals the brain",
                _ => string.Empty,
            };
        }
    }
}
