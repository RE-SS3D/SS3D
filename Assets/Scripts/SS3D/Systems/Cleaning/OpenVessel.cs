using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A container open enough to fill at a tap and tip out: a mug, an opened can or a bucket, not a sealed can, a gas tank or
    /// a mop.
    /// </summary>
    internal static class OpenVessel
    {
        public static bool TryGet(GameObject vessel, out SubstanceContainer container)
        {
            container = null;
            return vessel != null && vessel.TryGetComponent(out PourOutExtension _) && vessel.TryGetComponent(out container)
                   && !container.Locked && container.IsOpen;
        }

        /// <summary>The one in the hand that does <paramref name="interactionEvent"/>.</summary>
        public static bool TryGetHeld(InteractionEvent interactionEvent, out SubstanceContainer container)
        {
            container = null;
            return interactionEvent.Source is IGameObjectProvider held && TryGet(held.GameObject, out container);
        }
    }
}
