using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Climb into a disposal unit, or put a dragged body in (design disposal.md §8, /tg/ <c>stuff_mob_in</c>): both take a
    /// couple of seconds standing still, and whoever is near sees them begin. A delivery chute takes a dragged crate or
    /// locker the same way.
    /// </summary>
    public sealed class DisposalStuffInteraction : DelayedInteraction, IInteraction
    {
        private const float Seconds = 2f;

        private readonly DisposalUnit _unit;

        /// <summary>True: a dragged body goes in; false: the actor climbs in.</summary>
        private readonly bool _dragged;

        public DisposalStuffInteraction(DisposalUnit unit, bool dragged)
        {
            _unit = unit;
            _dragged = dragged;
            Delay = Seconds;
        }

        public override string GetName(InteractionEvent interactionEvent) => _dragged ? "Put in" : "Climb in";

        public override InteractionId Id => InteractionId.Of(GetType(), _dragged ? "PutInDisposal" : "ClimbIntoDisposal");

        public override Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Climb);

        /// <summary>
        /// Putting a dragged body in is what a click means while dragging one; climbing in waits in the radial, below
        /// opening the window (30).
        /// </summary>
        public int Priority => _dragged ? 35 : 10;

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_unit == null || !InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (actor == null || StowRegistry.IsStowed(actor.gameObject))
            {
                return false;
            }

            bool dragging = DragRegistry.TryGetTarget(actor, out object found);
            if (_dragged)
            {
                return found is BodyDraggable || Freight(found) != null;
            }

            // Climbing in is standing, with nobody in tow; whatever is in hand comes along (/tg/ stuff_mob_in).
            return !dragging && actor.TryGetComponent(out HumanoidBodyStateMachine body)
                && body.Snapshot.State == BodyState.Locomotion;
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (_unit.ServerRefusesSide(DisposalActor.Of(interactionEvent)))
            {
                return false;
            }

            Say(_dragged ? ActionMessageKeys.DisposalPutStart : ActionMessageKeys.DisposalClimbStart, interactionEvent);
            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            // They may have walked round it while the bar ran.
            if (actor == null || _unit == null || _unit.ServerRefusesSide(actor))
            {
                return;
            }

            // Read before the unit takes the body, which ends the drag.
            GameObject body = Body(actor);
            if (body == null)
            {
                return;
            }

            NetworkObject target = body.GetComponent<NetworkObject>();
            bool taken = _dragged && body.TryGetComponent(out FurnitureParcel furniture)
                ? _unit.ServerCatch(furniture)
                : _unit.ServerTryTakeIn(body);
            if (taken && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                if (_dragged)
                {
                    messages.Narrate(ActionMessageKeys.DisposalPut, actor, target, _unit.NetworkObject, ActionVisibility.Public);
                }
                else
                {
                    messages.Narrate(ActionMessageKeys.DisposalClimbed, actor, _unit.NetworkObject, null, ActionVisibility.Public);
                }
            }
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            ReleaseCancelHooks();
        }

        private GameObject Body(NetworkObject actor)
        {
            if (!_dragged)
            {
                return actor.gameObject;
            }

            if (!DragRegistry.TryGetTarget(actor, out object found))
            {
                return null;
            }

            return found is BodyDraggable dragged ? dragged.gameObject : Freight(found)?.gameObject;
        }

        /// <summary>The crate or locker they drag, if this is a chute, which takes one.</summary>
        private FurnitureParcel Freight(object dragged) =>
            _unit.IsChute && dragged is Draggable draggable && draggable.TryGetComponent(out FurnitureParcel furniture)
                ? furniture
                : null;

        private void Say(string key, InteractionEvent interactionEvent)
        {
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            GameObject body = actor != null ? Body(actor) : null;
            if (body == null || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            NetworkObject target = _dragged ? body.GetComponent<NetworkObject>() : _unit.NetworkObject;
            messages.Narrate(key, actor, target, _dragged ? _unit.NetworkObject : null, ActionVisibility.Public);
        }
    }
}
