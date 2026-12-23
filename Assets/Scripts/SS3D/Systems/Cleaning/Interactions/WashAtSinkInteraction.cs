using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Washes what is in the hand at a sink, or with an empty one the hands, or the gloves on them (cleaning.md §3, /tg/'s
    /// <c>sink.dm</c>: four seconds). A vessel is filled there instead, and a mop wetted.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class WashAtSinkInteraction : DelayedInteraction, IInteraction
    {
        public WashAtSinkInteraction()
        {
            Delay = 4f;
            CheckInterval = 0.1f;
        }

        // Over Drop; under filling and emptying a vessel.
        public int Priority => 20;

        public override string GetName(InteractionEvent interactionEvent) => Held(interactionEvent) != null ? "Wash" : "Wash hands";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Clean;

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            Item held = Held(interactionEvent);
            return InteractionExtensions.RangeCheck(interactionEvent) && Person(interactionEvent) != null
                   && (held == null || !(OpenVessel.TryGet(held.gameObject, out _) || held.TryGetComponent(out Mop _)));
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink)
            {
                sink.ServerRun();
            }

            return base.Start(interactionEvent, reference);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (interactionEvent.Target is Sink sink)
            {
                sink.ServerWash(Person(interactionEvent), Held(interactionEvent));
            }
        }

        private static Item Held(InteractionEvent interactionEvent) =>
            interactionEvent.Source is IGameObjectProvider held && held.GameObject != null && held.GameObject.TryGetComponent(out Item item) ? item : null;

        private static Entity Person(InteractionEvent interactionEvent) =>
            interactionEvent.Source.GetRootSource() is IGameObjectProvider hand && hand.GameObject != null ? hand.GameObject.GetComponentInParent<Entity>() : null;
    }
}
