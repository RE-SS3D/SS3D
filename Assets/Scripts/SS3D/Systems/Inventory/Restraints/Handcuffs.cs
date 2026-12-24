using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>A pair of handcuffs: used on someone, it goes on their wrists (<see cref="CuffInteraction"/>).</summary>
    [DisallowMultipleComponent]
    public sealed class Handcuffs : MonoBehaviour, IInteractionSourceExtension
    {
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                // Only once per body: its other components are targets too.
                if (target is not BodyRestraint)
                {
                    continue;
                }

                CuffInteraction cuff = new();
                if (cuff.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, cuff));
                }
            }
        }
    }
}
