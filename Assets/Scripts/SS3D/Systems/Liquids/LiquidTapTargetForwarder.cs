using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Placed on a child <c>Selectable</c> mesh (such as a tank's <c>Body</c>) when the parent <c>NetworkObject</c>
    /// root owns <see cref="LeakableLiquidContainer"/>. Ensures client hover/clicks on the child mesh discover the
    /// wrench tap interaction, the tank's vessel verbs and examine lines, while server <c>CmdRunInteraction</c> revalidation finds the same
    /// <see cref="LeakableLiquidContainer"/> directly on the <c>NetworkObject</c> root.
    /// </summary>
    public sealed class LiquidTapTargetForwarder : MonoBehaviour, IInteractionTarget, IExamineContentProvider
    {
        private LeakableLiquidContainer _parent;

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            LeakableLiquidContainer tank = ResolveParent();
            IInteraction[] tap = tank != null ? tank.CreateTargetInteractions(interactionEvent) : Array.Empty<IInteraction>();

            // The tank's own vessel verbs (fill a mug from it), which its root offers the server.
            SubstanceContainer vessel = tank != null ? tank.GetComponent<SubstanceContainer>() : null;
            IInteraction[] hand = vessel != null ? vessel.CreateTargetInteractions(interactionEvent) : Array.Empty<IInteraction>();
            if (hand.Length == 0)
            {
                return tap;
            }

            var all = new IInteraction[tap.Length + hand.Length];
            tap.CopyTo(all, 0);
            hand.CopyTo(all, tap.Length);
            return all;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            LeakableLiquidContainer tank = ResolveParent();
            if (tank != null)
                tank.AppendSections(examinable, sections);
        }

        private LeakableLiquidContainer ResolveParent()
        {
            if (_parent == null && transform.parent != null)
                _parent = transform.parent.GetComponentInParent<LeakableLiquidContainer>();
            return _parent;
        }
    }
}
