using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MainHud.Components;

namespace SS3D.UI.MainHud
{
    /// <summary>Dims the wells whose item waits for the hand to move it, from the click until it lands.</summary>
    internal static class PendingMoveHighlight
    {
        public static void Refresh(MainHudView view, HumanInventory inventory, Hands hands)
        {
            if (inventory == null)
            {
                return;
            }

            bool any = inventory.Pending.Any;
            view.SetHandPending(HandsGearStrip.HandSlot.Left, any && IsMoving(inventory, HandItem(hands, 0)));
            view.SetHandPending(HandsGearStrip.HandSlot.Right, any && IsMoving(inventory, HandItem(hands, 1)));
            view.SetGearPending(HandsGearStrip.GearSlot.Belt, any && AnyMoving(inventory, ContainerType.Belt));
            view.SetGearPending(HandsGearStrip.GearSlot.Id, any && AnyMoving(inventory, ContainerType.Identification));
            view.SetGearPending(HandsGearStrip.GearSlot.Pocket, any && AnyMoving(inventory, ContainerType.Pocket));
            view.SetGearPending(HandsGearStrip.GearSlot.Back, any && AnyMoving(inventory, ContainerType.Bag));
            view.Equipment.GetInventorySlot(EquipmentGrid.Slot.SuitStorage).Pending =
                any && AnyMoving(inventory, ContainerType.SuitStorage);
        }

        private static Item HandItem(Hands hands, int index) =>
            hands != null && index < hands.PlayerHands.Count && hands.PlayerHands[index] != null
                ? hands.PlayerHands[index].ItemInHand
                : null;

        private static bool IsMoving(HumanInventory inventory, Item item) => item != null && inventory.Pending.IsPending(item);

        /// <summary>Whether anything in a slot of this type is on its way (a second pocket included).</summary>
        private static bool AnyMoving(HumanInventory inventory, ContainerType type)
        {
            for (int index = 0; inventory.TryGetTypeContainer(type, index, out AttachedContainer container); index++)
            {
                foreach (Item item in container.Items)
                {
                    if (IsMoving(inventory, item))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
