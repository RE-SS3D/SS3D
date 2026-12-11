using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Pees at the floor or into an open container (cleaning.md §2): a click with M held. A stream for a couple of seconds;
    /// moving breaks it off.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class PeeInteraction : DelayedInteraction, IInteraction
    {
        private readonly BodyWaste _body;

        public PeeInteraction(BodyWaste body)
        {
            _body = body;
            Delay = BodyWaste.PeeSeconds;
            CheckInterval = 0.1f;
        }

        // Above everything an empty hand does, so a click with M held pees: it's only offered then.
        public int Priority => 150;

        public override string GetName(InteractionEvent interactionEvent) => "Pee";

        public override string GetGenericName() => "Pee";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public override bool CanInteract(InteractionEvent interactionEvent) => _body != null && _body.CanAim(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference) =>
            _body.ServerStartPee(interactionEvent) && base.Start(interactionEvent, reference);

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => _body.ServerStopPee();

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference) => _body.ServerStopPee();
    }
}
