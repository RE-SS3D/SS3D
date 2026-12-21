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
    /// Help-intent, zone-targeted dressing that heals one kind of damage on one zone, on yourself or anyone else, and is used
    /// up: the burn patch heals burn, the brute patch brute (/tg/ <c>/obj/item/stack/medical/bruise_pack</c>; catalog C17).
    /// The patch's <see cref="DressingItemExtension"/> says which; a new kind of dressing is a value of
    /// <see cref="DressingKind"/> and a case in each switch here, not a copy of this class.
    /// </summary>
    public sealed class DressingInteraction : IInteraction, IInteractionTierProvider, ITargetedInteraction, IIntentRestrictedInteraction
    {
        private readonly DressingKind _kind;

        public DressingInteraction(DressingKind kind)
        {
            _kind = kind;
        }

        public IntentType AllowedIntent => IntentType.Help;

        /// <summary>The menu name for <paramref name="kind"/>; the burn patch keeps the name it had.</summary>
        public static string NameOf(DressingKind kind) => kind switch
        {
            DressingKind.Brute => "Apply brute patch",
            _ => "Apply burn dressing",
        };

        /// <summary>How much of its damage <paramref name="kind"/> heals on the zone, at once.</summary>
        public static float HealOf(DressingKind kind) => kind switch
        {
            DressingKind.Brute => HealthConstants.BrutePatchHealAmount,
            _ => HealthConstants.BurnDressingHealAmount,
        };

        /// <summary>The damage on <paramref name="zone"/> that <paramref name="kind"/> heals.</summary>
        public static float DamageOn(DressingKind kind, ZoneDamageState zone) => kind switch
        {
            DressingKind.Brute => zone.Brute,
            _ => zone.Burn,
        };

        /// <summary>The worst zone's damage of the kind <paramref name="kind"/> heals: none anywhere, nothing to offer.</summary>
        public static float WorstOn(DressingKind kind, HealthSnapshot snapshot) => kind switch
        {
            DressingKind.Brute => snapshot.WorstZoneBrute,
            _ => snapshot.WorstZoneBurn,
        };

        public string GetName(InteractionEvent interactionEvent) => NameOf(_kind);

        public InteractionId Id => InteractionId.Of(GetType(), NameOf(_kind));

        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Targeted;

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Examine);
        }

        public bool CanTarget(InteractionEvent originEvent, InteractionEvent targetEvent)
        {
            InteractionEvent combined = targetEvent.WithSource(originEvent.Source);
            return CanInteract(combined) && TryResolveDamagedZone(combined, out _, out _);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (!TryGetDressing(interactionEvent.Source, out _))
            {
                return false;
            }

            HumanHealthController health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            if (health == null || WorstOn(_kind, health.Snapshot) <= 0f)
            {
                return false;
            }

            return InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Checked again here: the zone may have healed since the menu offered it, and an unhurt zone doesn't spend the patch.
            if (!TryResolveDamagedZone(interactionEvent, out HumanHealthController health, out BodyZone zone))
            {
                return false;
            }

            float heal = HealOf(_kind);
            health.ApplyTreatment(zone, bruteHeal: _kind == DressingKind.Brute ? heal : 0f, burnHeal: _kind == DressingKind.Burn ? heal : 0f);

            if (TryGetDressing(interactionEvent.Source, out Item item))
            {
                MedicalInteractionUtility.ConsumeTreatmentItem(item);
            }

            return false;
        }

        private bool TryResolveDamagedZone(InteractionEvent interactionEvent, out HumanHealthController health, out BodyZone zone)
        {
            zone = default;
            health = MedicalInteractionUtility.ResolveHealth(interactionEvent);
            return health != null
                && MedicalInteractionUtility.TryResolveZone(interactionEvent, health, out zone)
                && DamageOn(_kind, health.DebugDetail.GetZone(zone)) > 0f;
        }

        /// <summary>The source is a dressing of this kind: a brute patch doesn't offer the burn heal.</summary>
        private bool TryGetDressing(IInteractionSource source, out Item item)
        {
            return MedicalInteractionUtility.TryGetTreatmentItem<DressingItemExtension>(source, out item)
                && item.GetComponent<DressingItemExtension>().Heals == _kind;
        }
    }
}
