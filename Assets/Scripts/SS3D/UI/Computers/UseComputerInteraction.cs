using SS3D.Data;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.UI.Computers
{
    /// <summary>Use in the hand: opens the device's screen. Offered only in the hand acting.</summary>
    public sealed class UseComputerInteraction : IUseInteraction
    {
        private readonly PdaInterfaceController _pda;

        public UseComputerInteraction(PdaInterfaceController pda) => _pda = pda;

        public int Priority => 60;

        public string GetName(InteractionEvent interactionEvent) => "Use";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.MachineInterface;

        public bool CanInteract(InteractionEvent interactionEvent) => _pda != null && _pda.IsHeldBy(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent) && _pda.IsServerInitialized
                && interactionEvent.Source.GetRootSource() is Hand { HandsController: { } hands })
            {
                _pda.ServerOpenFor(hands.Owner);
            }

            return false;
        }
    }
}
