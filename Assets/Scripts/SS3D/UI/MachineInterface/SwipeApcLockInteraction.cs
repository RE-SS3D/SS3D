using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Data.Generated;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Swipes an ID at an APC to lock or unlock it (/tg/ <c>togglelock</c>). With an ID or a PDA in hand it is what a click does;
    /// with an empty hand the worn ID does it, from the menu. An open cover is in the way.
    /// </summary>
    public sealed class SwipeApcLockInteraction : IUseInteraction
    {
        private readonly ApcController _apc;
        private readonly bool _withCard;

        public SwipeApcLockInteraction(ApcController apc, bool withCard)
        {
            _apc = apc;
            _withCard = withCard;
        }

        /// <summary>A held ID wins the click over the panel (60); without one the panel does.</summary>
        public int Priority => _withCard ? 65 : 50;

        public InteractionId Id => InteractionId.Of(GetType(), _withCard ? "SwipeApcLockWithCard" : "SwipeApcLock");

        public string GetName(InteractionEvent interactionEvent) => _apc != null && _apc.IsUnlocked ? "Lock controls" : "Unlock controls";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            InteractionIconLookup.Get(_apc != null && _apc.IsUnlocked ? InteractionIcons.Lock : InteractionIcons.Unlock);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_apc == null || interactionEvent == null || _apc.IsBroken || (_apc.TryGetComponent(out ApcCover cover) && cover.IsOpen))
            {
                return false;
            }

            bool fits = _withCard
                ? AccessGatedMachineInterfaceBehaviour.CardIn(interactionEvent.Source as Item) != null
                : interactionEvent.Source is Hand hand && hand.IsEmpty();
            return fits
                   && PowerCellInteractionContext.ActorCanAct(interactionEvent)
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _apc.ServerSwipeId(PowerCellInteractionContext.HandOf(interactionEvent).HandsController.Inventory);
            }

            return false;
        }
    }
}
