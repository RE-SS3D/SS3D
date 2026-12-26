using System.Collections.Generic;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Builds unified <see cref="AssemblyStepInteraction"/>s on hovered tiles (walls, windows, girders,
    /// floors, plating, wreckage) from <see cref="AssemblyRecipes"/> via <see cref="TileAssemblyHost"/>.
    /// Target-bound only, and only where a step matches the tile, per the Discover contract.
    /// </summary>
    public static class ConstructionInteractions
    {
        // Main thread only; discovery and outline are not re-entrant.
        private static readonly List<string> NodesScratch = new(4);
        private static readonly List<AssemblyStepRule> StepsScratch = new(8);

        /// <summary>Discover: one target-bound <see cref="AssemblyStepInteraction"/> per matching tile step.</summary>
        public static void AddSourceInteractions(ConstructionInput input, IInteractionTarget[] targets,
            List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (targets == null)
            {
                return;
            }

            TileSubSystem tiles = UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem t) ? t : null;
            PlacedTileObject seen = null;

            foreach (IInteractionTarget target in targets)
            {
                PlacedTileObject placed = ResolvePlaced(target);
                if (placed == null || placed == seen)
                {
                    continue;
                }

                seen = placed;
                TileMap map = tiles != null ? TileMaps.MapOf(placed) : null;
                TileAssemblyHost.CollectNodes(placed, map, tiles != null ? tiles.HasWreckage : null, NodesScratch);
                for (int n = 0; n < NodesScratch.Count; n++)
                {
                    string node = NodesScratch[n];
                    AssemblyRecipes.StepsFrom(node, StepsScratch);
                    for (int s = 0; s < StepsScratch.Count; s++)
                    {
                        AssemblyStepRule step = StepsScratch[s];
                        if (!step.IsCellAction && ConstructionInputs.MatchesStep(input, step)
                            && ConstructionObjectRules.Matches(step, placed))
                        {
                            TileAssemblyHost host = new(node, placed);
                            interactions.Add(new InteractionEntry(target, AssemblyStepInteraction.Create(host, step)));
                        }
                    }
                }
            }
        }

        /// <summary>Hover outline probe for the event's current target (D11).</summary>
        public static void CollectFor(ConstructionInput input, InteractionEvent interactionEvent, List<IInteraction> into)
        {
            PlacedTileObject placed = ResolvePlaced(interactionEvent?.Target);
            if (placed == null)
            {
                return;
            }

            TileSubSystem tiles = UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem t) ? t : null;
            TileMap map = tiles != null ? TileMaps.MapOf(placed) : null;
            TileAssemblyHost.CollectNodes(placed, map, tiles != null ? tiles.HasWreckage : null, NodesScratch);
            for (int n = 0; n < NodesScratch.Count; n++)
            {
                string node = NodesScratch[n];
                AssemblyRecipes.StepsFrom(node, StepsScratch);
                for (int s = 0; s < StepsScratch.Count; s++)
                {
                    AssemblyStepRule step = StepsScratch[s];
                    if (!step.IsCellAction && ConstructionInputs.MatchesStep(input, step)
                        && ConstructionObjectRules.Matches(step, placed))
                    {
                        TileAssemblyHost host = new(node, placed);
                        into.Add(AssemblyStepInteraction.Create(host, step));
                    }
                }
            }
        }

        private static PlacedTileObject ResolvePlaced(IInteractionTarget target)
        {
            GameObject gameObject = target?.GetGameObject();
            return gameObject != null ? gameObject.GetComponentInParent<PlacedTileObject>() : null;
        }
    }
}
