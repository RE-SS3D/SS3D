using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// Put whoever you drag or hold in an open locker and shut it on them (/tg/ <c>mouse_drop_receive</c>). They go down in there,
    /// which leaves time to lock it.
    /// </summary>
    public sealed class LockerPutInInteraction : DelayedInteraction, IInteraction
    {
        private readonly LockerOccupants _people;

        public LockerPutInInteraction(LockerOccupants people)
        {
            _people = people;
            Delay = LockerHideRules.PutInSeconds;
        }

        /// <summary>What a click means while dragging someone: over shutting the door and storing what the other hand holds.</summary>
        public int Priority => 35;

        public override string GetName(InteractionEvent interactionEvent) => "Put in";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Climb);

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _people != null && _people.IsOpen && InteractionExtensions.RangeCheck(interactionEvent)
            && TryGetDragged(interactionEvent, out _, out _);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Say(ActionMessageKeys.LockerPutStart, interactionEvent);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => ReleaseCancelHooks();

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Read before the locker takes the body, which ends the drag.
            if (!TryGetDragged(interactionEvent, out NetworkObject actor, out BodyDraggable dragged))
            {
                return;
            }

            if (_people.ServerTryShutIn(dragged.gameObject, LockerHideRules.PutInDownSeconds, actor.transform.position))
            {
                Say(ActionMessageKeys.LockerPut, actor, dragged);
            }
        }

        private static bool TryGetDragged(InteractionEvent interactionEvent, out NetworkObject actor, out BodyDraggable dragged)
        {
            actor = InteractionActor.Of(interactionEvent);
            dragged = actor != null && DragRegistry.TryGetTarget(actor, out object found) ? found as BodyDraggable : null;
            return dragged != null;
        }

        private void Say(string key, InteractionEvent interactionEvent)
        {
            if (TryGetDragged(interactionEvent, out NetworkObject actor, out BodyDraggable dragged))
            {
                Say(key, actor, dragged);
            }
        }

        private void Say(string key, NetworkObject actor, BodyDraggable dragged)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, dragged.NetworkObject, _people.NetworkObject, ActionVisibility.Public);
            }
        }
    }
}
