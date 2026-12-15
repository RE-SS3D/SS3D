using SS3D.Core;
using SS3D.Systems.Entities.Data;
using SS3D.Systems.Entities.Humanoid.Body;
using FishNet.Object;
using System;
using System.Diagnostics;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// Sole owner of humanoid body presentation (locomotion / collapsed / dead): ragdoll physics,
    /// animator suppress, and movement gating. Health and combat write intent via
    /// <see cref="ServerSetPresentation"/>; other systems read <see cref="Presentation"/>.
    /// </summary>
	public partial class Ragdoll : NetworkBehaviour
	{
        [SerializeField]
		private Transform _armatureRoot;
        private Transform _hips;
        private Transform _character;
        private Animator _animator; 
        private HumanoidLivingController _humanoidLivingController; 
        private CharacterController _characterController; 
        private Transform[] _ragdollParts;
        /// <summary>The joints' soft limits and the fading pull toward the neutral body posture (<see cref="RagdollMuscles"/>).</summary>
        [SerializeField]
        private RagdollMuscles _muscles = new();
        private Rigidbody _hipsBody;
        /// <summary>Blends the ragdoll (or a frozen clip) into the get-up or Downed clip's first frame.</summary>
        private RagdollPoseBlend _poseBlend;
        /// <summary>If knockdown is supposed to expire</summary>
        private bool _isKnockdownTimed;
        /// <summary>How many seconds are left before the ragdoll expires</summary>
        private float _knockdownTimer; 
        /// <summary>
        /// Determines how much higher than the lowest point character will be during AlignToHips(). This var prevent character from getting stuck in the floor 
        /// </summary>
        private const float AlignmentYDelta = 0.0051f;
        /// <summary>The root follows the hips once they are this far from it (metres); closer, it stays put so the ragdoll can sleep.</summary>
        private const float RootFollowEpsilon = 0.001f;
        private enum RagdollState
        {
            Walking,
            Ragdoll,
            BonesReset,
            StandingUp
        }
        private RagdollState _currentState;

        /// <summary>A knockdown's push away from the hit (<see cref="KnockdownPush"/>), in the presentation event it rides with.</summary>
        private byte _knockdownPush;
        private bool _pushed;

        /// <summary>
        /// Server only, for the push when the ragdoll starts: where the hit came from (with its height, so a hit from above
        /// presses down), the bone it landed on, and whether the body braces (a shove on a conscious, standing body).
        /// </summary>
        private Vector3? _pushFrom;

        /// <summary>The share of shoves that fall straight (<see cref="RagdollMuscles"/> plank) instead of folding.</summary>
        private const float PlankShare = 0.5f;
        private HumanBodyBones? _pushBone;
        private bool _pushBrace;

        /// <summary>
        /// Set by the server, which sends each change as an event on the body's timeline (<see cref="BodyTimeline"/>): a
        /// watching client takes it at the render tick, with the pose and the root of the same moment.
        /// </summary>
        private BodyPresentationState _presentation = BodyPresentationState.Locomotion;

        private BodyTimeline _timeline;

        /// <summary>Replicated presentation authority. Prefer this over inventing collapse rules elsewhere.</summary>
        public BodyPresentationState Presentation => _presentation;

        /// <summary>The current knockdown's push (<see cref="HitDirectionCode"/>), for a late joiner's copy.</summary>
        internal byte KnockdownPushCode => _knockdownPush;

        /// <summary>True while ragdolled (collapsed or dead). A Downed body crawls and is not knocked down.</summary>
        public bool IsKnockedDown => _presentation.IsRagdolled();

        /// <summary>Downed: on the floor, crawling under the animator (health.md §4).</summary>
        public bool IsDowned => _presentation == BodyPresentationState.Downed;

        /// <summary>Whether the current collapse is a combat knockdown that recovers on its own timer.</summary>
        public bool IsKnockdownTimed => _isKnockdownTimed && IsKnockedDown;

        /// <summary>
        /// True from recovery until movement comes back: the blend into the stand-up clip and the clip up to
        /// <see cref="GetUpAnimation.BlendOutStart"/>. Presentation is already locomotion, so a hit knocks down again.
        /// </summary>
        public bool IsGettingUp => _currentState == RagdollState.BonesReset || _currentState == RagdollState.StandingUp;

        public event Action<bool> OnKnockdownChanged;

        /// <summary>Raised on every peer when the body enters or leaves <see cref="BodyPresentationState.Downed"/>.</summary>
        public event Action<bool> OnDownedChanged;
        /// <summary>
        /// Which stand-up clip this get-up plays. Read from the hips on each peer when the get-up starts:
        /// observers hold the synced ragdoll pose, so they agree with the owner without a SyncVar.
        /// </summary>
        private GetUpAnimation.Clip _getUp = GetUpAnimation.FaceUp;
        /// <summary>Frame the stand-up state was played; its state info is stale until the Animator updates.</summary>
        private int _standUpPlayFrame;
        /// <summary>The hips' velocity when a ragdoll over open space starts to get up; handed to the coast.</summary>
        private Vector3 _recoveryDrift;

        private bool _ragdollPartsCached;
        /// <summary>
        /// Death corpses must stay down — ownership/network teardown can disable this component
        /// and must not call Recover() back into a walking pose.
        /// </summary>
        private bool _deathRagdoll;
        private bool _lastNotifiedKnockedDown;
        private bool _lastNotifiedDowned;

        private void Awake()
        {
            _timeline = GetComponent<BodyTimeline>();
            CacheRagdollParts();
            // While the bones still hold the prefab's pose, which the joints' limits are measured from.
            _muscles.Build(_ragdollParts, GetComponent<Animator>());
            // Animator drives bones during locomotion.
            ToggleKinematic(true);
        }

        /// <summary>
        /// A presentation event from the server reaches this client (<see cref="BodyTimeline"/>): at its tick, with the pose of
        /// the same moment, for the owner too (Decision 27), and with the body's spawn for a late joiner (<paramref name="snap"/>:
        /// already lying, so no fall).
        /// </summary>
        internal void ApplyPresentationEvent(BodyPresentationState next, byte push, bool snap)
		{
            BodyPresentationState prev = _presentation;
            _knockdownPush = push;
			if (prev == next)
            {
                return;
            }

            _presentation = next;
            if (next == BodyPresentationState.Dead)
            {
                _deathRagdoll = true;
                _isKnockdownTimed = false;
            }

            NotifyKnockdownIfChanged(next);
            ApplyPresentation(next, applyImpulse: !snap && next.IsRagdolled() && prev == BodyPresentationState.Locomotion,
                snap);
		}

        public override void OnStartNetwork()
		{
			base.OnStartNetwork();
            WindBodies.Add(this);

            EnsureAnimatorCached();
            _knockdownTimer = 0;
            _hips = _armatureRoot.GetChild(0);
            _character = _armatureRoot.parent;
            _currentState = RagdollState.Walking;
            CacheRagdollParts();
            ToggleKinematic(true);

            // The host: the server's own value. A client's comes as an event after its spawn (BodyTimeline).
            if (_presentation != BodyPresentationState.Locomotion)
            {
                NotifyKnockdownIfChanged(_presentation);
                if (_presentation == BodyPresentationState.Dead)
                {
                    _deathRagdoll = true;
                }

                enabled = true;
                ApplyPresentation(_presentation, applyImpulse: false, snap: true);
            }
        }

        private void CacheRagdollParts()
        {
            if (_ragdollPartsCached)
            {
                return;
            }

            _ragdollParts = (from part in GetComponentsInChildren<RagdollPart>(true)
                select part.transform).ToArray();
            Animator animator = GetComponent<Animator>();
            Transform[] blendBones = animator != null && animator.isHuman
                ? Enumerable.Range(0, (int)HumanBodyBones.LastBone)
                    .Select(bone => animator.GetBoneTransform((HumanBodyBones)bone))
                    .Where(bone => bone != null)
                    .ToArray()
                : _ragdollParts;
            _poseBlend = new RagdollPoseBlend(blendBones);
            _ragdollPartsCached = true;
        }

        private void OnDisable()
        {
            // Do not Recover() here. Ownership transfer and NetworkBehaviour teardown during
            // death disable this component and would stand the corpse back up into a walk cycle.
        }

        private void Update()
		{
            long started = Stopwatch.GetTimestamp();
            if (IsServerInitialized && _isKnockdownTimed && IsKnockedDown && !_deathRagdoll)
            {
                _knockdownTimer -= Time.deltaTime;
                if (_knockdownTimer <= 0 && MayRecoverFromKnockdown())
                {
                    // Server-side recovery: ServerRecover is the only way up. Over open space the living controller
                    // then finds no plenum and floats, instead of the body ragdolling forever (M15 R2).
                    ServerRecover();
                }
            }
            TickWind(Time.deltaTime);
            TickBlastShove(Time.deltaTime);
            switch (_currentState)
            {
                case RagdollState.Ragdoll:
                    RagdollBehavior();
                    break;
                case RagdollState.BonesReset:
                    BonesResetBehavior();
                    break;
                case RagdollState.StandingUp:
                    StandingUpBehavior();
                    break;
            }

            if (IsServerInitialized) BodyNetworkCounters.AddUpdateTime(this, Stopwatch.GetTimestamp() - started);
        }

        /// <summary>
        /// Server write of presentation authority. Dead is sticky. Do not gate on <c>enabled</c> —
        /// Human.prefab ships this component disabled until collapse needs Update/AlignToHips.
        /// </summary>
        [Server]
        public void ServerSetPresentation(BodyPresentationState state, bool timed = false, float addSeconds = 0f)
        {
            if (_presentation == BodyPresentationState.Dead && state != BodyPresentationState.Dead)
            {
                return;
            }

            // A standing body goes Downed through a ragdoll fall (Ragdoll.Downed, DownedRagdollFall).
            if (!_downedFall.Redirect(ref state, _presentation == BodyPresentationState.Locomotion && _currentState == RagdollState.Walking
                && !_inDownedPose))
            {
                return;
            }

            if (state == BodyPresentationState.Dead)
            {
                _deathRagdoll = true;
                _isKnockdownTimed = false;
                _knockdownTimer = 0f;
            }
            else if (state == BodyPresentationState.Collapsed)
            {
                if (timed)
                {
                    _isKnockdownTimed = true;
                    _knockdownTimer += addSeconds;
                }
                else
                {
                    _isKnockdownTimed = false;
                }
            }
            else
            {
                if (_deathRagdoll)
                {
                    return;
                }

                _isKnockdownTimed = false;
                _knockdownTimer = 0f;
                _windKnockdown = false;
                _knockdownPush = HitDirectionCode.Unknown;
            }

            EnsureAnimatorCached();
            // Prefab may ship disabled; AlignToHips / timed recover need Update.
            enabled = true;

            BodyPresentationState previous = _presentation;
            bool applyImpulse = state.IsRagdolled() && previous == BodyPresentationState.Locomotion;

            // Assign even when unchanged so death can reinforce an already-collapsed body.
            // FishNet may skip OnChange when the value is unchanged or on server assign.
            if (previous != state)
            {
                _presentation = state;
                NotifyKnockdownIfChanged(state);
                // A handler wrote a newer state, which applied itself (health lays a stunned Downed body back down).
                if (_presentation != state)
                {
                    return;
                }

                _timeline.ServerPresentation(state, _knockdownPush);
            }

            ApplyPresentation(state, applyImpulse);
        }

        private void NotifyKnockdownIfChanged(BodyPresentationState state)
        {
            bool nextKnocked = state.IsRagdolled();
            bool nextDowned = state == BodyPresentationState.Downed;

            // Leave the old state before entering the new one, so the body state machine ends on the right state.
            if (_lastNotifiedDowned && !nextDowned)
            {
                _lastNotifiedDowned = false;
                OnDownedChanged?.Invoke(false);
            }

            if (_lastNotifiedKnockedDown != nextKnocked)
            {
                _lastNotifiedKnockedDown = nextKnocked;
                OnKnockdownChanged?.Invoke(nextKnocked);
            }

            if (!_lastNotifiedDowned && nextDowned)
            {
                _lastNotifiedDowned = true;
                OnDownedChanged?.Invoke(true);
            }
        }
        
        /// <summary>
        /// Permanent knockdown for death. Thin wrapper over <see cref="ServerSetPresentation"/>. A standing body killed by a hit
        /// from <paramref name="hitFrom"/> is thrown away from it, as a knockdown is.
        /// </summary>
        [Server]
        public void ServerDeathRagdoll(Vector3? hitFrom = null, HumanBodyBones? hitBone = null)
        {
            if (_presentation == BodyPresentationState.Locomotion)
            {
                NotePush(hitFrom, hitBone, brace: false);
            }

            ServerSetPresentation(BodyPresentationState.Dead);
        }

        /// <summary>
        /// Knockdown that does not expire until Recover(). Safe to call from server code
        /// (admin). Clients can't request a knockdown (networking §2).
        /// </summary>
        [Server]
        public void ServerKnockdownTimeless()
        {
            ServerSetPresentation(BodyPresentationState.Collapsed);
        }

        /// <summary>Knockdown the character for some time.</summary>
        [Server]
        public void ServerKnockdown(float seconds)
        {
            ServerSetPresentation(BodyPresentationState.Collapsed, timed: true, addSeconds: seconds);
        }

        /// <summary>
        /// Timed knockdown that keeps the longer of the current and the new time instead of stacking,
        /// so repeated hits keep a body down without chaining it there. An untimed collapse stays untimed, except the ragdoll fall
        /// into Downed: a stun ends it with its own timed knockdown, as on a body already lying Downed.
        /// </summary>
        /// <param name="hitBone">The bone the hit landed on, if known: that part is knocked along the hit.</param>
        /// <param name="brace">
        /// A shove: a conscious body standing on its feet throws its arms out toward the fall. Never for a body already down.
        /// </param>
        [Server]
        public void ServerKnockdownAtLeast(float seconds, Vector3? hitFrom = null, HumanBodyBones? hitBone = null, bool brace = false)
        {
            if (!IsKnockedDown || IsRagdollingIntoDowned)
            {
                NotePush(hitFrom, hitBone, brace && _presentation == BodyPresentationState.Locomotion && _currentState == RagdollState.Walking);
                ServerKnockdown(seconds);
            }
            else if (_isKnockdownTimed)
            {
                _knockdownTimer = Mathf.Max(_knockdownTimer, seconds);
            }
        }

        /// <summary>Server: what the next ragdoll start pushes with (<see cref="ApplyPresentation"/>).</summary>
        private void NotePush(Vector3? hitFrom, HumanBodyBones? hitBone, bool brace)
        {
            _knockdownPush = hitFrom.HasValue ? HitDirectionCode.Encode(transform.position, transform.rotation, hitFrom.Value) : HitDirectionCode.Unknown;
            _pushFrom = hitFrom;
            _pushBone = hitFrom.HasValue ? hitBone : null;
            _pushBrace = brace;
        }

        /// <summary>
        /// Which way the noted hit pushes, in 3D: from where it came from to the chest, so its height counts. Falls back to the
        /// flat direction the presentation event carries.
        /// </summary>
        private Vector3? PushImpact()
        {
            if (_pushFrom.HasValue)
            {
                Transform chest = _animator != null && _animator.isHuman ? _animator.GetBoneTransform(HumanBodyBones.Chest) : null;
                Vector3 target = chest != null ? chest.position : _hips.position;
                Vector3 away = target - _pushFrom.Value;
                if (away.sqrMagnitude > 1e-6f)
                {
                    return away.normalized;
                }
            }

            return HitDirectionCode.TryGetPush(_knockdownPush, transform.rotation, out Vector3 flat) ? flat : null;
        }

        private void EnsureAnimatorCached()
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }

            if (_humanoidLivingController == null)
            {
                _humanoidLivingController = GetComponent<HumanoidLivingController>();
            }

            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }
        }

        /// <param name="snap">Late join: already lying, so skip the fall and the blend.</param>
        private void ApplyPresentation(BodyPresentationState state, bool applyImpulse, bool snap = false)
        {
            ServerWakeRagdoll();
            EnsureAnimatorCached();
            CacheRagdollParts();
            // Prefab may ship disabled; Update/AlignToHips must run on all peers while down.
            enabled = true;

            if (!state.IsRagdolled())
            {
                _pushed = false;
                if (_deathRagdoll)
                {
                    return;
                }

                if (state == BodyPresentationState.Downed)
                {
                    EnterDowned(snap);
                    return;
                }

                if (_inDownedPose && _currentState == RagdollState.Walking)
                {
                    StandUpFromDownedPose();
                    return;
                }

                if (_currentState == RagdollState.Ragdoll
                    || _currentState == RagdollState.BonesReset
                    || _currentState == RagdollState.StandingUp)
                {
                    BonesReset();
                }
                else
                {
                    EnableAnimationDrivers();
                    ToggleController(true);
                    ToggleAnimator(true);
                    ToggleKinematic(true);
                    _currentState = RagdollState.Walking;
                }

                return;
            }

            // Collapsed or Dead
            if (state == BodyPresentationState.Dead)
            {
                _deathRagdoll = true;
                _isKnockdownTimed = false;
            }

            ApplyCollapseVisuals();

            if (applyImpulse && IsRagdollPhysicsAuthority() && !_pushed)
            {
                _pushed = true;
                Vector3 movement = _humanoidLivingController != null ? _humanoidLivingController.TargetMovement : Vector3.zero;
                Vector3? impact = PushImpact();
                KnockdownPush.Apply(_ragdollParts, _hips, movement, impact, topple: _pushBrace);
                _toppleSnapLeft = _pushBrace ? KnockdownPush.ToppleSnapSeconds : 0f;
                if (impact.HasValue)
                {
                    RagdollLimbImpact.Apply(_animator, impact.Value);
                    if (_pushBone.HasValue)
                    {
                        RagdollLimbImpact.ApplyAtBone(_animator, _pushBone.Value, impact.Value);
                    }
                }

                if (_pushBrace)
                {
                    Vector3 fall = impact ?? movement;
                    fall.y = 0f;
                    // Half the shoves fold at the knees, half go over straight (the owner, 2026-12-15: "both, randomize it").
                    _muscles.Activate(brace: true, RagdollMuscles.SideOf(fall.sqrMagnitude > 1e-6f ? fall : transform.forward, transform.rotation),
                        plank: UnityEngine.Random.value < PlankShare);
                }
            }

            _pushFrom = null;
            _pushBone = null;
            _pushBrace = false;
        }

        private void DisableAnimationDrivers()
        {
            if (TryGetComponent(out AnimationOrchestrator orchestrator))
            {
                orchestrator.SetPosingSuppressed(true);
                orchestrator.enabled = false;
            }

            if (TryGetComponent(out HumanoidBodyStateMachine bodyState))
            {
                bodyState.enabled = false;
            }
        }

        private void EnableAnimationDrivers()
        {
            if (_deathRagdoll)
            {
                return;
            }

            if (TryGetComponent(out AnimationOrchestrator orchestrator))
            {
                orchestrator.SetPosingSuppressed(false);
                orchestrator.enabled = true;
            }

            if (TryGetComponent(out HumanoidBodyStateMachine bodyState))
            {
                bodyState.enabled = true;
            }
        }

        /// <summary>Force collapsed pose. Called only from <see cref="ApplyPresentation"/>.</summary>
        private void ApplyCollapseVisuals()
        {
            EnsureAnimatorCached();
            CacheRagdollParts();
            bool starting = _currentState != RagdollState.Ragdoll;
            _currentState = RagdollState.Ragdoll;
            _inDownedPose = false;
            ToggleController(false);
            ToggleAnimator(false);
            DisableAnimationDrivers();
            // Clients stay kinematic while BodyTimeline writes the received pose: a dual write twitches.
            ToggleKinematic(!IsRagdollPhysicsAuthority());
            UpdateRagdollGravity();
            if (starting && IsRagdollPhysicsAuthority())
            {
                _muscles.Activate();
            }
        }

        /// <summary>
        /// Who runs non-kinematic ragdoll physics and sends the pose (<see cref="BodyTimeline"/>): the server, for every body,
        /// living or dead, owned or not (Documents/architecture/systems/body-network.md Phase 5). Every client, the
        /// owner too, shows the pose it receives on kinematic bones. The body drag pushes on the same peer.
        /// </summary>
        public bool IsRagdollPhysicsAuthority() => IsServerInitialized;

        /// <summary>
        /// Server: a ragdoll that has come to rest (<see cref="RagdollMuscles.IsResting"/>, its bones kinematic) goes back under
        /// physics. Anything that pushes a lying body calls this first; a physics object hitting one of its parts does too
        /// (<see cref="RagdollPart"/>).
        /// </summary>
        public void ServerWakeRagdoll()
        {
            if (IsRagdollPhysicsAuthority())
            {
                _muscles.Wake();
            }
        }

        /// <summary>True while the bones are a ragdoll on this peer: from the collapse until the get-up's blend starts.</summary>
        public bool IsRagdollPhase => _currentState == RagdollState.Ragdoll;

        private void RagdollBehavior()
        {
            if (!IsRagdollPhysicsAuthority())
            {
                return;
            }

            UpdateRagdollGravity();
            if (_hipsBody == null)
            {
                _hips.TryGetComponent(out _hipsBody);
            }

            _muscles.Tick(Time.deltaTime, _hipsBody != null ? _hipsBody.linearVelocity.magnitude : 0f);
            AlignToHips();
            if (_downedFall.Settle(_hips, Time.deltaTime))
            {
                ServerSetPresentation(BodyPresentationState.Downed);
            }
        }
        private bool HasFloorSupport()
        {
            Vector3 position = _hips != null ? _hips.position : transform.position;
            HumanoidSupportState support = HumanoidSpaceSupport.GetSupportAt(position);
            if (support != HumanoidSupportState.Unknown)
            {
                return support == HumanoidSupportState.Supported;
            }

            // Pure-client occupancy can lag behind the floor mesh. An already-floating body
            // must retain zero gravity until support is confirmed, including after death.
            if (TryGetComponent(out HumanoidBodyStateMachine bodyState) && bodyState.Snapshot.IsFloating)
            {
                return false;
            }

            return HumanoidSpaceSupport.TryGetFloorBelow(position, out _);
        }

        /// <summary>A wind/blast knockdown stands up on the deck or floats up over open space (<see cref="ZeroGravityRules.WindKnockdownRecovery"/>).</summary>
        private bool MayRecoverFromKnockdown() => !_windKnockdown || ZeroGravityRules.WindKnockdownRecovery(
            HumanoidSpaceSupport.GetSupportAt(_hips != null ? _hips.position : transform.position)) != KnockdownRecovery.Wait;

        private void UpdateRagdollGravity()
        {
            if (!IsRagdollPhysicsAuthority())
            {
                return;
            }

            bool useGravity = HasFloorSupport();
            foreach (Transform part in _ragdollParts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (body.useGravity && !useGravity && !body.isKinematic)
                {
                    // Do not carry deck-settling fall speed into planar space float.
                    Vector3 velocity = body.linearVelocity;
                    velocity.y = 0f;
                    body.linearVelocity = velocity;
                }

                // Only on a change; a resting body wakes for it (the deck went from under it, or came back).
                if (body.useGravity != useGravity)
                {
                    _muscles.Wake();
                    body.useGravity = useGravity;
                }
            }
        }

        /// <summary>
        /// Keeps the root under the ragdoll: its x and z are the hips', its y the floor's. It does not turn the root
        /// (<see cref="TurnToHips"/>): other peers interpolate the root and the bones apart, so a turn undone by the hips
        /// the same frame swings the whole body there.
        /// </summary>
        private void AlignToHips()
        {
            Vector3 originalHipsPosition = _hips.position;
            Vector3 newPosition = _hips.position;
            // Get the lowest position
            Vector3 previousRootPosition = _character.position;
            if (HasFloorSupport())
            {
                if (HumanoidSpaceSupport.TryGetFloorBelow(_hips.position, out RaycastHit hitInfo))
                {
                    newPosition.y = hitInfo.point.y + AlignmentYDelta;
                }
                else
                {
                    // Support is known but the ray missed. Never lift the root to the hips' height:
                    // that would leave a body about a metre above the deck after it recovers, with
                    // nothing pulling it back down.
                    newPosition.y = previousRootPosition.y;
                }
            }
            // A settled body is already there: moving the root moves every bone and wakes the ragdoll, which then never sleeps.
            if ((newPosition - previousRootPosition).sqrMagnitude < RootFollowEpsilon * RootFollowEpsilon)
            {
                return;
            }

            _character.position = newPosition;
            _hips.position = originalHipsPosition;
        }

        /// <summary>Turns the root about Y to face along the lying hips, for the get-up, keeping the bones where they are.</summary>
        private void TurnToHips()
        {
            Vector3 desiredDirection = _hips.up * (IsHipsFacingDown() ? 1 : -1);
            desiredDirection.y = 0;
            desiredDirection.Normalize();
            Quaternion originalHipsRotation = _hips.rotation;
            Vector3 rotationDifference = Quaternion.FromToRotation(transform.forward, desiredDirection).eulerAngles;
            // Make sure that rotation is only around Y axis
            rotationDifference.x = 0;
            rotationDifference.z = 0;
            transform.rotation *= Quaternion.Euler(rotationDifference);
            _hips.rotation = originalHipsRotation;
        }
        /// <summary>Switch to BonesReset state and prepare for BonesResetBehavior</summary>
        /// <param name="intoDowned">Blend into the Downed clip's first frame and stay down, instead of standing up.</param>
        private void BonesReset(bool intoDowned = false)
        {
            if (_deathRagdoll)
            {
                return;
            }

            _currentState = RagdollState.BonesReset;
            _blendIntoDowned = intoDowned;
            Rigidbody hipsBody = _hips.GetComponent<Rigidbody>();
            _recoveryDrift = hipsBody != null && !hipsBody.isKinematic && !HasFloorSupport() ? hipsBody.linearVelocity : Vector3.zero;

            ToggleKinematic(true);

            // Every peer blends its own bones: they are kinematic everywhere now, and observers hold the
            // last ragdoll pose BodyTimeline showed. Without this an observer cut from the ragdoll to the clip.
            TurnToHips();
            _getUp = GetUpAnimation.For(IsHipsFacingDown());
            // Downed turns the root so the lying frame's head points where the body's head does: a roll, not a spin.
            _poseBlend.Begin(_animator, _armatureRoot, _hips, _character,
                intoDowned ? ChooseDownedTarget() : _getUp.StateName, intoDowned ? DownedAnimation.Layer : 0, turnToMatch: intoDowned);
            if (!intoDowned)
            {
                StandUpClearance.ClearRoot(_poseBlend, _characterController, _character, _hips);
            }
        }

        private bool IsHipsFacingDown() => _hips.forward.y < 0;
        /// <summary>
        /// Interpolate bones between their lates ragdoll transform and their transform at the first frame of StandUp animation
        /// </summary>
        private void BonesResetBehavior()
        {
            if (!_poseBlend.Tick(Time.deltaTime, GetUpAnimation.BlendInSeconds))
            {
                return;
            }

            if (_blendIntoDowned)
            {
                PlayDownedPose(DownedAnimation.CrawlState);
                return;
            }

            StandUp();
        }
        /// <summary>End the BonesReset state and start StandUp animation</summary>
        private void StandUp()
        {
            _currentState = RagdollState.StandingUp;
            ToggleAnimator(true);
            // Standing up out of Downed: the lying clip's override layer must not hold the body down.
            SetDownedLayerWeight(0f);
            _animator.Play(_getUp.StateName, 0, 0);
            _standUpPlayFrame = Time.frameCount;
        }
        /// <summary>
        /// Hold control until the clip reaches <see cref="GetUpAnimation.BlendOutStart"/>. From there the
        /// Animator blends into locomotion over the rest of the clip, so a held direction walks out of it.
        /// </summary>
        private void StandingUpBehavior()
        {
            if (Time.frameCount == _standUpPlayFrame)
            {
                return;
            }

            AnimatorStateInfo state = _animator.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName(_getUp.StateName)
                || state.normalizedTime >= GetUpAnimation.BlendOutStart
                || _animator.IsInTransition(0))
            {
                Walk();
            }
        }
        /// <summary>Switch state to Walking</summary>
        private void Walk()
        {
            _currentState = RagdollState.Walking;
            ToggleController(true);
            EnableAnimationDrivers();
            // Over open space the ragdoll's drift becomes the coast (M15 R2); the owner gets it, and the root, by the reconcile.
            if (IsServerInitialized && _humanoidLivingController != null && _recoveryDrift != Vector3.zero)
                _humanoidLivingController.ServerAddCoastImpulse(_recoveryDrift);
            _recoveryDrift = Vector3.zero;
        }

        [Server]
        public void ServerRecover()
        {
            ServerSetPresentation(BodyPresentationState.Locomotion);
        }
        
		/// <summary>Switch isKinematic for each ragdoll part</summary>
		private void ToggleKinematic(bool isKinematic)
		{
            if (_ragdollParts == null)
            {
                return;
            }

			foreach (Transform part in _ragdollParts)
			{
				part.GetComponent<Rigidbody>().isKinematic = isKinematic;
			}
		}
        private void ToggleController(bool enable)
        {
            if (_humanoidLivingController != null)
            {
                _humanoidLivingController.enabled = enable;
            }

            if (_characterController != null)
            {
                // Non-owners must keep CC off so the body's timeline can drive the server transform.
                // Enabling CC on remotes leaves them stuck at spawn for proximity (doors, etc.).
                _characterController.enabled = enable && IsOwner;
            }
        }
        private void ToggleAnimator(bool enable)
        {
            if (_animator == null)
            {
                _animator = GetComponent<Animator>();
            }

            // Speed=0 prevents animator from choosing Walking animations after enabling it
            if (!enable && _animator != null)
            {
                _animator.SetFloat(Animations.Humanoid.MovementSpeed, 0);
            }

            if (_animator != null)
            {
                _animator.enabled = enable;
            }
        }
    }
}
