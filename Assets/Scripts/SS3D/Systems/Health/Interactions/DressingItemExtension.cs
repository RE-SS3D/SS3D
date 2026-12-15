using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Health.Interactions
{
    /// <summary>
    /// Offers <see cref="DressingInteraction"/> from a held patch, for the damage <see cref="Heals"/> names: set on each patch
    /// prefab (the burn patch and the brute patch). A MonoBehaviour, so adding one to a prefab doesn't change its network
    /// object's behaviours.
    /// </summary>
    public sealed class DressingItemExtension : MonoBehaviour, IInteractionSourceExtension, IZoneTargetedTreatment
    {
        private static readonly DressingInteraction BurnInteraction = new(DressingKind.Burn);
        private static readonly DressingInteraction BruteInteraction = new(DressingKind.Brute);

        [SerializeField]
        [Tooltip("The damage this patch heals on the targeted zone.")]
        private DressingKind _heals = DressingKind.Burn;

        /// <summary>The damage this patch heals.</summary>
        public DressingKind Heals => _heals;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            DressingInteraction interaction = _heals == DressingKind.Brute ? BruteInteraction : BurnInteraction;
            foreach (IInteractionTarget target in targets)
            {
                if (interaction.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, interaction));
                }
            }
        }
    }
}
