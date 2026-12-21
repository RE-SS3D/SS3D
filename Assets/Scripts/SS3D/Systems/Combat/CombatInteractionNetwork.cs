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
        public bool TryRunMeleeSwingPrimary()
        {
            if (this.RefuseOffClient()) return false;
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
        /// Harm primary fire when the selected hand holds a <see cref="RangedWeaponItemExtension"/> and it is aimed (the caller
        /// checks the aim hold). Instant hitscan — no windup; reload/cooldown pace the gun.
        /// </summary>
        public bool TryRunRangedFirePrimary()
        {
            if (this.RefuseOffClient()) return false;
            if (!TryGetHeldRangedWeapon(out Hand hand, out RangedWeaponItemExtension weapon))
            {
                return false;
            }

            _continuousWeapon = weapon.FiresWhileHeld ? weapon : null;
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
        public void ContinueRangedFirePrimary(bool primaryHeld)
        {
            if (this.RefuseOffClient()) return;
            if (!primaryHeld || _continuousWeapon == null
                || !TryGetHeldRangedWeapon(out _, out RangedWeaponItemExtension weapon)
                || weapon != _continuousWeapon || !weapon.FiresWhileHeld || weapon.IsReloading || weapon.RoundsRemaining <= 0)
            {
                _continuousWeapon = null;
                return;
            }
            if (weapon.CanStartFire()) TryRunRangedFirePrimary();
        }

        public bool TryRunRangedReloadPrimary()
        {
            if (this.RefuseOffClient()) return false;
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

        /// <summary>
        /// Server: Harm with the gun aimed, the Ranged stance the owner asks for only while it holds the right button; a gun
        /// that is not aimed swings instead (the owner, 2026-12-08).
        /// </summary>
        private bool ServerMayFire() => _interactionController.CurrentIntent == IntentType.Harm
            && (!TryGetComponent(out HumanoidBodyStateMachine body) || body.CombatMode == HumanoidCombatMode.Ranged);

        [ServerRpc]
        private void CmdRunRangedFire()
        {
            if (!ServerMayFire())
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

            StaminaController stamina = GetComponent<StaminaController>();
            if (!ServerTrySpendRound(weapon, stamina, false, out bool empty))
            {
                // An empty gun clicked and started its reload; one still cycling or reloading is refused.
                if (!empty)
                {
                    _interactionController.RejectInteractionForOwner();
                }

                return;
            }

            if (!TryGetMeleeAimRay(out Ray aimRay))
            {
                Entity entity = GetComponent<Entity>();
                Vector3 direction = entity != null ? entity.transform.forward : transform.forward;
                aimRay = new Ray(ServerEyePosition(), direction);
            }

            // Aiming two guns: the second fires right after this one (DualWieldRules never pairs a flamethrower).
            RangedWeaponItemExtension offGun = null;
            bool dual = DualWieldRules.TryGet(GetComponent<Hands>(), out _, out RangedWeaponItemExtension wielded, out Hand offHand, out offGun)
                && wielded == weapon && offHand.CanUseHand;
            ServerResolveRangedShot(weapon, aimRay, shooterHealth, stamina, dual ? DualWieldSpreadDegrees : 0f, false);
            if (dual)
            {
                StartCoroutine(ServerFireOffHandGun(offGun, aimRay));
            }
        }

        /// <summary>
        /// Server: the second gun of a dual wield fires right after the first, at the same aim, with the same checks the first one
        /// passed (still Harm and aimed, the gun still in that hand, not downed with a heavy gun, <see cref="ServerTrySpendRound"/>). A gun
        /// that is empty clicks and starts its reload; nothing is rejected to the owner, the first shot already went.
        /// </summary>
        private IEnumerator ServerFireOffHandGun(RangedWeaponItemExtension gun, Ray aimRay)
        {
            yield return new WaitForSeconds(DualWieldFollowSeconds);
            if (this == null || !IsServerInitialized || !ServerMayFire()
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

            StaminaController stamina = GetComponent<StaminaController>();
            if (!ServerTrySpendRound(gun, stamina, true, out _))
            {
                yield break;
            }

            ServerResolveRangedShot(gun, aimRay, shooterHealth, stamina, DualWieldSpreadDegrees, true);
        }

        /// <summary>
        /// Server: a round leaves <paramref name="weapon"/> and the shot's stamina is paid, the one way for the wielded gun and the
        /// second of a dual wield (<paramref name="offHand"/>). An empty gun clicks and starts its reload instead
        /// (<paramref name="empty"/>), and the owner is told which gun reloads. False when no round left it.
        /// </summary>
        private bool ServerTrySpendRound(RangedWeaponItemExtension weapon, StaminaController stamina, bool offHand, out bool empty)
        {
            weapon.ServerCompleteReloadIfDue();
            empty = weapon.RoundsRemaining <= 0;
            if (empty)
            {
                RangedShotResolver.PlayGunEmptySound(weapon, transform.position);
                if (weapon.ServerTryBeginReload())
                {
                    ServerNotifyRangedReloadStarted(weapon, offHand);
                }

                return false;
            }

            // Not CanStartFire: the server lets a shot in a little early (ServerTryConsumeRound), so held fire survives jitter.
            if (!weapon.ServerTryConsumeRound())
            {
                return false;
            }

            if (weapon.Profile.StaminaCost > 0f && stamina != null)
            {
                stamina.ServerDepleteStamina(weapon.Profile.StaminaCost);
            }

            return true;
        }

        /// <summary>A second gun fires this long after the first, so the two shots are two sounds.</summary>
        private const float DualWieldFollowSeconds = 0.08f;

        /// <summary>
        /// What aiming two guns costs each shot, in degrees of spread on top of the gun's own (placeholder: the design says the cost
        /// of one-handed fire is open; /tg/station gives each gun of an akimbo pair a large flat spread).
        /// </summary>
        private const float DualWieldSpreadDegrees = 3f;

        /// <summary>
        /// Server: what a round that left <paramref name="weapon"/> does (the round is spent and the stamina paid by the caller):
        /// <see cref="RangedShotResolver"/> does the shot (the sound, the hitscan within the spread plus
        /// <paramref name="extraSpreadDegrees"/>, the cost of a second gun, the damage or the structural hit); this sends the notices.
        /// <paramref name="offHand"/>: the second gun of a dual wield, which does not use up the aim point the first took.
        /// </summary>
        private void ServerResolveRangedShot(RangedWeaponItemExtension weapon, Ray aimRay, HealthSnapshot shooterHealth,
            StaminaController stamina, float extraSpreadDegrees, bool offHand)
        {
            weapon.GetMuzzleWorldPose(out Vector3 firePosition, out _);
            if (weapon.Profile.VisualStyle == RangedVisualStyle.Flame)
            {
                ServerFireNapalm(weapon, aimRay, firePosition);
                return;
            }

            var shooter = new RangedShooter(GetComponentInChildren<HumanHealthController>(), shooterHealth, GetHorizontalMoveSpeed(),
                stamina != null ? stamina.ExertionPenalty : 0f, GetInstanceID());
            RangedShotOutcome shot = RangedShotResolver.ServerResolve(weapon, aimRay, firePosition, shooter, extraSpreadDegrees);
            if (shot.LeavesBulletHole)
            {
                ObserversNotifyBulletHole(shot.ImpactPoint, shot.ImpactNormal, offHand);
            }

            if (!offHand)
            {
                ClearMeleeAimPoint();
            }

            ServerNotifyRangedFireState(weapon, shot.Landed, shot.HasImpact, shot.ImpactPoint, shot.ShotDirection, shot.Endpoint,
                shot.ImpactNormal, offHand);
        }

        /// <summary>Server: a client's combat one-shot plays for others only while its action is under way here.</summary>
        public bool ServerAcceptsClientTrigger(AnimationTriggerId trigger)
        {
            if (this.RefuseOnClient()) return false;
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

        /// <summary>Server: the reload sound, and the owner's own copy of the reload (<paramref name="offHand"/>: of the second gun).</summary>
        public void ServerNotifyRangedReloadStarted(RangedWeaponItemExtension weapon, bool offHand = false)
        {
            if (this.RefuseOnClient()) return;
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
                weapon.RecoilStacks,
                offHand);
        }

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
            bool held = TryGetFiringWeapon(offHand, out RangedWeaponItemExtension weapon);
            BallisticShotVfx.Play(held ? weapon : null, fallbackPosition, fallbackForward, endpoint, IsOwner);
        }

        [ObserversRpc(RunLocally = true)]
        private void ObserversNotifyBulletHole(Vector3 impactPoint, Vector3 impactNormal, bool offHand)
        {
            if (EnergyWeaponVfx.PreviewStyle is null or RangedVisualStyle.Ballistic)
            {
                ShotEffects effects = null;
                Vector3 shot = Vector3.zero;
                if (TryGetFiringWeapon(offHand, out RangedWeaponItemExtension weapon))
                {
                    effects = weapon.GetComponent<ShotEffects>();
                    // The way the tracer is drawn here: from this client's muzzle.
                    weapon.GetMuzzleWorldPose(out Vector3 muzzle, out _);
                    shot = impactPoint - muzzle;
                }

                BulletHoleDecalSpawner.Spawn(impactPoint, impactNormal, effects, shot);
            }
        }

        [TargetRpc]
        private void TargetNotifyRangedFireState(
            NetworkConnection connection,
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
                // The wielded gun's cooldown began when this client sent the shot (TryRunRangedFirePrimary): restarting it here,
                // a round trip later, would slow held fire by the ping. The second gun of a dual wield sent nothing of its own,
                // and a host shares the server's copy of the gun, whose cooldown is already running.
                if (offHand && !IsServerInitialized)
                {
                    weapon.BeginLocalFireCooldown();
                }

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
            float recoilStacks,
            bool offHand)
        {
            if (TryGetFiringWeapon(offHand, out RangedWeaponItemExtension weapon))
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

            // An aimed gun fires and an unaimed one swings (ServerMayFire): the owner's client never sends a swing while aimed.
            if (!hit.CanStartSwing(hand) || (ServerMayFire() && TryGetHeldRangedWeapon(out _, out _)))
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

        private void ServerScheduleMeleeConnect(Hand hand, MeleeWeaponProfile profile, float windupSeconds)
        {
            _pendingMeleeHand = hand;
            _pendingMeleeProfile = profile;
            _pendingMeleeConnectAt = Time.time + Mathf.Max(0.01f, windupSeconds);
        }

        public void ClearPendingMeleeConnect()
        {
            if (this.RefuseOnClient()) return;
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
            if (hand == null || Entities.Dragging.CarryHands.IsTaken(hand))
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
        public bool TryGetMeleeAimRay(out Ray aimRay)
        {
            if (this.RefuseOnClient())
            {
                aimRay = default;
                return false;
            }

            aimRay = default;
            return _hasMeleeAimRay && CombatAimRay.TryBuild(ServerEyePosition(), _meleeAimPoint, out aimRay);
        }

        /// <summary>The body's eye on the server: <see cref="Entity.ViewPoint"/>, else a fixed height above the root.</summary>
        public Vector3 ServerEyePosition()
        {
            if (this.RefuseOnClient()) return transform.position;
            Entity entity = GetComponent<Entity>();
            if (entity != null && entity.ViewPoint != null)
            {
                return entity.ViewPoint.transform.position;
            }

            Transform root = entity != null ? entity.transform : transform;
            return root.position + Vector3.up * CombatAimRay.FallbackEyeHeight;
        }

        public void ClearMeleeAimPoint()
        {
            if (this.RefuseOnClient()) return;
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
        public void ServerNotifyMeleeRecovery(Hand hand, float cycleSeconds)
        {
            if (this.RefuseOnClient()) return;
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
        public void ServerNotifyMeleeConnectHit()
        {
            if (this.RefuseOnClient()) return;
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
