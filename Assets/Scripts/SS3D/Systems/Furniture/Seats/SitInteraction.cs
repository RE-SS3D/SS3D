using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Sit on a seat (catalog U23, /tg/ <c>buckle_mob</c>): offered to a standing body within <see cref="SeatRules.SitReach"/>
    /// of a free seat. Runs on the server, which checks again and starts the sit-down (<see cref="BodySeating"/>).
    /// </summary>
    public sealed class SitInteraction : IInteraction
    {
        public const string GenericName = "Sit";

        private readonly SeatAnchor _seat;

        public SitInteraction(SeatAnchor seat)
        {
            _seat = seat;
        }

        public string GetGenericName() => GenericName;

        public string GetName(InteractionEvent interactionEvent) => GenericName;

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Sit;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = interactionEvent?.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            return _seat != null && body != null
                && SeatRules.MaySit(body.Snapshot.State, _seat.Phase, body.transform.position, _seat.SitTransform.position);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            HumanoidBodyStateMachine body = interactionEvent.Source?.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body != null && _seat != null)
            {
                body.ServerTrySit(_seat);
            }

            return false;
        }
    }
}
