using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>Tips everything in the held container down a sink.</summary>
    public sealed class EmptyIntoSinkInteraction : IInteraction
    {
        public int Priority => 30;

        public string GetName(InteractionEvent interactionEvent) => "Empty";

        public string GetGenericName() => "EmptyIntoSink";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return OpenVessel.TryGetHeld(interactionEvent, out SubstanceContainer container) && !container.IsEmpty
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink && OpenVessel.TryGetHeld(interactionEvent, out SubstanceContainer container))
            {
                container.Empty(MatterAccount.Supply);
                CleaningSounds.ServerPlay(CleaningSounds.Slosh, sink.transform.position, sink.NetworkObject, 0.5f, 0.85f);
            }

            return false;
        }
    }
}
