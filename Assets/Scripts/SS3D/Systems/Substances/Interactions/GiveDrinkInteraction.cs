using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>A gulp from the open vessel you hold into someone else's stomach (<see cref="FeedOtherInteraction"/>).</summary>
    public sealed class GiveDrinkInteraction : FeedOtherInteraction
    {
        public const string Trying = "action.give_drink_trying";
        public const string Given = "action.give_drink";
        public const string NoRoom = "action.give_drink_no_room";

        protected override string TryingLine => Trying;

        /// <summary>Offers it on the first of <paramref name="targets"/> that is somebody else, with <paramref name="vessel"/> in hand.</summary>
        public static void AddFor(SubstanceContainer vessel, IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (!vessel.Drinkable)
            {
                return;
            }

            GiveDrinkInteraction give = new();
            foreach (IInteractionTarget target in targets)
            {
                if (give.IsFor(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, give));
                    return;
                }
            }
        }

        public override string GetName(InteractionEvent interactionEvent) => "Give a drink";

        protected override bool TryGetFood(InteractionEvent interactionEvent, out Component food)
        {
            bool pours = HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer vessel) && HeldVessel.IsUsable(vessel)
                && vessel.Drinkable && vessel.CanGiveOut && vessel.HasLoose;
            food = pours ? vessel : null;
            return pours;
        }

        protected override InteractionNarration? ServerFeed(InteractionEvent interactionEvent, Component food, IIngestor body)
        {
            SubstanceContainer vessel = (SubstanceContainer)food;
            return body.ServerIngestFrom(vessel, vessel.DrinkGulpMl) > SubstanceConstants.VolumeEpsilonMl
                ? Line(interactionEvent, Given, food)
                : PourLines.ToActor(interactionEvent, NoRoom, vessel.NetworkObject);
        }
    }
}
