using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Interactions;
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
        [RoundScoped]
        private static readonly List<(string Node, AssemblyStepRule Step)> MatchesScratch = new(8);

        /// <summary>Discover: one target-bound <see cref="AssemblyStepInteraction"/> per matching tile step.</summary>
        public static void AddSourceInteractions(ConstructionInput input, IInteractionTarget[] targets,
            List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (targets == null)
            {
                return;
            }

            PlacedTileObject seen = null;

            foreach (IInteractionTarget target in targets)
            {
                PlacedTileObject placed = ResolvePlaced(target);
                if (placed == null || placed == seen)
                {
                    continue;
                }

                seen = placed;
                CollectSteps(input, placed, MatchesScratch);
                foreach ((string node, AssemblyStepRule step) in MatchesScratch)
                {
                    interactions.Add(new InteractionEntry(target, AssemblyStepInteraction.Create(new TileAssemblyHost(node, placed, use: context), step)));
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

            CollectSteps(input, placed, MatchesScratch);
            foreach ((string node, AssemblyStepRule step) in MatchesScratch)
            {
                into.Add(AssemblyStepInteraction.Create(new TileAssemblyHost(node, placed, use: interactionEvent), step));
            }
        }

        /// <summary>
        /// The step the placement ghost shows: the one <paramref name="click"/>, the verb a plain click would run, builds with,
        /// and then <paramref name="runs"/>. When the click builds nothing, only puts the material down or does nothing,
        /// it is <paramref name="blocked"/> (<see cref="BuildStepOn"/>), to say why that can't be built. Null for no ghost.
        /// </summary>
        public static AssemblyStepRule PreviewStep(IInteraction click, AssemblyStepRule blocked, out bool runs)
        {
            runs = click is AssemblyStepInteraction clicked && PutsDown(clicked.Step);
            if (runs)
            {
                return ((AssemblyStepInteraction)click).Step;
            }

            return click == null || HoverClickProbe.Classify(click) == HeldClick.Place ? blocked : null;
        }

        /// <summary>
        /// The first step this material has on <paramref name="placed"/>, whether or not it can run now, when it puts something
        /// new down there (a floor, a girder, its plate or pane). Null for tool work and when there is none. One that only the menu
        /// runs isn't what a click was after.
        /// </summary>
        public static AssemblyStepRule BuildStepOn(ConstructionInput input, PlacedTileObject placed)
        {
            CollectSteps(input, placed, MatchesScratch);
            AssemblyStepRule best = null;
            foreach ((string _, AssemblyStepRule step) in MatchesScratch)
            {
                if (!step.MenuOnly && (best == null || step.Priority > best.Priority))
                {
                    best = step;
                }
            }

            return PutsDown(best) ? best : null;
        }

        private static bool PutsDown(AssemblyStepRule step) =>
            step is { ConsumesMaterial: true, Outcome: AssemblyOutcomeKind.PlaceTile or AssemblyOutcomeKind.ReplaceTile };

        /// <summary>The steps <paramref name="input"/> has on <paramref name="placed"/>, each with the node it leaves.</summary>
        private static void CollectSteps(ConstructionInput input, PlacedTileObject placed, List<(string Node, AssemblyStepRule Step)> into)
        {
            into.Clear();
            TileSubSystem tiles = UnityEngine.Application.isPlaying && SubSystems.TryGet(out TileSubSystem t) ? t : null;
            TileMap map = tiles != null ? TileMaps.MapOf(placed) : null;
            TileAssemblyHost.CollectNodes(placed, map, tiles != null ? tiles.HasWreckage : null, NodesScratch);
            foreach (string node in NodesScratch)
            {
                AssemblyRecipes.StepsFrom(node, StepsScratch);
                foreach (AssemblyStepRule step in StepsScratch)
                {
                    if (!step.IsCellAction && ConstructionInputs.MatchesStep(input, step)
                        && ConstructionObjectRules.Matches(step, placed))
                    {
                        into.Add((node, step));
                    }
                }
            }
        }

        private static PlacedTileObject ResolvePlaced(IInteractionTarget target)
        {
            GameObject gameObject = target?.GetGameObject();
            return gameObject != null ? gameObject.GetComponentInParent<PlacedTileObject>() : null;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            MatchesScratch.Clear();
            return 0;
        }
    }
}
