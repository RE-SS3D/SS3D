using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Substances.Interactions
{
    /// <summary>Takes a drink from the open container in the hand, into the body's stomach (<see cref="BodyReagents"/>).</summary>
    public sealed class DrinkInteraction : IInteraction
    {
        /// <summary>The name <see cref="Entities.Humanoid.Body.InteractionAnimation"/> picks the drink by.</summary>
        internal const string GenericName = "Drink";

        public int Priority => 20;

        public string GetName(InteractionEvent interactionEvent) => "Drink";

        public string GetGenericName() => GenericName;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            DrinkableContainer.TryGetHeld(interactionEvent, out DrinkableContainer held, out Hand hand)
            && !held.Container.Locked && !held.Container.IsEmpty && hand.GetComponentInParent<BodyReagents>() != null;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (DrinkableContainer.TryGetHeld(interactionEvent, out DrinkableContainer held, out Hand hand))
            {
                BodyReagents drinker = hand.GetComponentInParent<BodyReagents>();
                if (drinker != null)
                {
                    held.ServerDrink(drinker);
                }
            }

            return false;
        }
    }
}
