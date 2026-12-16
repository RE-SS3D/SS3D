using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Fills the held container with water at a sink by its pour amount, on top of whatever is in it (/tg/'s <c>sink.dm</c>,
    /// owner i): the bucket's and the mug's amounts start at full, so they still fill to the brim.
    /// </summary>
    public sealed class FillAtSinkInteraction : IInteraction
    {
        // Over Drop and a plain use of the sink; emptying comes after it.
        public int Priority => 40;

        public string GetName(InteractionEvent interactionEvent) => "Fill with water";

        public string GetGenericName() => "FillAtSink";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return OpenVessel.TryGetHeld(interactionEvent, out SubstanceContainer container)
                   && container.Refillable && container.RemainingVolumeMl > SubstanceConstants.VolumeEpsilonMl
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink && OpenVessel.TryGetHeld(interactionEvent, out SubstanceContainer container))
            {
                container.Add(MatterAccount.Supply, CoreReagents.Water, Mathf.Min(container.TransferAmountMl, container.RemainingVolumeMl));
                sink.ServerRun();
            }

            return false;
        }
    }
}
