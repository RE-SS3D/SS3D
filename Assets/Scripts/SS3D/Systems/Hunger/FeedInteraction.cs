using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Hunger
{
    /// <summary>A bite of the food you hold for someone else (<see cref="FeedOtherInteraction"/>). Too full, they don't take it.</summary>
    public sealed class FeedInteraction : FeedOtherInteraction
    {
        protected override string TryingLine => ActionMessageKeys.FeedTrying;

        public override string GetName(InteractionEvent interactionEvent) => "Feed";

        protected override bool TryGetFood(InteractionEvent interactionEvent, out Component food)
        {
            bool edible = HeldVessel.TryGetHeld(interactionEvent, out EdibleItemExtension held) && held.BitesLeft > 0;
            food = edible ? held : null;
            return edible;
        }

        protected override InteractionNarration? ServerFeed(InteractionEvent interactionEvent, Component food, IIngestor body)
        {
            EdibleItemExtension bitten = (EdibleItemExtension)food;
            if (body is not Component eater || !eater.TryGetComponent(out HungerController hunger))
            {
                return null;
            }

            if (!hunger.ServerTryEat(bitten.NutritionPerBite))
            {
                return PourLines.ToActor(interactionEvent, ActionMessageKeys.FeedTooFull, bitten.NetworkObject);
            }

            Hand hand = interactionEvent.Source.GetRootSource() as Hand;
            // The food is gone after its last bite, so only the other bites name it.
            bool last = bitten.ServerTakeBite(hand != null ? hand.Container : null);
            return Line(interactionEvent, last ? ActionMessageKeys.FeedLastBite : ActionMessageKeys.FeedBite, last ? null : food);
        }
    }
}
