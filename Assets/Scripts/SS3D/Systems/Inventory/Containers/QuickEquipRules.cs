using System.Collections.Generic;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Where the quick equip key puts what the hand holds (inventory-storage.md §9; /tg/ <c>equip_to_appropriate_slot</c>).
    /// Pure, so EditMode tests can check it.
    /// </summary>
    public static class QuickEquipRules
    {
        /// <summary>Worn before carried: /tg/'s order, with the PDA slot SS3D has after the ID, and the pockets last.</summary>
        public static readonly IReadOnlyList<ContainerType> SlotOrder = new[]
        {
            ContainerType.Bag, ContainerType.Identification, ContainerType.Pda, ContainerType.Jumpsuit, ContainerType.ExoSuit,
            ContainerType.Mask, ContainerType.Head, ContainerType.ShoeLeft, ContainerType.ShoeRight, ContainerType.GloveLeft,
            ContainerType.GloveRight, ContainerType.EarLeft, ContainerType.EarRight, ContainerType.Glasses, ContainerType.Belt,
            ContainerType.SuitStorage, ContainerType.Pocket,
        };

        /// <summary>The worn storage the item goes into once no slot takes it, in this order.</summary>
        public static readonly IReadOnlyList<ContainerType> StorageOrder = new[] { ContainerType.Belt, ContainerType.Bag };
    }
}
