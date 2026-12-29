using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>The lines a hold is told in (ActionMessageKeys has their text).</summary>
    public static class GrabLines
    {
        public const string Held = "action.grab_hold";
        public const string Tightening = "action.grab_tighten";
        public const string Choked = "action.grab_choke";
        public const string Eased = "action.grab_ease";
        public const string Loosened = "action.grab_loosened";
        public const string Thrown = "action.grab_throw";
        public const string Crashed = "action.grab_crash";
        public const string Slammed = "action.grab_slam";
        public const string Struggling = "action.grab_resist";
        public const string BrokeFree = "action.grab_escape";

        /// <summary>The visibility level (<c>ActionVisibility</c>): everyone near reads them.</summary>
        internal const byte Public = 0;
    }

    /// <summary>
    /// The two timed steps of a hold, tightening it and getting out of it. They run under any intent and whichever hand is
    /// selected, as the hand that matters is the one already holding or none, and never on a plain click.
    /// </summary>
    public abstract class GrabInteraction : DelayedInteraction, IInteraction, IAnyIntentInteraction, IHandsFreeInteraction, IMenuOnlyInteraction
    {
        protected GrabInteraction(BodyDraggable body, float seconds)
        {
            Body = body;
            Delay = seconds;
            CheckInterval = 0.1f;
        }

        /// <summary>The body that is held.</summary>
        protected BodyDraggable Body { get; }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        protected bool IsActor(InteractionEvent interactionEvent, NetworkObject body)
        {
            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            return actor != null && actor == body;
        }

        protected static void Tell(string line, NetworkObject actor, NetworkObject target) =>
            InteractionNarration.Raise(new InteractionNarration(line, GrabLines.Public, actor, target, null));
    }
}
