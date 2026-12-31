using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// The steps that put cuffs on someone and take them off again: they run under any intent, are told to those near, and
    /// stop when either of the two walks off (/tg/'s <c>do_after</c> on a target).
    /// </summary>
    public abstract class RestraintInteraction : DelayedInteraction, IInteraction, INarratedInteraction, IAnyIntentInteraction
    {
        /// <summary>The visibility levels (<c>ActionVisibility</c>).</summary>
        protected const byte Public = 0;

        private string _line;
        private BodyRestraint _other;
        private GroundedPoint _otherStart;

        protected RestraintInteraction(float seconds)
        {
            Delay = seconds;
            CheckInterval = 0.25f;
        }

        /// <summary>Above a held item's other verbs on a person, so the click that carries cuffs cuffs.</summary>
        public virtual int Priority => 45;

        public override Sprite GetIcon(InteractionEvent interactionEvent) =>
            InteractionIconLookup.Get(SS3D.Data.Generated.InteractionIcons.Restrain);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _other = Body(interactionEvent) is { } body && !IsOwn(interactionEvent, body) ? body : null;
            _otherStart = PlaceOf(_other);
            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null)
            {
                return false;
            }

            narration = new InteractionNarration(_line, Public, InteractionNarration.ActorOf(interactionEvent),
                InteractionNarration.TargetOf(interactionEvent), null, float.NaN);
            _line = null;
            return true;
        }

        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent) =>
            OtherMoved() ? DelayedCancelReason.Moved : DelayedCancelReason.Interrupted;

        /// <summary>
        /// The other one walked off since this step began. Someone off their feet can't get out of it that way: falling, crawling
        /// and rising don't count, and only the reach check ends the step.
        /// </summary>
        protected bool OtherMoved()
        {
            if (!HasStarted || _other == null)
            {
                return false;
            }

            if (_other.IsOffItsFeet)
            {
                _otherStart = PlaceOf(_other);
                return false;
            }

            return !InteractionExtensions.CharacterMoveCheck(_otherStart.World, _other.transform.position);
        }

        private static GroundedPoint PlaceOf(BodyRestraint body) => body != null ? new GroundedPoint(body.gameObject, body.transform.position) : default;

        protected static BodyRestraint Body(InteractionEvent interactionEvent) =>
            interactionEvent.Target is Component target && target != null && target.TryGetComponent(out BodyRestraint body) ? body : null;

        /// <summary>
        /// The person is in the hand's reach, not only the spot that was clicked: they may have crawled or been dragged off since,
        /// and a client picks that spot itself.
        /// </summary>
        protected static bool InReach(InteractionEvent interactionEvent) =>
            InteractionExtensions.RangeCheck(new InteractionEvent(interactionEvent.Source, interactionEvent.Target));

        protected static bool IsOwn(InteractionEvent interactionEvent, BodyRestraint body)
        {
            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            return actor != null && actor == body.NetworkObject;
        }

        /// <summary>The line the runtime asks for once this step's start returns.</summary>
        protected void Say(string key) => _line = key;

        /// <summary>The line for the end of the step, told at once.</summary>
        protected void SayNow(InteractionEvent interactionEvent, string key)
        {
            _line = key;
            InteractionNarration.TryRaise(this, interactionEvent);
        }
    }
}
