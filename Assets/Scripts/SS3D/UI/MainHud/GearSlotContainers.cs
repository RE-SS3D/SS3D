using System.Linq;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MainHud.Components;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// The container behind each gear-strip well. Both pockets are <see cref="ContainerType.Pocket"/>, one item each, and
    /// are told apart by their order on the body: the left pocket is the first (Documents/design/inventory-storage.md §2).
    /// </summary>
    internal static class GearSlotContainers
    {
        public static ContainerType TypeOf(HandsGearStrip.GearSlot slot) => slot switch
        {
            HandsGearStrip.GearSlot.Belt => ContainerType.Belt,
            HandsGearStrip.GearSlot.Id => ContainerType.Identification,
            HandsGearStrip.GearSlot.PocketLeft or HandsGearStrip.GearSlot.PocketRight => ContainerType.Pocket,
            HandsGearStrip.GearSlot.Back => ContainerType.Bag,
            _ => ContainerType.None,
        };

        /// <summary>Which container of its type the well shows: 1 for the right pocket, else 0.</summary>
        public static int IndexOf(HandsGearStrip.GearSlot slot) => slot == HandsGearStrip.GearSlot.PocketRight ? 1 : 0;

        public static bool TryGet(HumanInventory inventory, HandsGearStrip.GearSlot slot, out AttachedContainer container)
        {
            container = null;
            return inventory != null && inventory.TryGetTypeContainer(TypeOf(slot), IndexOf(slot), out container);
        }

        public static Item ItemIn(HumanInventory inventory, HandsGearStrip.GearSlot slot) =>
            TryGet(inventory, slot, out AttachedContainer container) ? container.Items.FirstOrDefault() : null;
    }
}
