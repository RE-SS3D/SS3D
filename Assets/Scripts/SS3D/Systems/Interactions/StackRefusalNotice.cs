using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Client: says why the stack in hand doesn't join the one just clicked, when the click found nothing to do
    /// (inventory-storage.md §5). <see cref="StackPickupInteraction"/> is only offered when the two fit, so without this a stack
    /// of another kind, or one too big, looks as if the click was lost. Local, as the player's own client knows it all.
    /// </summary>
    internal static class StackRefusalNotice
    {
        /// <summary>Shows the line, if <paramref name="interactionEvent"/> is a stack in hand on another one within reach.</summary>
        public static void Show(InteractionEvent interactionEvent)
        {
            if (interactionEvent?.Source is not Item held || held.GetRootSource() is not Hand hand || !hand.CanUseHand)
            {
                return;
            }

            Item clicked = interactionEvent.Target.GetComponent<Item>();
            if (clicked == null || clicked == held || !held.IsStackable || !clicked.IsStackable
                || !OpenStorage.IsFreeToTake(clicked, hand) || !InteractionExtensions.RangeCheck(interactionEvent)
                || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            switch (ItemStackRules.Refusal(held.CanMergeWith(clicked), held.StackCount, clicked.StackCount, held.MaxStackSize))
            {
                case StackRefusal.Different:
                    messages.WarnLocal(ActionMessageKeys.StackDifferent, held.Name.ToLowerInvariant(), clicked.NetworkObject);
                    break;
                case StackRefusal.TooMany:
                    messages.WarnLocal(ActionMessageKeys.StackTooMany, held.MaxStackSize.ToString(), clicked.NetworkObject);
                    break;
            }
        }
    }
}
