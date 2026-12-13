using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Screens;
using SS3D.Systems.Stamina;
using UnityEngine;

namespace SS3D.UI.MainHud
{
    /// <summary>
    /// What the zone reticle says about the selected hand: whether it is ready to strike or fire, how wide the aimed gun's shot
    /// spreads, and whether the zone under the cursor is in reach. Reads only (<see cref="ICombatReadout"/>); kept out of
    /// <see cref="MainHudSubSystem"/>, which is over its class-size cap.
    /// </summary>
    internal static class ReticleReadout
    {
        /// <summary>A gun is aimed (the right button held): the reticle reads the gun; lowered, Harm swings it and the reticle reads the swing.</summary>
        public static bool AimingGun => InteractionController.Local != null && InteractionController.Local.IsAimingGun;

        /// <summary>How far the aimed gun, else the selected hand's swing, is through its recovery (1 and not recharging when there is none).</summary>
        public static void GetRecovery(Hands hands, out float readyProgress01, out bool recharging)
        {
            readyProgress01 = 1f;
            recharging = false;

            // Read-only (ICombatReadout): the weapon completes its own reloads; the HUD must not (tech-debt P2.1).
            if (AimingGun && TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out _, out RangedWeaponItemExtension ranged))
            {
                ICombatReadout readout = ranged;
                recharging = readout.IsBusy;
                readyProgress01 = readout.ReadyProgress01;
                return;
            }

            Hand hand = hands != null ? hands.SelectedHand : null;
            if (hand == null || !hand.TryGetComponent(out MeleeRecoveryTracker tracker))
            {
                return;
            }

            recharging = tracker.IsRecovering;
            readyProgress01 = tracker.ReadyProgress01;
        }

        /// <summary>The aimed gun's spread now, 0 to 1 of a readable cone; 0 with none aimed.</summary>
        public static float Bloom01(GameObject player, Hands hands, StaminaController stamina)
        {
            if (!AimingGun || !TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out _, out RangedWeaponItemExtension ranged))
            {
                return 0f;
            }

            float horizontalSpeed = 0f;
            if (player != null && player.TryGetComponent(out CharacterController character))
            {
                Vector3 v = character.velocity;
                v.y = 0f;
                horizontalSpeed = v.magnitude;
            }

            float maxRange = Mathf.Max(1f, ranged.Profile.MaxRangeMeters);
            float aimDistance = EstimateAimDistance(maxRange);
            float exertionPenalty = stamina != null ? stamina.ExertionPenalty : 0f;
            float spread = ((ICombatReadout)ranged).CurrentSpreadDegrees(horizontalSpeed, aimDistance, exertionPenalty);
            if (player != null && player.TryGetComponent(out HumanHealthController health))
            {
                spread *= DownedFireRules.SpreadMultiplier(health.Snapshot);
            }

            // Map current cone into 0–1 using a readable reference (~still + light move at mid range).
            float bloomRef = Mathf.Max(
                2.5f,
                ranged.Profile.BaseSpreadDegrees
                + (ranged.Profile.MovementBloomPerSpeed * 2f)
                + (ranged.Profile.FalloffExtraSpreadDegrees * 0.5f));
            return Mathf.Clamp01(spread / bloomRef);
        }

        /// <summary>Whether the selected hand's swing reaches the hovered zone; with a gun aimed, any zone under the reticle counts.</summary>
        public static bool IsZoneInRange(Hands hands, Collider zoneCollider)
        {
            Hand hand = hands != null ? hands.SelectedHand : null;
            if (hand == null)
            {
                return false;
            }

            if (AimingGun && TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out _, out _))
            {
                // Ranged: any resolved zone under the reticle is "in range" for the chip.
                return zoneCollider != null;
            }

            return ZoneTargetResolver.IsMeleeZoneReachInRange(
                hand.ReachOrigin,
                hand.GetInteractionRange(),
                zoneCollider);
        }

        private static float EstimateAimDistance(float maxRange)
        {
            if (!SubSystems.TryGet(out CameraSubSystem cameras)
                || cameras.PlayerCamera == null
                || !cameras.PlayerCamera.TryGetComponent(out Camera camera))
            {
                return maxRange * 0.35f;
            }

            Vector2 screenPosition = InputInterface.GetPointerScreenPosition();
            Ray ray = camera.ScreenPointToRay(screenPosition);
            if (Physics.Raycast(ray, out RaycastHit hit, maxRange, StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Collide))
            {
                return hit.distance;
            }

            return maxRange * 0.35f;
        }
    }
}
