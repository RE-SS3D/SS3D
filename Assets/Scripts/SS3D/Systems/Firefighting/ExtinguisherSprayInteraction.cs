using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// Sprays the held extinguisher toward the clicked point. Like /tg/'s, an extinguisher with its safety off takes every
    /// click but the ones on a water tank or its cabinet. It stays offered between sprays, so clicking fast can't fall
    /// through to Drop.
    /// </summary>
    public sealed class ExtinguisherSprayInteraction : IOpenSpaceInteraction
    {
        private readonly FireExtinguisher _extinguisher;

        public ExtinguisherSprayInteraction(FireExtinguisher extinguisher)
        {
            _extinguisher = extinguisher;
        }

        /// <summary>Over machine panels (50–99): an open safety means spraying.</summary>
        public int Priority => 95;

        public string GetName(InteractionEvent interactionEvent) => "Spray";

        public string GetGenericName() => "SprayExtinguisher";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Transfer;

        public bool CanInteract(InteractionEvent interactionEvent) => _extinguisher != null && _extinguisher.SafetyOff;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Entity user = interactionEvent.Source.GetComponentInParent<Entity>();
            if (user != null)
                _extinguisher.ServerSpray(user, interactionEvent.HasPoint ? interactionEvent.Point : user.transform.position);

            return false;
        }
    }
}
