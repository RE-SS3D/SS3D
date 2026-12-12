using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>Fills the held extinguisher from a water tank. Offered on a full one too, so the click doesn't spray the tank.</summary>
    public sealed class ExtinguisherRefillInteraction : IToolInteraction
    {
        private readonly FireExtinguisher _extinguisher;
        private readonly SubstanceContainer _tank;

        public ExtinguisherRefillInteraction(FireExtinguisher extinguisher, SubstanceContainer tank)
        {
            _extinguisher = extinguisher;
            _tank = tank;
        }

        public int Priority => 96;

        public string GetName(InteractionEvent interactionEvent) => "Refill";

        public string GetGenericName() => "RefillExtinguisher";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _extinguisher != null && _tank != null && InteractionExtensions.RangeCheck(interactionEvent.WithTarget(_tank));

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _extinguisher.ServerRefill(_tank);
            return false;
        }
    }
}
