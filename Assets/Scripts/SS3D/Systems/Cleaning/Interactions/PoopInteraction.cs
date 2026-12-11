using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Poops on the floor or into an open container (cleaning.md §2): from the radial menu with M held, never a plain click,
    /// which pees.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class PoopInteraction : DelayedInteraction, IInteraction, IMenuOnlyInteraction
    {
        private readonly BodyWaste _body;

        public PoopInteraction(BodyWaste body)
        {
            _body = body;
            Delay = BodyWaste.PoopSeconds;
            CheckInterval = 0.1f;
        }

        public int Priority => 0;

        public override string GetName(InteractionEvent interactionEvent) => "Poop";

        public override string GetGenericName() => "Poop";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Discard;

        public override bool CanInteract(InteractionEvent interactionEvent) => _body != null && _body.CanAim(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference) =>
            _body.ServerCanPoop() && base.Start(interactionEvent, reference);

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) => _body.ServerPoop(interactionEvent);
    }
}
