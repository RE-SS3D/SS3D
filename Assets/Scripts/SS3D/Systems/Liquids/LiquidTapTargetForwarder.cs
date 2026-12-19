using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Placed on a child <c>Selectable</c> mesh (such as a tank's <c>Body</c>) when the parent <c>NetworkObject</c>
    /// root owns <see cref="LeakableLiquidContainer"/>. Ensures client hover/clicks on the child mesh discover the
    /// wrench tap interaction and examine lines, while server <c>CmdRunInteraction</c> revalidation finds the same
    /// <see cref="LeakableLiquidContainer"/> directly on the <c>NetworkObject</c> root. The tank's vessel verbs come from
    /// its own <see cref="SS3D.Systems.Substances.SubstanceContainer"/> here and from the root on the server.
    /// </summary>
    public sealed class LiquidTapTargetForwarder : MonoBehaviour, IInteractionTarget, IExamineContentProvider
    {
        private LeakableLiquidContainer _parent;

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            LeakableLiquidContainer tank = ResolveParent();
            return tank != null ? tank.TapInteractions() : Array.Empty<IInteraction>();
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
