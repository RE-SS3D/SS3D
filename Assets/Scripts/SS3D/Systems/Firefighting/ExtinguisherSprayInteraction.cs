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

        private readonly bool _last;

        /// <param name="extinguisher">What sprays.</param>
        /// <param name="last">Anything else a click does there comes first (a water tank, the cabinet).</param>
        public ExtinguisherSprayInteraction(FireExtinguisher extinguisher, bool last = false)
        {
            _extinguisher = extinguisher;
            _last = last;
        }

        /// <summary>Over machine panels (50–99): an open safety means spraying. Aimed, over everything.</summary>
        public int Priority => _extinguisher.Aimed ? 1000 : _last ? 1 : 95;

        public string GetName(InteractionEvent interactionEvent) => "Spray";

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
