using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health.Interactions
{
    /// <summary>
    /// Help-intent splint that stabilizes a disabled limb and restores partial function. Offered only on such a limb: the
    /// item carrying it is also the brute patch, which would otherwise be spent splinting a hurt chest and heal nothing.
    /// </summary>
    public sealed class SplintInteraction : IInteraction, IInteractionTierProvider, ITargetedInteraction, IIntentRestrictedInteraction
    {
        public IntentType AllowedIntent => IntentType.Help;

        public string GetName(InteractionEvent interactionEvent) => "Apply splint";

        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Targeted;

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Examine);
        }

        public bool CanTarget(InteractionEvent originEvent, InteractionEvent targetEvent) =>
            CanInteract(targetEvent.WithSource(originEvent.Source));

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (!MedicalInteractionUtility.TryGetTreatmentItem<SplintItemExtension>(interactionEvent.Source, out _))
            {
                return false;
            }

            return TryResolveBrokenLimb(interactionEvent, out _, out _) && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!TryResolveBrokenLimb(interactionEvent, out HumanHealthController health, out BodyZone zone))
            {
                return false;
            }

            health.ApplyTreatment(zone, applySplint: true);

            if (MedicalInteractionUtility.TryGetTreatmentItem<SplintItemExtension>(interactionEvent.Source, out Item item))
            {
                MedicalInteractionUtility.ConsumeTreatmentItem(item);
            }

            return false;
        }

        private static bool TryResolveBrokenLimb(InteractionEvent interactionEvent, out HumanHealthController health,
            out BodyZone zone)
        {
            zone = default;
            health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            if (health == null || !MedicalInteractionUtility.TryResolveZone(interactionEvent, health, out zone)
                || !OrganSimulation.IsLimbZone(zone))
            {
                return false;
            }

            ZoneDamageState state = health.DebugDetail.GetZone(zone);
            return state.IsDisabled && !state.IsSplinted;
        }
    }
}
