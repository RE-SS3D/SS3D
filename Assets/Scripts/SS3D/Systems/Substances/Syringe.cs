using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Marks a vessel as a syringe (/tg/'s <c>syringes.dm</c>) and offers its Inject on a body: instant into yourself, after
    /// <see cref="InjectInteraction.OtherSeconds"/> into someone else. Into a vessel it injects through Pour into, named for
    /// it; an empty one draws up with a plain click, as a <see cref="Dropper"/> does, and Draw is in its menu to top it up.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class Syringe : MonoBehaviour, IInteractionSourceExtension
    {
        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent onTarget = context.WithTarget(target);
                if (!InjectInteraction.TryGetBody(onTarget, out _, out bool self))
                {
                    continue;
                }

                InjectInteraction inject = new(self ? 0f : InjectInteraction.OtherSeconds);
                if (inject.CanInteract(onTarget))
                {
                    interactions.Add(new InteractionEntry(target, inject));
                }
            }
        }
    }
}
