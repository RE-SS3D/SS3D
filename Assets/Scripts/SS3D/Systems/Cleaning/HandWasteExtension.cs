using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Offers Pee and Poop aimed at the open container under the cursor, or else at the floor (<see cref="WasteAim"/>), held
    /// item or not. Only the menu M opens shows them (<see cref="IMetabolismInteraction"/>). On <c>HumanHandLeft</c> and
    /// <c>HumanHandRight</c> (<c>BodyWastePrefabSetup</c>).
    /// </summary>
    public sealed class HandWasteExtension : MonoBehaviour, IBodySourceExtension
    {
        private BodyWaste _body;
        private PeeInteraction _pee;
        private PoopInteraction _poop;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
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
