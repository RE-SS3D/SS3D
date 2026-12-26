using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>Gets on a vehicle, with a key in it or not (/tg/ <c>buckle_mob</c>): offered to a standing body near its footplates.</summary>
    public sealed class RideInteraction : IInteraction
    {
        private readonly RiddenVehicle _vehicle;

        public RideInteraction(RiddenVehicle vehicle) => _vehicle = vehicle;

        public string GetName(InteractionEvent interactionEvent) => "Ride";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Sit;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = interactionEvent?.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            return _vehicle != null && body != null && !_vehicle.IsPulled
                && SeatRules.MaySit(body.Snapshot.State, _vehicle.Phase, body.transform.position, _vehicle.SitTransform.position);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            HumanoidBodyStateMachine body = interactionEvent.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body == null || _vehicle == null)
            {
                return false;
            }

            // Backed against a wall there is nowhere to stand on it: it has to be pulled out first.
            if (_vehicle.Room.Blocked(_vehicle.transform.position, _vehicle.transform.eulerAngles.y) > 0)
            {
                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(ActionMessageKeys.VehicleNoRoom, InteractionActor.Of(interactionEvent), item: _vehicle.NetworkObject);
                }

                return false;
            }

            body.ServerTrySit(_vehicle);
            return false;
        }
    }

    /// <summary>Gets off it again. Holding the run key once it has stopped does the same.</summary>
    public sealed class GetOffInteraction : IInteraction, IMenuOnlyInteraction
    {
        private readonly RiddenVehicle _vehicle;

        public GetOffInteraction(RiddenVehicle vehicle) => _vehicle = vehicle;

        public string GetName(InteractionEvent interactionEvent) => "Get off";

        public Sprite GetIcon(InteractionEvent interactionEvent) => null;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = interactionEvent?.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            return _vehicle != null && body != null && _vehicle.Sitter == body.gameObject && SeatRules.MayStand(_vehicle.Phase);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            HumanoidBodyStateMachine body = interactionEvent.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body != null && _vehicle != null && _vehicle.Sitter == body.gameObject)
            {
                body.ServerTryStand();
            }

            return false;
        }
    }

    /// <summary>Puts the held key in. Offered with one in it too, which says so, or a click would drop the key.</summary>
    public sealed class InsertKeyInteraction : IPlaceInteraction, IHeldItemInteraction
    {
        private readonly VehicleIgnition _ignition;

        public InsertKeyInteraction(VehicleIgnition ignition) => _ignition = ignition;

        public int Priority => 46;

        public string GetName(InteractionEvent interactionEvent) => "Insert key";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _ignition != null && _ignition.Fits(interactionEvent.Source as Item) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _ignition.ServerInsert(interactionEvent.Source as Item, InteractionActor.Of(interactionEvent));
            return false;
        }
    }

    /// <summary>Its rider takes the key out into an empty hand (/tg/'s alt-click, from the menu here).</summary>
    public sealed class TakeKeyInteraction : IInteraction, IMenuOnlyInteraction
    {
        private readonly VehicleIgnition _ignition;

        public TakeKeyInteraction(VehicleIgnition ignition) => _ignition = ignition;

        public string GetName(InteractionEvent interactionEvent) => "Take key";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = interactionEvent?.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            return _ignition != null && _ignition.HasKey && body != null && _ignition.IsRider(body.gameObject)
                && interactionEvent.Source is Hand hand && hand.IsEmpty();
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            SingleSlotOps.TakeInto(_ignition.Key, interactionEvent.Source as Hand);
            return false;
        }
    }
}
