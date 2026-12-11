using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using UnityEngine;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>Bare hands on a shut firelock: all they can do is knock (design/atmospherics.md §5).</summary>
    public sealed class FirelockKnockInteraction : IUseInteraction, INarratedInteraction
    {
        private readonly Firelock _firelock;

        public FirelockKnockInteraction(Firelock firelock)
        {
            _firelock = firelock;
        }

        public int Priority => 15;

        public string GetName(InteractionEvent interactionEvent) => "Knock";

        public string GetGenericName() => "Knock";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _firelock != null && !_firelock.IsOpen && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _firelock.ServerKnock();
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = new InteractionNarration(ActionMessageKeys.Knock, (byte)ActionVisibility.Public,
                InteractionNarration.ActorOf(interactionEvent), InteractionNarration.TargetOf(interactionEvent), null);
            return narration.Actor != null;
        }
    }
}
