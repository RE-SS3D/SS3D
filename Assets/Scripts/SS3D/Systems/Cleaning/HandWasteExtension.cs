using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// While its player holds M (<see cref="BodyWaste.IsAiming"/>), offers an empty hand Pee and Poop aimed at the open
    /// container clicked, or else at the floor (<see cref="WasteAim"/>). On <c>HumanHandLeft</c> and <c>HumanHandRight</c>
    /// (<c>BodyWastePrefabSetup</c>).
    /// </summary>
    public sealed class HandWasteExtension : MonoBehaviour, IInteractionSourceExtension
    {
        private BodyWaste _body;
        private PeeInteraction _pee;
        private PoopInteraction _poop;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            if (!TryGetComponent(out Hand hand) || !hand.IsEmpty())
            {
                return;
            }

            if (_body == null)
            {
                _body = GetComponentInParent<BodyWaste>();
                if (_body == null)
                {
                    return;
                }

                _pee = new PeeInteraction(_body);
                _poop = new PoopInteraction(_body);
            }

            if (!_body.IsAiming)
            {
                return;
            }

            // Into the container clicked on; with none, aimed at the floor, which is no interaction target.
            foreach (IInteractionTarget target in targets)
            {
                if (target is IGameObjectProvider provider && OpenVessel.TryGet(provider.GameObject, out SubstanceContainer _))
                {
                    interactions.Add(new InteractionEntry(target, _pee));
                    interactions.Add(new InteractionEntry(target, _poop));
                    return;
                }
            }

            interactions.Add(InteractionEntry.SourceOnly(_pee));
            interactions.Add(InteractionEntry.SourceOnly(_poop));
        }
    }
}
