using SS3D.Interactions;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>A window's glass, which an empty hand can knock on (construction.md §7). The tile it breaks into has none.</summary>
    public sealed class KnockableGlass : InteractionTargetBehaviour, IUseTarget
    {
        /// <summary>The knuckles go to the spot clicked, so each click has its own.</summary>
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new KnockOnGlassInteraction(interactionEvent.HasPoint ? interactionEvent.Point : null) };
    }
}
