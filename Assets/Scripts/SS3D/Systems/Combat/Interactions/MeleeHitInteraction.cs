using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Stamina;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// Harm-intent melee: click always starts windup → connect → recovery (and stamina cost).
    /// Zone damage is resolved only at the connect frame from current synced aim — not at click.
    /// </summary>
    public sealed class MeleeHitInteraction : DelayedInteraction, IInteractionTierProvider, ITargetedInteraction, IIntentRestrictedInteraction
    {
        private readonly MeleeWeaponProfile _profile;

        /// <summary>What the hand held when the swing began (<see cref="ServerBeginSwing"/>); null for a fist.</summary>
        private Item _swung;

        /// <summary>The zone of the swinger's own body the swing was clicked on (<see cref="SelfHit"/>); null for one at anything else.</summary>
        private BodyZone? _selfZone;

        public MeleeHitInteraction(MeleeWeaponProfile profile)
        {
            _profile = profile;
            Delay = profile.WindupSeconds;
            CheckInterval = 0.1f;
            Icon = Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Nuke);
        }

        public MeleeWeaponProfile Profile => _profile;

        public IntentType AllowedIntent => IntentType.Harm;

        public int Priority => 100;

        /// <summary>
        /// Melee uses swing telegraph + reticle lock-on recharge — never the progress ring.
        /// </summary>
        public override IClientInteraction CreateClient(InteractionEvent interactionEvent) => null;

        /// <summary>Instant so Harm primary always runs the swing without arming.</summary>
        public InteractionTier GetTier(InteractionEvent interactionEvent) => InteractionTier.Instant;

        public override string GetName(InteractionEvent interactionEvent) => "Hit";

        /// <summary>
        /// Radial/armed targeting still requires a living zone under the cursor.
        /// Primary Harm click bypasses discovery and always swings (see InteractionController).
        /// </summary>
        public bool CanTarget(InteractionEvent originEvent, InteractionEvent targetEvent)
        {
            if (!CanStartSwing(originEvent.Source))
            {
                return false;
            }

            InteractionEvent combined = targetEvent.WithSource(originEvent.Source);
            HumanHealthController health = ResolveHealth(combined.Target);
            return health != null
                && ZoneTargetResolver.TryResolveCombatZone(combined, health, out _);
        }

        /// <summary>
        /// Continue gate for an in-flight swing — hand still valid. Must not require !IsBusy:
        /// <see cref="Start"/> locks the tracker for windup+recovery, and
        /// <see cref="DelayedInteraction.Update"/> re-checks CanInteract every CheckInterval
        /// (and again at delay expiry). Requiring !IsBusy cancelled every swing before connect.
        /// </summary>
        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            return ResolveHand(interactionEvent?.Source) != null;
        }

        /// <summary>Whether <paramref name="hand"/>'s body may hit or shove at all (<see cref="DownedFireRules.MayStrike"/>).</summary>
        internal static bool MayStrike(Hand hand)
        {
            HumanHealthController health = hand.GetComponentInParent<HumanHealthController>();
            return health == null || DownedFireRules.MayStrike(health.Snapshot);
        }

        /// <summary>Gate for starting a new Harm swing (not for continuing windup).</summary>
        public bool CanStartSwing(IInteractionSource source)
        {
            Hand hand = ResolveHand(source);
            if (hand == null || !hand.CanUseHand || !MayStrike(hand))
            {
                return false;
            }

            return GetRecoveryTracker(hand)?.IsBusy != true;
        }

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (PeerGuard.RefuseOnClient(this)) return false;
            CaptureStartPosition(interactionEvent);
            StartCounter();

            Hand hand = ResolveHand(interactionEvent.Source);
            if (hand != null)
            {
                ServerBeginSwing(hand);
            }

            return true;
        }

        /// <summary>
        /// Stamina + recovery lock for a Harm swing (primary or discovered Hit). Windup/recovery
        /// lengthen with exertion (stamina.md §3, "performance degrades hard"). Returns the
        /// effective (exertion-scaled) windup seconds so callers can align connect timing.
        /// </summary>
        public float ServerBeginSwing(Hand hand, byte selfZone = SelfHit.None)
        {
            if (PeerGuard.RefuseOnClient(this)) return 0f;
            if (hand == null)
            {
                return _profile.WindupSeconds;
            }

            _swung = hand.ItemInHand;
            _selfZone = SelfHit.Decode(selfZone, hand.Side);
            StaminaController stamina = hand.GetComponentInParent<StaminaController>();
            TryConsumeSwingStamina(stamina);

            float multiplier = ComputeExertionTimeMultiplier(stamina?.ExertionPenalty ?? 0f);
            float windupSeconds = _profile.WindupSeconds * multiplier;
            float recoverySeconds = _profile.RecoverySeconds * multiplier;
            float cycleSeconds = windupSeconds + recoverySeconds;
            MeleeRecoveryTracker.On(hand).BeginSwingCycle(windupSeconds, recoverySeconds);
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            combat?.ServerNotifyMeleeRecovery(hand, cycleSeconds);
            return windupSeconds;
        }

        /// <summary>Windup/recovery time scale from exertion: 1x rested .. 1.6x fully exhausted.</summary>
        public static float ComputeExertionTimeMultiplier(float exertionPenalty)
        {
            return Mathf.Lerp(1f, 1.6f, Mathf.Clamp01(exertionPenalty));
        }

        /// <summary>
        /// Server only: what a swing that connects with a living body does to it (damage, stamina, knockdown).
        /// Unlike the taser, a contact stun ignores <see cref="ArmorProfile.BlocksStun"/>.
        /// </summary>
        public static void ServerApplyLivingHit(
            MeleeWeaponProfile profile,
            HumanHealthController health,
            BodyZone zone,
            HitSide side = HitSide.Center)
        {
            // The weapon's own sound stands in for the body's generic flesh hit.
            MeleeAudio.ServerPlayHit(profile, health.transform.position);
            HealthVocalAudio.NoteHitSoundPlayed(health);
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            bool corpse = HitKnockback.IsCorpse(ragdoll);
            health.ApplyDamage(zone, profile.ToDamagePacket(side));
            if (profile.StaminaDamage > 0f)
            {
                StaminaController targetStamina = health.GetComponentInParent<StaminaController>();
                if (targetStamina != null)
                {
                    targetStamina.ServerDepleteStamina(Mathf.Min(profile.StaminaDamage, targetStamina.ServerCurrentStaminaAbsolute));
                }
            }

            if (ragdoll == null)
            {
                return;
            }

            if (corpse)
            {
                HitKnockback.ServerApplyToCorpse(ragdoll, health.NotedHitFrom, health.NotedHitBone, HitPushShoveShare);
                return;
            }

            if (profile.KnockdownSeconds > 0f)
            {
                ragdoll.ServerKnockdownAtLeast(profile.KnockdownSeconds, health.NotedHitFrom, health.NotedHitBone);
            }

            HitKnockback.ServerApply(ragdoll, health.NotedHitFrom, HitPushShoveShare);
        }

        /// <summary>
        /// A hit that leaves the target standing still knocks it back (the owner, 2026-12-15: "like a third what the shove
        /// does"): a third of a shove's push, away from the hit (<see cref="HitKnockback"/>).
        /// </summary>
        public const float HitPushShoveShare = 1f / 3f;

        /// <summary>
        /// Server only: a swing that lands on a creature (npcs.md §6). It has no zones or armour; the profile's stamina damage
        /// and knockdown stun it. Returns whether it landed.
        /// </summary>
        public static bool ServerApplyCreatureHit(in MeleeWeaponProfile profile, ICreatureHealth creature, Vector3 from)
        {
            if (!creature.ServerApplyHit(new CreatureHit(profile.BruteDamage, profile.BurnDamage, profile.StaminaDamage,
                    profile.KnockdownSeconds, from)))
            {
                return false;
            }

            MeleeAudio.ServerPlayHit(profile, creature.Root.position);
            return true;
        }

        /// <summary>"X kicks Ian." / "X hits the space carp.": a fist on a creature, said to onlookers (npcs.md §8).</summary>
        private static void NarrateUnarmedCreatureHit(Hand hand, ICreatureHealth creature)
        {
            Entity actor = hand.GetComponentInParent<Entity>();
            if (actor == null || !creature.Root.TryGetComponent(out NetworkObject target)
                || !SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                return;
            }

            bool hasTraits = creature.Root.TryGetComponent(out ICreatureTraits traits);
            messages.Narrate(ActionMessageKeys.UnarmedCreatureKey(hasTraits && traits.KickedUnarmed, hasTraits && traits.HasProperName),
                actor.NetworkObject, target, null, ActionVisibility.Public);
        }

        /// <summary>
        /// Connect-frame resolve: living zone first, then a loose item the aim meets, else structural turf. Used by Harm primary
        /// (controller-scheduled) and by DelayedInteraction StartDelayed for discovered Hits.
        /// </summary>
        public void ServerApplyConnect(Hand hand, CombatInteractionNetwork combat)
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (hand == null || !hand.CanUseHand || !MayStrike(hand))
            {
                return;
            }

            MeleeWeaponProfile profile = ProfileAtConnect(_profile, hand, _swung);
            bool landed = false;
            Item struck = null;
            if (TryResolveConnectHit(hand, out LivingTarget target) && target.Creature != null)
            {
                MeleeWeaponProfile creatureProfile = ResolveLivingConnect(profile, hand, _swung, target.Creature.Root.gameObject);
                landed = ServerApplyCreatureHit(creatureProfile, target.Creature, hand.transform.position);
                if (landed && profile.Unarmed)
                {
                    NarrateUnarmedCreatureHit(hand, target.Creature);
                }
            }
            else if (target.Human != null)
            {
                HumanHealthController health = target.Human;
                HitSide side = HitSide.Center;
                // One's own blow comes from nowhere, so it pushes nobody.
                if (!_selfZone.HasValue)
                {
                    health.ServerNoteHitFrom(hand.transform.position, target.HitPoint);
                    side = ZoneTargetResolver.LateralSide(health, target.HitPoint);
                }

                MeleeWeaponProfile livingProfile = ResolveLivingConnect(profile, hand, _swung, health.gameObject);
                ServerApplyLivingHit(livingProfile, health, target.Zone, side);
                landed = true;
            }
            else if (TryResolveItemConnect(hand, out struck) && !struck.TryGetComponent(out BreakableDevice _))
            {
                // The item takes the swing instead of the wall behind it.
                landed = true;
                PlayKnock(profile, struck);
            }
            else if (profile.ResolveStructuralForce() > 0f && TryResolveDeviceConnect(hand, out BreakableDevice device, out RaycastHit deviceHit))
            {
                // A machine on the wall (an APC) takes the swing instead of the wall behind it.
                landed = device.ServerApplyDamage(profile.ResolveStructuralForce(), StructuralDamageSource.Melee,
                    deviceHit.point, deviceHit.normal, profile.StructuralKind);
                if (profile.FlameKelvin > 0f)
                {
                    device.ServerTouchFlame(profile.FlameKelvin);
                }
            }
            else if (struck == null && TryResolveStructuralConnect(hand, out TileCoord structuralCoord, out RaycastHit? contact, out Vector3 aim))
            {
                float force = profile.ResolveStructuralForce();
                if (force > 0f
                    && SubSystems.TryGet(out StructuralDamageSubSystem structural)
                    && structural.TryApplyStructuralDamage(structuralCoord, force, StructuralDamageSource.Melee,
                        contact?.point ?? default, contact?.normal ?? default, profile.StructuralKind, impactDirection: aim))
                {
                    landed = true;
                }
            }

            // A tank the blow burst is gone already.
            if (struck != null && struck.IsSpawned)
            {
                if (!landed)
                {
                    // A device that is broken already, or that the blow can't hurt, has no sound of its own.
                    PlayKnock(profile, struck);
                }

                landed = true;
                Transform swinger = hand.HandsController is Component body ? body.transform : hand.transform;
                Vector3 blow = MeleeItemHit.ServerStrike(struck, swinger);
                combat?.ObserversNotifyItemStruck(struck.NetworkObject, blow);
            }

            if (profile.FlameKelvin > 0f)
            {
                ServerSweepFlame(hand, profile.FlameKelvin);
            }

            combat?.ClearMeleeAimPoint();
            if (landed)
            {
                combat?.ServerNotifyMeleeConnectHit();
                if (_swung != null && hand.ItemInHand == _swung && _swung.TryGetComponent(out IMeleeProfileSource struckWith))
                {
                    struckWith.ServerHitLanded();
                }
            }
            else
            {
                MeleeAudio.ServerPlayMiss(hand.transform.position);
            }
        }

        /// <summary>Server: a blow on an item. Nobody to stun: a baton's plain knock, not its crack.</summary>
        private static void PlayKnock(in MeleeWeaponProfile profile, Item struck) =>
            MeleeAudio.ServerPlayHit(StunBatonRules.AsClub(profile), struck.transform.position);

        /// <summary>
        /// Server: the profile a swing has as it lands. An item that hits by its state (<see cref="IMeleeProfileSource"/>) is
        /// asked again, so a welder put out during the windup only clubs; let go of, it lands as a plain improvised blow.
        /// </summary>
        internal static MeleeWeaponProfile ProfileAtConnect(MeleeWeaponProfile clicked, Hand hand, Item swung)
        {
            if (swung == null || !swung.TryGetComponent(out IMeleeProfileSource _))
            {
                return clicked;
            }

            return hand.ItemInHand == swung ? MeleeWeaponProfile.ImprovisedFor(swung) : MeleeWeaponProfile.Improvised;
        }

        /// <summary>
        /// Server: the profile a swing lands with on something alive. The weapon the swing began with may decide it now
        /// (<see cref="IMeleeConnectModifier"/>: the stun baton spends a charge or lands as a club), if it is still in the hand;
        /// let go of, it lands without it. Otherwise it is the <paramref name="profile"/> taken at the click, whatever the hand
        /// picked up since.
        /// </summary>
        internal static MeleeWeaponProfile ResolveLivingConnect(MeleeWeaponProfile profile, Hand hand, Item swung, GameObject target)
        {
            if (swung == null || !swung.TryGetComponent(out IMeleeConnectModifier modifier))
            {
                return profile;
            }

            if (hand.ItemInHand != swung)
            {
                return modifier.LetGoBeforeConnect(profile);
            }

            Entity attacker = hand.GetComponentInParent<Entity>();
            return modifier.ServerOnLivingConnect(profile, attacker != null ? attacker.gameObject : hand.gameObject, target);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Hand hand = ResolveHand(interactionEvent.Source);
            CombatInteractionNetwork combat = hand != null
                ? hand.GetComponentInParent<CombatInteractionNetwork>()
                : null;
            ServerApplyConnect(hand, combat);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        /// <summary>
        /// Combat swings must complete while walking — cancel-on-move would skip StartDelayed
        /// and never begin recovery, so walking felt like no cooldown.
        /// </summary>
        protected override bool CancelOnMove => false;

        /// <summary>Getting hit mid-swing does not abort it; recovery and stamina gate the exchange.</summary>
        public override bool CancelOnDamage => false;

        /// <summary>
        /// Hands animate during the swing — if cancel-on-move is re-enabled, use entity root
        /// rather than the hand bone.
        /// </summary>
        protected override Vector3 ResolveMoveCheckPosition(InteractionEvent interactionEvent)
        {
            Hand hand = ResolveHand(interactionEvent.Source);
            if (hand != null)
            {
                Entity entity = hand.GetComponentInParent<Entity>();
                if (entity != null)
                {
                    return entity.transform.position;
                }
            }

            return base.ResolveMoveCheckPosition(interactionEvent);
        }

        // Melee reach is the hand's own (Hand.GetInteractionRange), measured from the swinging arm's shoulder
        // (Hand.ReachOrigin, the origin every hand verb uses, not the hand bone, which swings through the check) to the
        // struck surface (body-zone collider or wall face). It used to be its own constant, 1.1 m against the hand's 1.5 m,
        // so that swings could not land on walls from well over a metre away; the owner (2026-12-05) wanted every hand
        // interaction to share one reach, so a swing reaches as far as a door or a container does.

        private bool TryResolveConnectHit(Hand hand, out LivingTarget target)
        {
            target = default;
            HumanHealthController selfHealth = hand.GetComponentInParent<HumanHealthController>();
            if (_selfZone.HasValue && selfHealth != null)
            {
                target = LivingTarget.ForHuman(selfHealth, _selfZone.Value, selfHealth.transform.position, null);
                return true;
            }

            if (!TryBuildConnectAimRay(hand, out Ray aimRay))
            {
                return false;
            }

            if (!ZoneTargetResolver.TryResolveLivingTarget(aimRay, selfHealth, ZoneTargetResolver.DefaultMaxRayDistance,
                    out LivingTarget resolved))
            {
                return false;
            }

            Collider reached = resolved.Collider;
            if (!ReachLead.InReach(hand, hand.ReachOrigin,
                    from => ZoneTargetResolver.IsMeleeZoneReachInRange(from, hand.GetInteractionRange(), reached)))
            {
                return false;
            }

            target = resolved;
            return true;
        }

        /// <summary>The loose item the aim meets first, if it is within melee reach of the shoulder.</summary>
        private static bool TryResolveItemConnect(Hand hand, out Item item)
        {
            item = null;
            Entity entity = hand.GetComponentInParent<Entity>();
            if (entity == null || !TryBuildConnectAimRay(hand, out Ray aimRay)
                || !MeleeItemHit.TryFind(aimRay, MeleeAimRayLength, entity.transform, out Item found, out Collider surface,
                    SeatRegistry.VehicleOf(entity.gameObject)))
            {
                return false;
            }

            RangeLimit reach = hand.GetInteractionRange();
            if (!ReachLead.InReach(hand, hand.ReachOrigin, shoulder => reach.IsInRange(shoulder, surface.NearestPoint(shoulder))))
            {
                return false;
            }

            item = found;
            return true;
        }

        /// <summary>A working breakable machine under the aim ray whose casing is within melee reach of the shoulder.</summary>
        private static bool TryResolveDeviceConnect(Hand hand, out BreakableDevice device, out RaycastHit hit)
        {
            device = null;
            hit = default;
            if (!TryBuildConnectAimRay(hand, out Ray aimRay)
                || !BreakableDeviceResolver.TryFind(aimRay, MeleeAimRayLength, out device, out hit))
            {
                return false;
            }

            Collider casing = hit.collider;
            RangeLimit reach = hand.GetInteractionRange();
            return ReachLead.InReach(hand, hand.ReachOrigin, shoulder => reach.IsInRange(shoulder, casing.ClosestPoint(shoulder)));
        }

        /// <summary>Camera aim rays start well behind an orbiting camera's subject; reach is checked separately.</summary>
        private const float MeleeAimRayLength = 8f;

        /// <param name="aim">The way the aim ray ran into the wall, so the swing lands on the piece under the cursor; zero when found by facing.</param>
        private static bool TryResolveStructuralConnect(Hand hand, out TileCoord coord, out RaycastHit? contact, out Vector3 aim)
        {
            coord = default;
            contact = null;
            aim = Vector3.zero;

            // The tile stood on comes from the entity root; the reach is from the shoulder, which stays with the body
            // while the swinging hand bone often sits past RangeLimit at connect.
            Entity entity = hand.GetComponentInParent<Entity>();
            Vector3 attackerPosition = entity != null
                ? entity.transform.position
                : hand.InteractionOrigin;
            Vector3 shoulder = hand.ReachOrigin;
            RangeLimit reach = hand.GetInteractionRange();

            if (TryBuildConnectAimRay(hand, out Ray aimRay)
                && MeleeStructuralHitResolver.TryResolve(
                    aimRay,
                    attackerPosition,
                    shoulder,
                    reach,
                    out coord,
                    out contact,
                    entity != null ? SeatRegistry.VehicleOf(entity.gameObject) : null))
            {
                aim = aimRay.direction;
                return true;
            }

            // Facing-based adjacent wall (same as hurtstructure) when aim ray misses or never synced.
            if (entity != null)
            {
                return MeleeStructuralHitResolver.TryResolveAdjacent(
                    attackerPosition,
                    shoulder,
                    entity.transform.forward,
                    reach,
                    out coord);
            }

            return false;
        }

        // A swung flame goes where the swing is aimed, as far as the arm reaches: aimed at the floor it lights what is spilled
        // there; aimed at a body or a wall it stays up where it struck, over any puddle. Plasma in that air catches either way.
        private static void ServerSweepFlame(Hand hand, float kelvin)
        {
            Entity entity = hand.GetComponentInParent<Entity>();
            if (entity == null || !SubSystems.TryGet(out AtmosSubSystem atmos) || !TryBuildConnectAimRay(hand, out Ray aimRay)
                || !TryFindAimedPoint(aimRay, entity.transform, SeatRegistry.VehicleOf(entity.gameObject), out Vector3 aimed))
            {
                return;
            }

            Vector3 feet = entity.transform.position;
            Vector3 reached = Vector3.ClampMagnitude(new Vector3(aimed.x - feet.x, 0f, aimed.z - feet.z),
                hand.GetInteractionRange().Horizontal);
            atmos.ServerExposeHeat(new Vector3(feet.x + reached.x, aimed.y, feet.z + reached.z), kelvin, openFlame: true);
        }

        // The first surface the aim meets, past the swinger's own body and what they ride, pulled a little back into the air before it.
        private static bool TryFindAimedPoint(Ray aimRay, Transform self, Transform ridden, out Vector3 point)
        {
            point = default;
            float nearest = float.MaxValue;
            int mask = StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers);
            foreach (RaycastHit hit in Physics.RaycastAll(aimRay, MeleeAimRayLength, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance < nearest && !MeleeItemHit.IsOwn(hit.collider, self, ridden))
                {
                    nearest = hit.distance;
                    point = hit.point - (aimRay.direction * 0.05f);
                }
            }

            return nearest < float.MaxValue;
        }

        private static bool TryBuildConnectAimRay(Hand hand, out Ray aimRay)
        {
            aimRay = default;

            // Match zone reticle: camera mouse ray synced during windup — not hand→aim (swing anim skews that).
            CombatInteractionNetwork combat = hand.GetComponentInParent<CombatInteractionNetwork>();
            if (combat != null && combat.TryGetMeleeAimRay(out aimRay))
            {
                return true;
            }

            Entity entity = hand.GetComponentInParent<Entity>();
            HumanoidBodyStateMachine body = hand.GetComponentInParent<HumanoidBodyStateMachine>();
            if (body == null || entity == null)
            {
                return false;
            }

            Vector3 origin = combat != null
                ? combat.ServerEyePosition()
                : entity.transform.position + Vector3.up * CombatAimRay.FallbackEyeHeight;
            Vector3 direction = AimDirectionFromYawPitch(body.AimYaw, body.AimPitch);
            if (direction.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            aimRay = new Ray(origin, direction.normalized);
            return true;
        }

        private static Vector3 AimDirectionFromYawPitch(float yawDegrees, float pitchDegrees)
        {
            float yaw = yawDegrees * Mathf.Deg2Rad;
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            float cosPitch = Mathf.Cos(pitch);
            return new Vector3(
                Mathf.Sin(yaw) * cosPitch,
                Mathf.Sin(pitch),
                Mathf.Cos(yaw) * cosPitch);
        }

        private void TryConsumeSwingStamina(StaminaController stamina)
        {
            if (_profile.StaminaCost <= 0f)
            {
                return;
            }

            stamina?.ServerDepleteStamina(_profile.StaminaCost);
        }

        private static Hand ResolveHand(IInteractionSource source)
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

        private static HumanHealthController ResolveHealth(IInteractionTarget target)
        {
            if (target is not IGameObjectProvider targetBehaviour)
            {
                return null;
            }

            Entity entity = targetBehaviour.GameObject.GetComponentInParent<Entity>();
            return entity != null ? entity.GetComponentInChildren<HumanHealthController>() : null;
        }

        private static MeleeRecoveryTracker GetRecoveryTracker(Hand hand)
        {
            hand.TryGetComponent(out MeleeRecoveryTracker tracker);
            return tracker;
        }
    }
}
