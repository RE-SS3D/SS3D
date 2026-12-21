using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Engineering;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Click Open/Close for airlocks. Opening requires ID access; closing does not.
    /// </summary>
    public sealed class AirLockDoorInteraction : IUseInteraction, IClientInteractionSource
    {
        public string Name;
        public Sprite Icon;

        private readonly AirLockOpener _airLock;

        public AirLockDoorInteraction(AirLockOpener airLock)
        {
            _airLock = airLock;
        }

        public int Priority => _airLock.IsOpen ? 15 : 30;

        public InteractionClip Clip => InteractionClip.Reach;

        public string GetName(InteractionEvent interactionEvent)
        {
            return !string.IsNullOrEmpty(Name) ? Name : (_airLock.IsOpen ? "Close" : "Open");
        }

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Icon ? Icon : Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Open);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (!InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            // No power, no motors: the door neither opens nor closes by hand (a crowbar still forces it), and a
            // welded door doesn't move at all. A shut firelock around it keeps it shut.
            if (!_airLock.IsPowered || _airLock.IsWelded || (!_airLock.IsOpen && _airLock.IsSealed))
            {
                return false;
            }

            return true;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Entity entity = interactionEvent.Source.GetActorComponent<Entity>();
            HumanInventory inventory = entity != null ? entity.GetComponent<HumanInventory>() : null;

            // An electrified door shocks the hand that works it (/tg/ airlock shock on touch); insulated gloves don't.
            if (_airLock.TryGetComponent(out MachineWiring wiring) && wiring.IsLive
                && Electrocution.ServerShock(entity, Electrocution.SelectedSide(entity), _airLock.NetworkObject) == ShockOutcome.Shocked)
            {
                return false;
            }

            if (_airLock.IsOpen)
            {
                _airLock.ServerCloseFromInteraction(inventory);
                return true;
            }

            _airLock.TryServerOpenFromInteraction(inventory);
            return true;
        }
    }
}
