using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>Hangs the held extinguisher in an open, empty cabinet; a click on the open door shuts it instead.</summary>
    public sealed class CabinetStoreInteraction : IPlaceInteraction, IHeldItemInteraction
    {
        private readonly ExtinguisherCabinet _cabinet;

        public CabinetStoreInteraction(ExtinguisherCabinet cabinet)
        {
            _cabinet = cabinet;
        }

        public int Priority => 30;

        public string GetName(InteractionEvent interactionEvent) => "Put extinguisher back";

        public string GetGenericName() => "StoreExtinguisher";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cabinet != null && !(interactionEvent.HasPoint && _cabinet.IsOnOpenDoor(interactionEvent.Point)) && _cabinet.CanStore(interactionEvent.Source as Item) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cabinet.ServerStore(interactionEvent.Source as Item);
            return false;
        }
    }
}
