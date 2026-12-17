using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MainHud.Components;

namespace SS3D.UI.MainHud
{
    /// <summary>Dims the wells whose item waits for the hand to move it, from the click until it lands.</summary>
    internal static class PendingMoveHighlight
    {
        private static readonly HandsGearStrip.GearSlot[] GearSlots =
            (HandsGearStrip.GearSlot[])System.Enum.GetValues(typeof(HandsGearStrip.GearSlot));

        public static void Refresh(MainHudView view, HumanInventory inventory, Hands hands)
        {
            if (inventory == null)
            {
                return;
            }

            bool any = inventory.Pending.Any;
            view.SetHandPending(HandsGearStrip.HandSlot.Left, any && IsMoving(inventory, HandItem(hands, 0)));
            view.SetHandPending(HandsGearStrip.HandSlot.Right, any && IsMoving(inventory, HandItem(hands, 1)));
            foreach (HandsGearStrip.GearSlot slot in GearSlots)
            {
                view.SetGearPending(slot, any && GearSlotContainers.TryGet(inventory, slot, out AttachedContainer container)
                    && AnyMoving(inventory, container));
            }

            view.Equipment.GetInventorySlot(EquipmentGrid.Slot.SuitStorage).Pending =
                any && AnyMoving(inventory, ContainerType.SuitStorage);
        }

        private static Item HandItem(Hands hands, int index) =>
            hands != null && index < hands.PlayerHands.Count && hands.PlayerHands[index] != null
                ? hands.PlayerHands[index].ItemInHand
                : null;

        private static bool IsMoving(HumanInventory inventory, Item item) => item != null && inventory.Pending.IsPending(item);

        /// <summary>Whether anything in a slot of this type is on its way.</summary>
        private static bool AnyMoving(HumanInventory inventory, ContainerType type)
        {
            for (int index = 0; inventory.TryGetTypeContainer(type, index, out AttachedContainer container); index++)
            {
                if (AnyMoving(inventory, container))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool AnyMoving(HumanInventory inventory, AttachedContainer container)
        {
            foreach (Item item in container.Items)
            {
                if (IsMoving(inventory, item))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
