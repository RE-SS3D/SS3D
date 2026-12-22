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
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Furniture.Medical
{
    /// <summary>What the stasis bed's clicks share: a body in reach that isn't held by anything itself.</summary>
    internal static class StasisBedRules
    {
        public static bool TryGetActor(InteractionEvent interactionEvent, out NetworkObject actor)
        {
            actor = InteractionExtensions.RangeCheck(interactionEvent) ? InteractionActor.Of(interactionEvent) : null;
            return actor != null && !StowRegistry.IsStowed(actor.gameObject);
        }

        /// <summary>The body the actor drags, or null.</summary>
        public static BodyDraggable Dragged(NetworkObject actor) =>
            DragRegistry.TryGetTarget(actor, out object found) ? found as BodyDraggable : null;

        public static void Narrate(string key, NetworkObject actor, NetworkObject target, NetworkObject tool)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, actor, target, tool, ActionVisibility.Public);
            }
        }
    }

    /// <summary>Slides the stasis bed's cover open or shut.</summary>
    public sealed class StasisBedCoverInteraction : IInteraction
    {
        private readonly StasisBed _bed;

        public StasisBedCoverInteraction(StasisBed bed) => _bed = bed;

        /// <summary>A click on a shut empty bed; below lying on an open one and reading an occupied one.</summary>
        public int Priority => 20;

        public string GetName(InteractionEvent interactionEvent) => _bed.IsOpen ? "Close" : "Open";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            InteractionIconLookup.Get(_bed.IsOpen ? InteractionIcons.Close : InteractionIcons.Open);

        // The patient too: from the open bed they reach up and pull it shut. Once it is, their hands are no use
        // (StasisBedStow.UnderCover), and they push it open instead (StasisBedPushOpenInteraction).
        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_bed == null || !InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            NetworkObject actor = InteractionActor.Of(interactionEvent);
            return actor != null && (actor == _bed.Occupant || !StowRegistry.IsStowed(actor.gameObject));
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _bed.ServerSetOpen(!_bed.IsOpen);
            return false;
        }
    }

    /// <summary>
    /// The patient under the shut cover shoves it open (/tg/ resisting): the one thing they can do there, with no hands to
    /// use. They stay lying; getting up is asked for next.
    /// </summary>
    public sealed class StasisBedPushOpenInteraction : IInteraction, IHandsFreeInteraction, IAnyIntentInteraction
    {
        private readonly StasisBed _bed;

        public StasisBedPushOpenInteraction(StasisBed bed) => _bed = bed;

        public int Priority => 20;

        public string GetName(InteractionEvent interactionEvent) => "Open";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Open);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _bed != null && !_bed.IsOpen && _bed.IsAwakePatient(InteractionActor.Of(interactionEvent));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _bed.ServerSetOpen(true);
            return false;
        }
    }

    /// <summary>
    /// The patient gets off the open bed, as Stand up out of a chair. From the menu only: their click works the cover, so a
    /// stray one never throws them off. Holding the run key does the same (<see cref="StasisBedStow.OwnerInput"/>).
    /// </summary>
    public sealed class StasisBedGetUpInteraction : IInteraction, IHandsFreeInteraction, IAnyIntentInteraction,
        IMenuOnlyInteraction
    {
        private readonly StasisBed _bed;

        public StasisBedGetUpInteraction(StasisBed bed) => _bed = bed;

        public int Priority => 18;

        public string GetName(InteractionEvent interactionEvent) => "Get up";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Climb);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _bed != null && _bed.IsOpen && _bed.IsAwakePatient(InteractionActor.Of(interactionEvent));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _bed.ServerGetUp(InteractionActor.Of(interactionEvent));
            return false;
        }
    }

    /// <summary>Lie down on an open stasis bed (/tg/ buckling yourself to it).</summary>
    public sealed class StasisBedLieInteraction : IInteraction
    {
        private readonly StasisBed _bed;

        public StasisBedLieInteraction(StasisBed bed) => _bed = bed;

        public int Priority => 25;

        public string GetName(InteractionEvent interactionEvent) => "Lie down";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Sit;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _bed != null && _bed.IsOpen && _bed.Occupant == null
            && StasisBedRules.TryGetActor(interactionEvent, out NetworkObject actor)
            && !DragRegistry.TryGetTarget(actor, out _)
            && actor.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.State == BodyState.Locomotion;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            NetworkObject actor = InteractionActor.Of(interactionEvent);
            if (actor != null && _bed.ServerTryPut(actor.gameObject))
            {
                StasisBedRules.Narrate(ActionMessageKeys.StasisLieDown, actor, _bed.NetworkObject, null);
            }

            return false;
        }
    }

    /// <summary>Put a dragged body on an open stasis bed: a couple of seconds standing still, as into a disposal unit.</summary>
    public sealed class StasisBedPlaceInteraction : DelayedInteraction, IInteraction
    {
        private const float Seconds = 2f;

        private readonly StasisBed _bed;

        public StasisBedPlaceInteraction(StasisBed bed)
        {
            _bed = bed;
            Delay = Seconds;
        }

        /// <summary>What a click means while dragging someone.</summary>
        public int Priority => 35;

        public override string GetName(InteractionEvent interactionEvent) => "Place on bed";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Climb);

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _bed != null && _bed.IsOpen && _bed.Occupant == null
            && StasisBedRules.TryGetActor(interactionEvent, out NetworkObject actor) && StasisBedRules.Dragged(actor) != null;

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            NetworkObject actor = InteractionActor.Of(interactionEvent);
            BodyDraggable dragged = actor != null ? StasisBedRules.Dragged(actor) : null;
            if (dragged == null)
            {
                return false;
            }

            StasisBedRules.Narrate(ActionMessageKeys.StasisPutStart, actor, dragged.GetComponent<NetworkObject>(), _bed.NetworkObject);
            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            NetworkObject actor = InteractionActor.Of(interactionEvent);
            BodyDraggable dragged = actor != null ? StasisBedRules.Dragged(actor) : null;
            // Read before the bed takes the body, which ends the drag.
            if (dragged == null || _bed == null || !_bed.ServerTryPut(dragged.gameObject))
            {
                return;
            }

            StasisBedRules.Narrate(ActionMessageKeys.StasisPut, actor, dragged.GetComponent<NetworkObject>(), _bed.NetworkObject);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
            ReleaseCancelHooks();
        }
    }

    /// <summary>Help whoever lies on an open stasis bed off it (/tg/ unbuckling).</summary>
    public sealed class StasisBedTakeOffInteraction : IInteraction
    {
        private readonly StasisBed _bed;

        public StasisBedTakeOffInteraction(StasisBed bed) => _bed = bed;

        public int Priority => 15;

        public string GetName(InteractionEvent interactionEvent) => "Take off bed";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _bed != null && _bed.IsOpen && _bed.Occupant != null
            && StasisBedRules.TryGetActor(interactionEvent, out NetworkObject actor)
            && !DragRegistry.TryGetTarget(actor, out _);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            NetworkObject actor = InteractionActor.Of(interactionEvent);
            NetworkObject patient = _bed.Occupant;
            if (actor != null && patient != null && _bed.ServerTryTakeOff(actor.transform.position))
            {
                StasisBedRules.Narrate(ActionMessageKeys.StasisTookOff, actor, patient, _bed.NetworkObject);
            }

            return false;
        }
    }
}
