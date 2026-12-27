using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Pulls on your lit smoke, held or between your lips (smoking.md §3). A press of the use key is a puff; held, the pull goes on
    /// (<see cref="SmokeDrag"/>) and the breath out grows with it. From the lips it takes no hands.
    /// </summary>
    public sealed class PuffInteraction : IInteraction, IHoldRepeatInteraction
    {
        private readonly Smokable _smoke;

        public PuffInteraction(Smokable smoke) => _smoke = smoke;

        public int Priority => 60;

        /// <summary>Before the hand of the last gesture leaves the lips.</summary>
        public float RepeatSeconds => 1f;

        public InteractionClip Clip => _smoke == null || (_smoke.Item.Container != null && _smoke.Item.Container.Type == Inventory.Containers.ContainerType.Mask)
            ? InteractionClip.None
            : _smoke.IsPulled ? InteractionClip.SmokeHold : InteractionClip.Smoke;

        public string GetName(InteractionEvent interactionEvent) => "Smoke";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Smoke);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _smoke != null && _smoke.IsLit
            && (interactionEvent.TryGetHeldTarget(out Smokable held) ? held == _smoke : SmokerBody.IsInOwnMouth(interactionEvent.Source, _smoke));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _smoke.ServerPuff(interactionEvent.Source.GetActorComponent<Entity>());
            return false;
        }
    }
}
