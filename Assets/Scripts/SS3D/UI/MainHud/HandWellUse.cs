using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// A click on the other hand's well, as in SS13: the item in the selected hand is used on the one in the clicked hand (a shell
    /// loads the broken-open shotgun). It runs the default of the target-bound verbs the selected hand offers on that item; with
    /// none, the click selects the hand as before.
    /// </summary>
    public static class HandWellUse
    {
        /// <summary>True when an interaction ran, so the click must not also select <paramref name="clicked"/>.</summary>
        public static bool TryUseSelectedOn(HumanInventory inventory, Hands hands, Hand clicked)
        {
            Hand selected = hands.SelectedHand;
            Item held = selected != null ? selected.ItemInHand : null;
            Item target = clicked.ItemInHand;
            if (held == null || target == null || selected == clicked)
            {
                return false;
            }

            // An item on its way into storage is no longer there to use. The hand is the source, as for the HUD's other uses
            // (InteractionController.TryUseHeldItem); verbs read the held item through it.
            return inventory.Pending.Destination(held) == null
                && inventory.Pending.Destination(target) == null
                && inventory.TryGetComponent(out InteractionController controller)
                && controller.InteractInHand(target.gameObject, selected.gameObject, includeSourceOnly: false);
        }
    }
}
