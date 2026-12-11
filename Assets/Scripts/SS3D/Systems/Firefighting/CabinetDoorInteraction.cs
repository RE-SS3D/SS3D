using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>Opens or shuts an extinguisher cabinet's door.</summary>
    public sealed class CabinetDoorInteraction : IUseInteraction
    {
        private readonly ExtinguisherCabinet _cabinet;

        public CabinetDoorInteraction(ExtinguisherCabinet cabinet)
        {
            _cabinet = cabinet;
        }

        public int Priority => 20;

        public string GetName(InteractionEvent interactionEvent) => _cabinet.IsOpen ? "Close cabinet" : "Open cabinet";

        public string GetGenericName() => "ExtinguisherCabinetDoor";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cabinet != null && _cabinet.CanWorkDoor && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _cabinet.ServerSetOpen(!_cabinet.IsOpen);
            return false;
        }
    }
}
