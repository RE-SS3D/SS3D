using System.Collections.Generic;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>
    /// A pill (/tg/'s <c>applicator/pill.dm</c>; chemistry §9): a dose in a <see cref="SubstanceContainer"/> no liquid pours in or
    /// out of. Used in hand, or on yourself, it is swallowed at once; on someone else it takes
    /// <see cref="SwallowPillInteraction.OtherSeconds"/>; on an open vessel with liquid in it, it dissolves. Whichever, it's gone.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class Pill : InteractionTargetBehaviour, IInteractionSourceExtension
    {
        private SubstanceContainer _dose;

        public SubstanceContainer Dose => _dose != null ? _dose : _dose = GetComponent<SubstanceContainer>();

        /// <summary>The use key on the pill in your hand: swallow it.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            interactionEvent.TryGetHeldTarget(out Pill _)
                ? new IInteraction[] { new SwallowPillInteraction(0f) }
                : System.Array.Empty<IInteraction>();

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent onTarget = context.WithTarget(target);
                IInteraction use = SwallowPillInteraction.TryGetBody(onTarget, out _, out bool self)
                    ? new SwallowPillInteraction(self ? 0f : SwallowPillInteraction.OtherSeconds)
                    : new DissolvePillInteraction();
                if (use.CanInteract(onTarget))
                {
                    interactions.Add(new InteractionEntry(target, use));
                }
            }
        }
    }
}
