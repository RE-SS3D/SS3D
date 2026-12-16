using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The reactions stage for gas outside the cells (2026-12_matter-model.md Decisions 92, 101): every pipe network, canister
    /// and tank runs the same gas recipes the cells do, by the same <see cref="ReactionRate"/>, through the ledger.
    /// </summary>
    public sealed class GasReactionStage
    {
        private readonly List<MatterSite> _sites = new();

        public void Run(MatterLedger ledger, RecipeTable recipes, float seconds)
        {
            if (recipes.Gas.Count == 0)
            {
                return;
            }

            ledger.CopyReactiveSites(_sites);
            foreach (MatterSite site in _sites)
            {
                React(ledger, recipes, site, seconds);
            }
        }

        private static void React(MatterLedger ledger, RecipeTable recipes, MatterSite site, float seconds)
        {
            if (!ledger.TryGetHeat(site, out float startKelvin, out _) || startKelvin < recipes.ColdestGasKelvin)
            {
                return;
            }

            for (int i = 0; i < recipes.Gas.Count; i++)
            {
                RecipeRow row = recipes.Gas[i];
                if (row.Rate.RunsAt(startKelvin) && ledger.TryGetHeat(site, out float kelvin, out _))
                {
                    float batches = BatchesOf(ledger, row, site, kelvin, seconds);
                    if (batches * row.Ingredients[0].Moles >= ReactionRate.LeastMoles)
                    {
                        ledger.React(site, default, row, batches);
                    }
                }
            }
        }

        private static float BatchesOf(MatterLedger ledger, RecipeRow row, MatterSite site, float kelvin, float seconds)
        {
            RecipeRow.Part fuel = row.Ingredients[0];
            float batches = row.Rate.Batches(ledger.AvailableAt(site, fuel.Reagent) / fuel.Moles, kelvin, seconds);
            for (int i = 0; i < row.Ingredients.Count; i++)
            {
                RecipeRow.Part part = row.Ingredients[i];
                float held = ledger.AvailableAt(site, part.Reagent);
                if (held < ReactionRate.LeastMoles)
                {
                    return 0f;
                }

                batches = Mathf.Min(batches, held / part.Moles);
            }

            return batches;
        }
    }
}
