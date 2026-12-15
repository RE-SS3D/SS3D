using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Get up from the seat (/tg/ <c>user_unbuckle_mob</c>, clicking the chair): offered to its sitter once seated. Holding the
    /// run key does the same (<see cref="BodySeating.OwnerInput"/>). Runs on the server, which starts the get-up.
    /// </summary>
    public sealed class StandUpInteraction : IInteraction
    {
        public const string GenericName = "Stand up";

        private readonly SeatAnchor _seat;

        public StandUpInteraction(SeatAnchor seat)
        {
            _seat = seat;
        }

        public string GetGenericName() => GenericName;

        public string GetName(InteractionEvent interactionEvent) => GenericName;

        public Sprite GetIcon(InteractionEvent interactionEvent) => null;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = interactionEvent?.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            return _seat != null && body != null && _seat.Sitter == body.gameObject && SeatRules.MayStand(_seat.Phase);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            HumanoidBodyStateMachine body = interactionEvent.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body != null && _seat != null && _seat.Sitter == body.gameObject)
            {
                body.ServerTryStand();
            }

            return false;
        }
    }
}
