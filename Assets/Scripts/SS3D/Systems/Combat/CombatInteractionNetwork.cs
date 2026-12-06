using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using FishNet.Connection;
using FishNet.Object;
using System;
using System.Collections;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Logging;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Electricity;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Stamina;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// NetworkActor sibling on Human: melee/ranged Harm-primary RPCs and aim sync.
    /// Intent and delayed-interaction tracking stay on <see cref="InteractionController"/>.
    /// </summary>
    [RequireComponent(typeof(InteractionController))]
    public sealed partial class CombatInteractionNetwork : NetworkActor, IClientTriggerGate
    {
        [SerializeField] private InteractionController _interactionController;

        private Vector3 _meleeAimPoint;
        private bool _hasMeleeAimRay;

        /// <summary>Server-scheduled Harm primary connect (bypasses DelayedInteraction.Update).</summary>
        private float _pendingMeleeConnectAt = -1f;
        private Hand _pendingMeleeHand;
        private MeleeWeaponProfile _pendingMeleeProfile;
        private int _meleeSwingSerial;

        protected override void OnAwake()
        {
            base.OnAwake();

            if (_interactionController == null)
            {
                _interactionController = GetComponent<InteractionController>();
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            // Owner-only Update() never runs on a dedicated server — schedule melee connect here.
            AddHandle(UpdateEvent.AddListener(HandleServerMeleeConnectUpdate));
            AddHandle(UpdateEvent.AddListener(HandleServerThrowUpdate));
        }

        private RangedWeaponItemExtension _continuousWeapon;

        private void Update()
        {
            if (!IsOwner)
            {
                return;
            }

            TrySyncMeleeAimDuringSwing();
            TickThrowMode();
        }

        /// <summary>
        /// Starts windup/swing/recovery for Harm primary regardless of hover target.
        /// Damage (if any) is applied at connect from synced aim.
        /// </summary>
        [Client]
        public bool TryRunMeleeSwingPrimary()
        {
            if (!TryCreateMeleeHitInteraction(out MeleeHitInteraction hit, out Hand hand))
            {
                return false;
            }

            if (!hit.CanStartSwing(hand))
            {
                return false;
            }

            // Optimistic busy lock is for pure clients (Cmd latency). On host/listen-server the same
            // Hand tracker is shared: locking before Cmd makes server CanStartSwing fail immediately
            // (cooldown UI, no connect / hitmarker). ServerBeginSwing + recovery TargetRpc lock instead.
            if (!IsServerInitialized)
            {
                BeginLocalSwingCycle(hand, hit.Profile);
            }

            // The action RPC goes first so the server has accepted it when the telegraph's CmdFireTrigger arrives
            // (ClientTriggerRules); both play in this frame locally.
            TrySyncMeleeAimToServer();
            CmdRunMeleeSwing();
            TryPlayMeleeSwingTelegraph(hit, hand);
            return true;
        }

        /// <summary>
        /// Harm primary fire when the selected hand holds a <see cref="RangedWeaponItemExtension"/>.
        /// Instant hitscan — no windup; reload/cooldown pace the gun.
        /// </summary>
        [Client]
        public bool TryRunRangedFirePrimary()
        {
            if (!TryGetHeldRangedWeapon(out Hand hand, out RangedWeaponItemExtension weapon))
            {
                return false;
            }

            _continuousWeapon = weapon.Profile.VisualStyle == RangedVisualStyle.Flame ? weapon : null;
            weapon.ServerCompleteReloadIfDue();

            // Empty mag → server dry-fire (+ reload if possible); do not fall through to melee.
            if (weapon.RoundsRemaining <= 0)
            {
                bool startingReload = weapon.CanStartReload();
                if (!IsServerInitialized && startingReload)
                {
                    weapon.BeginLocalReload(weapon.Profile.ReloadSeconds);
                }

                TrySyncMeleeAimToServer();
                CmdRunRangedFire();
                if (startingReload)
                {
                    TryPlayRangedReloadTelegraph();
                }

                return true;
            }

            if (!weapon.CanStartFire())
            {
                return true;
            }

            if (!IsServerInitialized)
            {
                weapon.BeginLocalFireCooldown();
            }

            TrySyncMeleeAimToServer();
            CmdRunRangedFire();
            if (weapon.Profile.VisualStyle != RangedVisualStyle.Flame) TryPlayRangedFireTelegraph();
            return true;
        }

        /// <summary>Called by the arbitrated primary-input owner. Release/UI/intent/item changes end the hold.</summary>
        [Client]
        public void ContinueRangedFirePrimary(bool primaryHeld)
        {
            if (!primaryHeld || _continuousWeapon == null
                || !TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon)
                || weapon != _continuousWeapon || weapon.IsReloading || weapon.RoundsRemaining <= 0)
            {
                _continuousWeapon = null;
                return;
            }
            if (weapon.CanStartFire()) TryRunRangedFirePrimary();
        }

        [Client]
        public bool TryRunRangedReloadPrimary()
        {
            if (!TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon))
            {
                return false;
            }

            if (!weapon.CanStartReload())
            {
                return false;
            }

            if (!IsServerInitialized)
            {
                weapon.BeginLocalReload(weapon.Profile.ReloadSeconds);
            }

            CmdRunRangedReload();
            TryPlayRangedReloadTelegraph();
            return true;
        }

        [ServerOrClient]
        private bool TryGetHeldRangedWeapon(out Hand hand, out RangedWeaponItemExtension weapon)
        {
            Hands hands = GetComponent<Hands>();
            return TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out hand, out weapon)
                && hand.CanUseHand;
        }

        /// <summary>The gun a shot came from: the wielded one, or (<paramref name="offHand"/>) the second gun of a dual wield.</summary>
        [ServerOrClient]
        private bool TryGetFiringWeapon(bool offHand, out RangedWeaponItemExtension weapon)
        {
            if (!offHand)
            {
                return TryGetHeldRangedWeapon(out _, out weapon);
            }

            return DualWieldRules.TryGet(GetComponent<Hands>(), out _, out _, out _, out weapon);
        }

        [ServerRpc]
        private void CmdRunRangedFire()
        {
            if (_interactionController.CurrentIntent != IntentType.Harm)
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            if (!TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon))
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            HealthSnapshot shooterHealth = TryGetComponent(out HumanHealthController shooter) ? shooter.Snapshot : HealthSnapshot.Default;
            if (!DownedFireRules.MayFire(shooterHealth, weapon.Profile.RequiresBothHands))
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            weapon.ServerCompleteReloadIfDue();

            if (weapon.RoundsRemaining <= 0)
            {
                PlayGunEmptySound(weapon);
                if (weapon.ServerTryBeginReload())
                {
                    ServerNotifyRangedReloadStarted(weapon);
                }

                return;
            }

            if (!weapon.CanStartFire() || !weapon.ServerTryConsumeRound())
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            StaminaController stamina = GetComponent<StaminaController>();
            if (weapon.Profile.StaminaCost > 0f)
            {
                stamina?.ServerDepleteStamina(weapon.Profile.StaminaCost);
            }

            if (!TryGetMeleeAimRay(out Ray aimRay))
            {
                Entity entity = GetComponent<Entity>();
                Vector3 direction = entity != null ? entity.transform.forward : transform.forward;
                aimRay = new Ray(ServerEyePosition(), direction);
            }

            // Aiming two guns: the second fires right after this one (a flamethrower is never one of the two).
            RangedWeaponItemExtension offGun = null;
            bool dual = weapon.Profile.VisualStyle != RangedVisualStyle.Flame
                && DualWieldRules.TryGet(GetComponent<Hands>(), out _, out RangedWeaponItemExtension wielded, out Hand offHand, out offGun)
                && wielded == weapon && offHand.CanUseHand;
            ServerResolveRangedShot(weapon, aimRay, shooterHealth, stamina, dual ? DualWieldSpreadDegrees : 0f, false);
            if (dual)
            {
                StartCoroutine(ServerFireOffHandGun(offGun, aimRay));
            }
        }

        /// <summary>
        /// Server: the second gun of a dual wield fires right after the first, at the same aim, with the same checks the first one
        /// passed (still Harm, the gun still in that hand, not downed with a heavy gun, a round in it). A gun that is empty clicks and
        /// starts its reload; nothing is rejected to the owner, the first shot already went.
        /// </summary>
        private IEnumerator ServerFireOffHandGun(RangedWeaponItemExtension gun, Ray aimRay)
        {
            yield return new WaitForSeconds(DualWieldFollowSeconds);
            if (this == null || !IsServerInitialized || _interactionController.CurrentIntent != IntentType.Harm
                || !DualWieldRules.TryGet(GetComponent<Hands>(), out _, out _, out Hand offHand, out RangedWeaponItemExtension current)
                || current != gun || !offHand.CanUseHand)
            {
                yield break;
            }

            HealthSnapshot shooterHealth = TryGetComponent(out HumanHealthController shooter) ? shooter.Snapshot : HealthSnapshot.Default;
            if (!DownedFireRules.MayFire(shooterHealth, gun.Profile.RequiresBothHands))
            {
                yield break;
            }

            gun.ServerCompleteReloadIfDue();
            if (gun.RoundsRemaining <= 0)
            {
                PlayGunEmptySound(gun);
                gun.ServerTryBeginReload();
                yield break;
            }

            if (!gun.CanStartFire() || !gun.ServerTryConsumeRound())
            {
                yield break;
            }

            StaminaController stamina = GetComponent<StaminaController>();
            if (gun.Profile.StaminaCost > 0f && stamina != null)
            {
                stamina.ServerDepleteStamina(gun.Profile.StaminaCost);
            }

            ServerResolveRangedShot(gun, aimRay, shooterHealth, stamina, DualWieldSpreadDegrees, true);
        }

        /// <summary>A second gun fires this long after the first, so the two shots are two sounds.</summary>
        private const float DualWieldFollowSeconds = 0.08f;

        /// <summary>
        /// What aiming two guns costs each shot, in degrees of spread on top of the gun's own (placeholder: the design says the cost
        /// of one-handed fire is open; /tg/station gives each gun of an akimbo pair a large flat spread).
        /// </summary>
        private const float DualWieldSpreadDegrees = 3f;

        /// <summary>
        /// Server: what a round that left <paramref name="weapon"/> does (the round is spent and the stamina paid by the caller): the
        /// sound, the hitscan within the spread (plus <paramref name="extraSpreadDegrees"/>, the cost of a second gun), the damage or
        /// the structural hit, and the notices. <paramref name="offHand"/>: the second gun of a dual wield, which does not use up the
        /// aim point the first took.
        /// </summary>
        [Server]
        private void ServerResolveRangedShot(RangedWeaponItemExtension weapon, Ray aimRay, HealthSnapshot shooterHealth,
            StaminaController stamina, float extraSpreadDegrees, bool offHand)
        {
            weapon.GetMuzzleWorldPose(out Vector3 firePosition, out _);
            if (weapon.Profile.VisualStyle == RangedVisualStyle.Flame)
            {
                ServerFireNapalm(weapon, aimRay, firePosition);
                return;
            }
            PlayGunfireSound(firePosition, weapon.Profile);

            float maxRange = Mathf.Max(1f, weapon.Profile.MaxRangeMeters);
            float aimDistance = maxRange;
            if (Physics.Raycast(aimRay, out RaycastHit aimHit, maxRange, StationBounds.WithoutCeiling(~0), QueryTriggerInteraction.Ignore))
            {
                aimDistance = aimHit.distance;
            }

            float horizontalSpeed = GetHorizontalMoveSpeed();
            float exertionPenalty = stamina != null ? stamina.ExertionPenalty : 0f;
            float spread = (weapon.CurrentSpreadDegrees(horizontalSpeed, aimDistance, exertionPenalty)
                * DownedFireRules.SpreadMultiplier(shooterHealth)) + extraSpreadDegrees;
            var rng = new System.Random(unchecked(Environment.TickCount ^ GetInstanceID() ^ weapon.RoundsRemaining));

            HumanHealthController selfHealth = GetComponentInChildren<HumanHealthController>();
            bool resolved = RangedHitscanResolver.TryResolveShot(
                aimRay,
                weapon.Profile,
                spread,
                rng,
                selfHealth,
                out HumanHealthController health,
                out BodyZone zone,
                out TileCoord structuralCoord,
                out bool hitLiving,
                out bool hitStructural,
                out Vector3 impactPoint,
                out Vector3 impactNormal,
                out bool hasImpact,
                out Vector3 shotDirection);

            // The aim ray starts at the camera; tests along the shot start level with the muzzle so nothing
            // behind the shooter is hit. Wall mounts sit inside their wall's full-tile collider, so a wall hit
            // still reaches a mounted bulb or machine.
            float stop = hasImpact ? Vector3.Distance(aimRay.origin, impactPoint) : maxRange;
            if (hitStructural)
            {
                stop += LightFixtureBulb.WallInset;
            }

            float start = Mathf.Clamp(Vector3.Dot(firePosition - aimRay.origin, shotDirection), 0f, stop);
            Ray shot = new(aimRay.origin + shotDirection * start, shotDirection);
            float structuralForce = weapon.Profile.ResolveStructuralForce();

            bool landed = false;
            if (resolved && hitLiving && health != null)
            {
                health.ServerNoteHitFrom(firePosition);
                HealthVocalAudio.NoteHitSoundPlayed(health); // The shot's own hit sound, below, replaces the flesh hit.
                ServerApplyLivingHit(weapon.Profile, health, zone,
                    hasImpact ? ZoneTargetResolver.LateralSide(health, impactPoint) : HitSide.Center);
                PlaySurfaceHitSound(impactPoint, weapon.Profile.VisualStyle, true);
                landed = true;
            }
            else if (structuralForce > 0f
                && BreakableDeviceResolver.TryFind(shot, stop - start, out BreakableDevice device, out RaycastHit deviceHit))
            {
                // A machine on the wall (an APC) takes the round instead of the wall behind it.
                device.ServerApplyDamage(structuralForce, StructuralDamageSource.Ranged, deviceHit.point, deviceHit.normal,
                    weapon.Profile.StructuralKind);
                impactPoint = deviceHit.point;
                impactNormal = deviceHit.normal;
                hasImpact = true;
                landed = true;
                stop = start + deviceHit.distance;
            }
            else if (resolved && hitStructural)
            {
                if (structuralForce > 0f
                    && SubSystems.TryGet(out StructuralDamageSubSystem structural)
                    && structural.TryApplyStructuralDamage(structuralCoord, structuralForce, StructuralDamageSource.Ranged,
                        impactPoint, impactNormal, weapon.Profile.StructuralKind, impactDirection: shotDirection))
                {
                    landed = true;
                }
            }

            // The round goes through a bulb's glass, so it still lands where it was resolved to.
            if ((weapon.Profile.BruteDamage > 0f || weapon.Profile.BurnDamage > 0f)
                && LightFixtureBulb.TryFindStruck(shot, stop - start, out LightFixtureBulb bulb))
            {
                bulb.ServerBreak();
            }

            if (hasImpact && !hitLiving)
            {
                // A landed structural hit already plays its material's sound from the impact message.
                if (!landed)
                {
                    PlaySurfaceHitSound(impactPoint, weapon.Profile.VisualStyle);
                }

                if (weapon.Profile.VisualStyle == RangedVisualStyle.Ballistic)
                {
                    ObserversNotifyBulletHole(impactPoint, impactNormal);
                }
            }

            if (!offHand)
            {
                ClearMeleeAimPoint();
            }

            ServerNotifyRangedFireState(weapon, landed, hasImpact, impactPoint, shotDirection,
                hasImpact ? impactPoint : aimRay.origin + shotDirection * maxRange, impactNormal, offHand);
        }

        /// <summary>
        /// Server only: what a shot that lands on a living body does to it (damage, stamina, knockdown).
        /// A stun on a zone shielded by <see cref="ArmorProfile.BlocksStun"/> armor only drains part of the stamina.
        /// </summary>
        public static void ServerApplyLivingHit(
            RangedWeaponProfile profile,
            HumanHealthController health,
            BodyZone zone,
            HitSide side = HitSide.Center)
        {
            bool stunBlocked = profile.KnockdownSeconds > 0f && health.ServerZoneBlocksStun(zone);
            if (profile.BruteDamage > 0f || profile.BurnDamage > 0f)
            {
                health.ApplyDamage(zone, profile.ToDamagePacket(side));
            }
            if (profile.StaminaDamage > 0f)
            {
                StaminaController targetStamina = health.GetComponentInParent<StaminaController>();
                if (targetStamina != null)
                {
                    float drain = profile.StaminaDamage * (stunBlocked ? RangedWeaponProfile.StunBlockedStaminaFactor : 1f);
                    targetStamina.ServerDepleteStamina(Mathf.Min(drain, targetStamina.ServerCurrentStaminaAbsolute));
                }
            }
            if (profile.KnockdownSeconds > 0f && !stunBlocked)
            {
                Ragdoll targetRagdoll = health.GetComponentInParent<Ragdoll>();
                if (targetRagdoll != null)
                {
                    targetRagdoll.ServerKnockdownAtLeast(profile.KnockdownSeconds, health.NotedHitFrom);
                }
            }
        }

        /// <summary>Server: a client's combat one-shot plays for others only while its action is under way here.</summary>
        [Server]
        public bool ServerAcceptsClientTrigger(AnimationTriggerId trigger)
        {
            switch (trigger)
            {
                case AnimationTriggerId.AttackSwing:
                case AnimationTriggerId.AttackStab:
                    return _pendingMeleeHand != null;
                case AnimationTriggerId.Throw:
                    return HasPendingThrow;
                case AnimationTriggerId.FireRifle:
                    return TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension firing) && firing.IsOnCooldown;
                case AnimationTriggerId.Reload:
                    return TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension reloading) && reloading.IsReloading;
                default:
                    return false;
            }
        }

        [ServerRpc]
        private void CmdRunRangedReload()
        {
            if (!TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon))
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            if (!weapon.ServerTryBeginReload())
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            ServerNotifyRangedReloadStarted(weapon);
        }

        [Server]
        private void PlayGunfireSound(Vector3 position, RangedWeaponProfile profile)
        {
            string[] clips = profile.VisualStyle == RangedVisualStyle.Ballistic
                ? CombatAudioTrackIds.SoundsFor(profile.SoundSet).Fire
                : CombatAudioTrackIds.FireFor(profile.VisualStyle);
            string clipId = clips[UnityEngine.Random.Range(0, clips.Length)];
            if (profile.VisualStyle == RangedVisualStyle.Flame) return; // The jet owns one refreshed, occluded voice.
            float pitch = UnityEngine.Random.Range(0.95f, 1.05f);
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, clipId, position, null, false, 1f, pitch, 14f, 90f);
        }

        [Server]
        private void PlayGunEmptySound(RangedWeaponItemExtension weapon)
        {
            Vector3 position = transform.position;
            if (weapon != null)
            {
                weapon.GetMuzzleWorldPose(out position, out _);
            }

            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, weapon != null && weapon.Profile.VisualStyle != RangedVisualStyle.Ballistic
                    ? CombatAudioTrackIds.EnergyReady : CombatAudioTrackIds.GunEmpty, position, null, false, 1f, 1f, 8f, 40f);
        }

        [Server]
        private static void PlaySurfaceHitSound(Vector3 impactPoint, RangedVisualStyle style, bool living = false)
        {
            if (style == RangedVisualStyle.Flame) return;
            string[] clips = style == RangedVisualStyle.Ballistic
                ? living ? CombatAudioTrackIds.BulletFleshHit : CombatAudioTrackIds.SurfaceHit
                : living ? CombatAudioTrackIds.EnergyFleshHit : CombatAudioTrackIds.EnergyHit;
            string clipId = clips[UnityEngine.Random.Range(0, clips.Length)];
            float pitch = UnityEngine.Random.Range(0.92f, 1.08f);
            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, clipId, impactPoint, null, false, 0.95f, pitch, 6f, 50f);
        }

        [Server]
        public void ServerNotifyRangedReloadStarted(RangedWeaponItemExtension weapon)
        {
            if (Owner == null || weapon == null)
            {
                return;
            }

            SubSystems.GetOrNull<AudioSubSystem>()?.PlayAudioSource(
                AudioType.Sfx, weapon.Profile.VisualStyle == RangedVisualStyle.Ballistic
                    ? CombatAudioTrackIds.SoundsFor(weapon.Profile.SoundSet).MagazineOutFor(weapon.RoundsRemaining) : CombatAudioTrackIds.EnergyReady,
                transform.position, null, false, 1f, 1f, 8f, 40f);

            TargetNotifyRangedReload(
                Owner,
                weapon.Profile.ReloadSeconds,
                weapon.RoundsRemaining,
                weapon.RecoilStacks);
        }

        [Server]
        private void ServerNotifyRangedFireState(
            RangedWeaponItemExtension weapon,
            bool landed,
            bool hasImpact,
            Vector3 impactPoint,
            Vector3 shotDirection,
            Vector3 endpoint,
            Vector3 impactNormal,
            bool offHand = false)
        {
            if (Owner == null || weapon == null)
            {
                return;
            }

            weapon.GetMuzzleWorldPose(out Vector3 muzzlePosition, out Vector3 muzzleForward);
            ObserversNotifyMuzzleFlash(muzzlePosition, muzzleForward, weapon.Profile.VisualStyle,
                endpoint, hasImpact, impactNormal, offHand);

            TargetNotifyRangedFireState(
                Owner,
                weapon.Profile.FireCooldownSeconds,
                weapon.RoundsRemaining,
                weapon.RecoilStacks,
                landed,
                hasImpact,
                impactPoint,
                shotDirection,
                offHand);
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversNotifyMuzzleFlash(Vector3 fallbackPosition, Vector3 fallbackForward,
            RangedVisualStyle style, Vector3 endpoint, bool hasImpact, Vector3 impactNormal, bool offHand)
        {
            style = EnergyWeaponVfx.PreviewStyle ?? style;
            HumanoidIkController ik = GetComponentInChildren<HumanoidIkController>();
            if (ik != null && style != RangedVisualStyle.Flame && !offHand)
            {
                ik.PlayShotKick();
            }

            if (style != RangedVisualStyle.Ballistic)
            {
                Transform socket = TryGetFiringWeapon(offHand, out RangedWeaponItemExtension energyWeapon)
                    ? energyWeapon.Muzzle : null;
                if (style == RangedVisualStyle.Flame)
                    FlamethrowerVfx.Play(socket, fallbackPosition, endpoint, hasImpact, impactNormal);
                else EnergyWeaponVfx.Play(style, socket, fallbackPosition, endpoint, hasImpact, impactNormal);
                return;
            }
            if (TryGetFiringWeapon(offHand, out RangedWeaponItemExtension weapon))
            {
                Transform muzzle = weapon.Muzzle;
                if (muzzle != null)
                {
                    MuzzleFlashVfx.Play(muzzle);
                    return;
                }

                weapon.GetMuzzleWorldPose(out fallbackPosition, out fallbackForward);
            }

            MuzzleFlashVfx.Play(fallbackPosition, fallbackForward);
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversNotifyBulletHole(Vector3 impactPoint, Vector3 impactNormal)
        {
            if (EnergyWeaponVfx.PreviewStyle is null or RangedVisualStyle.Ballistic)
            {
                BulletHoleDecalSpawner.Spawn(impactPoint, impactNormal);
            }
        }

        [TargetRpc]
        private void TargetNotifyRangedFireState(
            NetworkConnection connection,
            float cooldownSeconds,
            int rounds,
            float recoilStacks,
            bool landed,
            bool hasImpact,
            Vector3 impactPoint,
            Vector3 shotDirection,
            bool offHand)
        {
            if (TryGetFiringWeapon(offHand, out RangedWeaponItemExtension weapon))
            {
                weapon.BeginLocalFireCooldown();
                weapon.ClientSetRounds(rounds);
                weapon.ClientSetRecoil(recoilStacks);
            }

            if (hasImpact)
            {
                RangedShotFeedback.NotifyLocalShotImpact(impactPoint, landed, shotDirection);
            }
            else if (landed)
            {
                MeleeConnectFeedback.NotifyLocalConnectHitLanded();
            }
        }

        [TargetRpc]
        private void TargetNotifyRangedReload(
            NetworkConnection connection,
            float reloadSeconds,
            int rounds,
            float recoilStacks)
        {
            if (TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon))
            {
                weapon.BeginLocalReload(reloadSeconds);
                weapon.ClientSetRounds(rounds);
                weapon.ClientSetRecoil(recoilStacks);
            }
        }

        [ServerOrClient]
        private float GetHorizontalMoveSpeed()
        {
            // The step's, on the server too: an owner's controller is off there between its steps (Phase 4, P4.2).
            return TryGetComponent(out HumanoidLivingController living) ? living.StepVelocity.magnitude : 0f;
        }

        [Client]
        private static void BeginLocalSwingCycle(Hand hand, MeleeWeaponProfile profile)
        {
            if (hand == null)
            {
                return;
            }

            if (!hand.TryGetComponent(out MeleeRecoveryTracker tracker))
            {
                tracker = hand.gameObject.AddComponent<MeleeRecoveryTracker>();
            }

            tracker.BeginSwingCycle(profile.WindupSeconds, profile.RecoverySeconds);
        }

        [ServerRpc]
        private void CmdRunMeleeSwing()
        {
            if (!TryCreateMeleeHitInteraction(out MeleeHitInteraction hit, out Hand hand))
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            IntentType intent = _interactionController.CurrentIntent;
            if (!InteractionPipeline.MatchesIntent(hit, intent))
            {
                Log.Warning(this, "Rejected melee swing — intent {intent} is not Harm-whitelisted",
                    Logs.Generic, intent);
                _interactionController.RejectInteractionForOwner();
                return;
            }

            if (!hit.CanStartSwing(hand))
            {
                _interactionController.RejectInteractionForOwner();
                return;
            }

            float effectiveWindupSeconds = hit.ServerBeginSwing(hand);
            ServerScheduleMeleeConnect(hand, hit.Profile, effectiveWindupSeconds);

            _meleeSwingSerial++;
            if (Owner.IsValid)
            {
                TargetExecuteMeleeSwing(Owner, _meleeSwingSerial);
            }
        }

        /// <summary>Owner only: start the client-side swing. Non-owners have nothing to run.</summary>
        [TargetRpc(RunLocally = true)]
        private void TargetExecuteMeleeSwing(NetworkConnection conn, int swingId)
        {
            if (!IsOwner)
            {
                return;
            }

            if (!TryCreateMeleeHitInteraction(out _, out Hand hand))
            {
                return;
            }

            _interactionController.SetClientActiveDelayed(hand, swingId);
            TrySyncMeleeAimToServer();
        }

        [Server]
        private void ServerScheduleMeleeConnect(Hand hand, MeleeWeaponProfile profile, float windupSeconds)
        {
            _pendingMeleeHand = hand;
            _pendingMeleeProfile = profile;
            _pendingMeleeConnectAt = Time.time + Mathf.Max(0.01f, windupSeconds);
        }

        [Server]
        public void ClearPendingMeleeConnect()
        {
            _pendingMeleeConnectAt = -1f;
            _pendingMeleeHand = null;
            _pendingMeleeProfile = default;
        }

        private void HandleServerMeleeConnectUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            if (!IsServerInitialized || _pendingMeleeConnectAt < 0f || Time.time < _pendingMeleeConnectAt)
            {
                return;
            }

            Hand hand = _pendingMeleeHand;
            MeleeWeaponProfile profile = _pendingMeleeProfile;
            ClearPendingMeleeConnect();

            if (_interactionController.CurrentIntent != IntentType.Harm)
            {
                ClearMeleeAimPoint();
                return;
            }

            if (hand == null || !hand.CanUseHand)
            {
                return;
            }

            var hit = new MeleeHitInteraction(profile);
            hit.ServerApplyConnect(hand, this);
        }

        [ServerOrClient]
        private bool TryCreateMeleeHitInteraction(out MeleeHitInteraction hit, out Hand hand)
        {
            hit = null;
            hand = null;

            IInteractionSource source = InteractionDiscovery.GetActiveInteractionSource(_interactionController);
            if (source == null)
            {
                return false;
            }

            hand = ResolveSwingHand(source);
            if (hand == null)
            {
                return false;
            }

            if (source is Item item)
            {
                item.Source = hand;
            }

            MeleeWeaponProfile profile = ResolveMeleeProfile(source);
            hit = new MeleeHitInteraction(profile);
            return true;
        }

        [ServerOrClient]
        private static Hand ResolveSwingHand(IInteractionSource source)
        {
            if (source == null)
            {
                return null;
            }

            if (source.GetRootSource() is Hand rootHand)
            {
                return rootHand;
            }

            return source.GetComponentInTree<Hand>();
        }

        [ServerOrClient]
        private static MeleeWeaponProfile ResolveMeleeProfile(IInteractionSource source)
        {
            if (source is Item item)
            {
                if (item.TryGetComponent(out MeleeWeaponItemExtension dedicated))
                {
                    return dedicated.Profile;
                }

                return MeleeWeaponProfile.Improvised;
            }

            return MeleeWeaponProfile.Fists;
        }

        private void TryPlayMeleeSwingTelegraph(IInteraction interaction, Hand hand)
        {
            if (interaction is not MeleeHitInteraction hit)
            {
                return;
            }

            if (!TryGetComponent(out HumanoidCombatController combat))
            {
                return;
            }

            // Same exertion scaling as ServerBeginSwing (ExertionPenalty is a SyncVar), so the
            // strike frame lands when the server connects.
            StaminaController stamina = hand != null ? hand.GetComponentInParent<StaminaController>() : null;
            float windup = hit.Profile.WindupSeconds
                * MeleeHitInteraction.ComputeExertionTimeMultiplier(stamina != null ? stamina.ExertionPenalty : 0f);
            combat.RequestAttack(AnimationTriggerId.AttackSwing, windup);
        }

        private void TryPlayRangedFireTelegraph()
        {
            if (!TryGetComponent(out HumanoidCombatController combat))
            {
                return;
            }

            combat.RequestAttack(AnimationTriggerId.FireRifle);
        }

        private void TryPlayRangedReloadTelegraph()
        {
            if (!TryGetComponent(out HumanoidCombatController combat))
            {
                return;
            }

            combat.RequestAttack(AnimationTriggerId.Reload);
        }

        /// <summary>
        /// Aim ray for the active shot or swing: from the body's eye on the server through the point the client
        /// synced (the zone reticle's point). The client never chooses the origin (<see cref="CombatAimRay"/>).
        /// </summary>
        [Server]
        public bool TryGetMeleeAimRay(out Ray aimRay)
        {
            aimRay = default;
            return _hasMeleeAimRay && CombatAimRay.TryBuild(ServerEyePosition(), _meleeAimPoint, out aimRay);
        }

        /// <summary>The body's eye on the server: <see cref="Entity.ViewPoint"/>, else a fixed height above the root.</summary>
        [Server]
        public Vector3 ServerEyePosition()
        {
            Entity entity = GetComponent<Entity>();
            if (entity != null && entity.ViewPoint != null)
            {
                return entity.ViewPoint.transform.position;
            }

            Transform root = entity != null ? entity.transform : transform;
            return root.position + Vector3.up * CombatAimRay.FallbackEyeHeight;
        }

        [Server]
        public void ClearMeleeAimPoint()
        {
            _hasMeleeAimRay = false;
            _meleeAimPoint = default;
        }

        private void TrySyncMeleeAimDuringSwing()
        {
            if (_interactionController.CurrentIntent != IntentType.Harm)
            {
                return;
            }

            Hands hands = GetComponent<Hands>();
            Hand hand = hands != null ? hands.SelectedHand : null;
            if (hand == null
                || !hand.TryGetComponent(out MeleeRecoveryTracker tracker)
                || !tracker.IsBusy)
            {
                return;
            }

            TrySyncMeleeAimToServer();
        }

        private void TrySyncMeleeAimToServer()
        {
            if (!IsOwner)
            {
                return;
            }

            if (!TryGetComponent(out HumanoidController humanoid))
            {
                return;
            }

            if (!humanoid.TryGetCombatAimRay(out Ray aimRay, out Vector3 aimPoint))
            {
                return;
            }

            CmdSyncMeleeAim(aimPoint);
        }

        /// <summary>The client sends only where it aims; the server supplies the origin (<see cref="TryGetMeleeAimRay"/>).</summary>
        [AuthorityCheck(AuthorityKind.ServerDerived, "aim point only; origin is the server eye")]
        [ServerRpc(RequireOwnership = true)]
        private void CmdSyncMeleeAim(Vector3 aimPoint)
        {
            if (!RpcInput.IsInStation(aimPoint))
            {
                return;
            }

            _meleeAimPoint = aimPoint;
            _hasMeleeAimRay = true;
        }

        /// <summary>
        /// Server → owning client: melee swing cycle lock started (windup+recovery).
        /// </summary>
        [Server]
        public void ServerNotifyMeleeRecovery(Hand hand, float cycleSeconds)
        {
            if (Owner == null || cycleSeconds <= 0f)
            {
                return;
            }

            int handIndex = -1;
            if (hand != null && hand.HandsController is Hands hands)
            {
                handIndex = hands.PlayerHands.IndexOf(hand);
            }

            TargetNotifyMeleeRecovery(Owner, handIndex, cycleSeconds);
        }

        [TargetRpc]
        private void TargetNotifyMeleeRecovery(NetworkConnection connection, int handIndex, float cycleSeconds)
        {
            Hand hand = ResolveLocalHand(handIndex);
            if (hand != null)
            {
                if (!hand.TryGetComponent(out MeleeRecoveryTracker tracker))
                {
                    tracker = hand.gameObject.AddComponent<MeleeRecoveryTracker>();
                }

                tracker.BeginSwingCycle(0f, cycleSeconds);
            }

            MeleeRecoveryFeedback.NotifyLocalRecoveryStarted(cycleSeconds);
        }

        /// <summary>
        /// Server → owning client: melee connect applied damage.
        /// </summary>
        [Server]
        public void ServerNotifyMeleeConnectHit()
        {
            if (Owner == null)
            {
                return;
            }

            TargetNotifyMeleeConnectHit(Owner);
        }

        [TargetRpc]
        private void TargetNotifyMeleeConnectHit(NetworkConnection connection)
        {
            MeleeConnectFeedback.NotifyLocalConnectHitLanded();
        }

        private Hand ResolveLocalHand(int handIndex)
        {
            Hands hands = GetComponentInChildren<Hands>();
            if (hands == null)
            {
                return null;
            }

            if (handIndex >= 0 && handIndex < hands.PlayerHands.Count)
            {
                return hands.PlayerHands[handIndex];
            }

            return hands.SelectedHand;
        }
    }
}
