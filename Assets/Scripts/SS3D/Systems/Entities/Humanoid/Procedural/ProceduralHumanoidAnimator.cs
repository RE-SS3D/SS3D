#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Animates the SS3D humanoid with no clips: a stance key pose (cross-faded between the combat stances), a gait
    /// planned against the real floor, two-bone leg IK, a moving posture, pelvis and spine motion, arm swing, an aim
    /// layer (torso, pistol grip, head) and a stabilised head, written to the bones in LateUpdate.
    /// It reads how the root moves, so whatever moves the root (the player controller, network interpolation, the
    /// viewer's driver) drives it, plus <see cref="BodyState"/> and <see cref="Combat"/>. On its own it disables the
    /// Animator on its object while enabled; after <see cref="RunOverAnimator"/> the Animator keeps evaluating under it.
    /// This class holds the settings and the order of the frame (<see cref="Tick"/>); each layer is a class of its own,
    /// which keeps its own state and is handed what the layers share (<see cref="ProceduralFrame"/>).
    /// </summary>
    /// <remarks>
    /// Add it before the Animator first evaluates: the rig's hinge axes are taken from the model's rest (T) pose.
    /// Effort: Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </remarks>
    [DisallowMultipleComponent]
    // After the Animator and HumanoidIkController (0), before HumanoidReachIk (20), which reaches over the procedural pose.
    [DefaultExecutionOrder(10)]
    public sealed partial class ProceduralHumanoidAnimator : MonoBehaviour
    {
        /// <summary>How far a jetpack lifts the body off the deck, metres; without one, only the bob does (<see cref="FloatBob"/>).</summary>
        private const float JetpackHeight = 0.3f;

        [SerializeField] private HumanoidKeyPoseLibrary _poseLibrary;
        [SerializeField] private HumanoidActionLibrary _actionLibrary;
        [SerializeField] private string _stancePose = HumanoidKeyPoseLibrary.IdlePose;
        [SerializeField] private GaitSettings _gait = new();
        [SerializeField] private ProceduralBodySettings _body = new();
        [SerializeField] private LayerMask _groundMask = Physics.DefaultRaycastLayers;
        [SerializeField] private bool _debugDraw = true;

        private readonly ProceduralFrame _frame = new();
        private readonly StanceMixer _stances = new();
        private readonly LimpModel _limp = new();
        private readonly HurtingOverlay _hurting = new();
        private readonly ActionPlayer _actions = new();
        private readonly LegPoser _legs = new();
        private readonly PelvisPoser _pelvis = new();
        private readonly TorsoPoser _torso = new();
        private readonly ArmPoser _arms = new();
        private readonly AimLayer _aim = new();
        private readonly LookLayer _look = new();
        private readonly ThrowTwistLayer _throwTwist = new();
        private readonly Recoil _recoil = new();
        private readonly HitReactions _reactions = new();
        private readonly BlowLayers _blows = new();
        private readonly FloorLayer _floor = new();
        private readonly SeatLayer _seat = new();
        private readonly ClimbLayer _climb = new();
        private readonly FloatPose _float = new();
        /// <summary>The body floated last frame: landing plants the feet afresh on the deck.</summary>
        private bool _floatedLastFrame;
        /// <summary>The body sat last frame: leaving the seat plants the feet afresh on the floor.</summary>
        private bool _satLastFrame;
        private readonly TurnLeanLayer _turnLean = new();
        private string _previewPose;
        private string _rigError;
        private Animator _animator;
        /// <summary>The Animator this body stopped, until it gives it back.</summary>
        private BodyAnimator _stoppedAnimator;
        private GroundProbe _probe;
        /// <summary>Time since the last full pose.</summary>
        private float _unposedSeconds;
        /// <summary>
        /// Where this body's pose times fall within an interval, 0 to 1: a different one for each body, so bodies posing at
        /// one rate do so in different frames, however they started.
        /// </summary>
        private float _stagger;
        private static int Bodies;
        /// <summary>The interval (<see cref="SlotNow"/>) the last full pose was in.</summary>
        private long _posedSlot;

        /// <summary>Raised once the body has its pose for the frame (end of LateUpdate): what rides on the bones can follow it.</summary>
        public event System.Action OnPosed;

        /// <summary>
        /// A foot came down at the end of a step (<see cref="FootState.Landed"/>), raised as the gait plans the frame: the
        /// footfall's sound and anything else that lands with the foot. Not raised when the feet are placed afresh.
        /// </summary>
        public event System.Action<FootState> FootLanded;

        /// <summary>The foot planner; null until the animator has a rig and a stance.</summary>
        public GaitGenerator Gait => _frame.Gait;

        public ProceduralRig Rig => _frame.Rig;

        /// <summary>Smoothed planar velocity of the root, m/s.</summary>
        public Vector3 Velocity => _frame.Motion.Velocity;

        /// <summary>How far the body is into a combat stance, 0 to 1.</summary>
        public float CombatBlend => _stances.CombatBlend;

        /// <summary>How far an action, a readied throw or a held loop has this arm, 0 to 1: a swing takes only the arm that swings.</summary>
        public float ArmTaken(bool left) => Mathf.Max(left ? _actions.LeftArmOwnership : _actions.RightArmOwnership, _actions.Loop.Weight);

        /// <summary>How far a throw, or the body readied for one, has the throwing arm, 0 to 1: the held item sits in its throw grip by this much.</summary>
        public float ThrowWeight => _actions.Throw.Weight;

        /// <summary>How far the throw (or its ready) is from above the head rather than from below the waist, 0 (below) to 1 (above).</summary>
        public float ThrowOverFraction => _actions.Throw.OverFraction;

        public bool DebugDraw
        {
            get => _debugDraw;
            set => _debugDraw = value;
        }

        public GaitSettings GaitSettings => _gait;

        public ProceduralBodySettings BodySettings => _body;

        public HumanoidActionLibrary ActionLibrary => _actionLibrary;

        /// <summary>What the foot and floor probes stand on. In the game it leaves out the bodies' own colliders.</summary>
        public LayerMask GroundMask
        {
            get => _groundMask;
            set => _groundMask = value;
        }

        /// <summary>Why the animator is not running, or null when it is.</summary>
        public string Problem => Rig == null ? _rigError : _stances.Standing == null ? $"No '{_stancePose}' pose in the library." : null;

        /// <summary>The stance, hands and aim. Set it every frame (the viewer) or whenever the game's snapshot changes.</summary>
        public ProceduralCombatState Combat
        {
            get => _frame.Combat;
            set => _frame.Combat = value;
        }

        /// <summary>The combat state the held gun is posed in: the aimed one, also while the aim eases out (<see cref="AimLayer.GunHold"/>).</summary>
        public ProceduralCombatState GunHold => _aim.GunHold(_frame);

        /// <summary>The limp, the injuries and the wave. Set it every frame (the viewer) or whenever the game's snapshot changes.</summary>
        public ProceduralBodyState BodyState
        {
            get => _frame.State;
            set => _frame.State = value;
        }

        /// <summary>
        /// Debug: a key pose name to show as authored, with every layer off (null for the live animation). The root may
        /// keep moving; the feet re-plant when the preview ends.
        /// </summary>
        public string PreviewPose
        {
            get => _previewPose;
            set => _previewPose = value;
        }

        /// <summary>
        /// Seconds between full poses (<see cref="ProceduralDetail"/>); frames in between hold the last pose, carried by the
        /// root. 0 poses every frame. A body on the floor always poses afresh.
        /// </summary>
        public float UpdateInterval { get; set; }

        /// <summary>This frame showed the last pose again instead of posing afresh (<see cref="UpdateInterval"/>).</summary>
        public bool HeldPoseThisFrame { get; private set; }

        /// <summary>
        /// Asked before this frame's LateUpdate: whether it will pose afresh, as things stand. What only feeds the pose can
        /// wait for those frames.
        /// </summary>
        public bool PosesNext => !Holds();

        /// <summary>Whether the fingers are posed; far and unseen bodies skip them.</summary>
        public bool Fingers
        {
            get => _frame.Fingers;
            set => _frame.Fingers = value;
        }

        private bool CanHoldPose => _frame.Bones.HasFinalPose && _floor.Timeline.Phase == ProceduralFloorPhase.None
            // A body just knocked down is not on the floor path yet: holding its standing pose would yank its ragdoll upright.
            && _frame.State.Presentation == ProceduralPresentation.Standing
            && string.IsNullOrEmpty(_previewPose)
            // Easing into or out of a seat or a float, a climb and a drop change every frame.
            && !_seat.Moving && !_float.Moving && !_climb.Active;

        /// <summary>
        /// Everything a body takes from the game's settings asset: the tunables, the pose and action libraries, and what its feet stand
        /// on. The game's bodies and the viewer's are both set up here, so what is tuned in the viewer is what a round shows.
        /// </summary>
        public void SetUp(ProceduralAnimationSettings settings)
        {
            UseSettings(settings.Gait, settings.Body);
            Configure(settings.KeyPoses, settings.Actions);
            GroundMask = ProceduralGameBody.GroundMask;
        }

        /// <summary>
        /// Takes these tunables (a body built at runtime shares the game's, so edits show on every body). Call before the body
        /// first poses.
        /// </summary>
        public void UseSettings(GaitSettings gait, ProceduralBodySettings body)
        {
            _gait = gait;
            _body = body;
            _stances.Invalidate();
        }

        /// <summary>Sets the pose library (for bodies built at runtime) and re-reads the stance.</summary>
        public void Configure(HumanoidKeyPoseLibrary library)
        {
            _poseLibrary = library;
            _stances.Invalidate();
            _frame.Motion.Forget();
        }

        /// <summary>Sets both libraries (for bodies built at runtime) and re-reads the stance.</summary>
        public void Configure(HumanoidKeyPoseLibrary library, HumanoidActionLibrary actions)
        {
            Configure(library);
            _actionLibrary = actions;
            RefreshActions();
        }

        /// <summary>Measures the key poses again (after the library's poses were captured or replaced).</summary>
        public void RefreshPoses()
        {
            Rig?.ForgetPoses();
            _stances.RefreshPoses();
        }

        /// <summary>Prepares the actions again (after the library's actions were captured or replaced); stops the playing one.</summary>
        public void RefreshActions()
        {
            _frame.Prepared.Clear();
            _actions.Stop();
            _hurting.Forget();
        }

        /// <summary>
        /// The game's procedural body (Phase 5, decision 48): the Animator keeps evaluating underneath as the game's timing
        /// source, and this body draws over all of it in LateUpdate. Call right after adding the component; the rig was read from
        /// the pose the bones held then, so put them at rest first (<c>Animator.WriteDefaultValues</c>).
        /// </summary>
        public void RunOverAnimator()
        {
            _frame.OverAnimator = true;
            ReleaseAnimator();
        }

        /// <summary>
        /// The moving grid under the body took it along (<see cref="GridRider.Carried"/>). Everything the body keeps in world terms
        /// goes with it, or it reads the grid's speed as its own: it ran on the spot aboard a flying shuttle (owner, 2026-12-27).
        /// </summary>
        public void Carry(GridShift shift)
        {
            _frame.Motion.Carry(shift);
            _frame.Gait?.Carry(shift);
            _frame.Bones.Carry(shift);
            _pelvis.Carry(shift);
            _torso.Carry(shift);
            _aim.Carry(shift);
            _actions.Carry(shift);
            _floor.Carry(shift);
            _seat.Carry(shift);
            _climb.Carry(shift);
            _turnLean.Carry(shift);
        }

        /// <summary>Advances the body by <paramref name="dt"/> seconds and poses it: LateUpdate calls it with the frame's time, tests step it.</summary>
        public void Tick(float dt)
        {
            ReadSettings();
            // A character's height scales the armature (it can arrive after the body does): the stance's measures follow it.
            if (Rig != null && Rig.RefreshBodyScale() && _stances.Standing != null)
            {
                MeasureStance();
            }

            if (dt <= 0f || !EnsureStance())
            {
                return;
            }

            if (TryShowPreviewPose())
            {
                return;
            }

            // The order matters: each step reads what the ones before it wrote, to the bones or to the frame.
            UpdateState(dt);
            // A ragdoll's bones belong to physics, so in the game this body only reads them. Writing them back, even
            // unchanged, moves every rigidbody to the written pose each frame: the ragdoll flickers and jams.
            if (_frame.OverAnimator && _floor.Timeline.Phase == ProceduralFloorPhase.Ragdolled)
            {
                _float.Forget();
                _blows.Forget();
                _climb.Forget();
                _frame.Bones.Record(Rig);
                OnPosed?.Invoke();
                return;
            }

            PoseStance(dt);
            StepGait(dt);
            PoseBody(dt);
            PoseOverBody(dt);
            _blows.Posed(_frame, _actions, dt);
            _frame.Bones.Record(Rig);
            OnPosed?.Invoke();

            if (_debugDraw)
            {
                DrawDebug();
            }
        }

        private void Awake()
        {
            _probe = ProbeGround;
            // Steps of the golden ratio spread any number of bodies evenly.
            _stagger = Mathf.Repeat(Bodies++ * 0.618034f, 1f);
            _animator = GetComponent<Animator>();
            DisableAnimator();
            _frame.Root = transform;
            if (!ProceduralRig.TryCreate(transform, out ProceduralRig rig, out _rigError))
            {
                UnityEngine.Debug.LogWarning($"[ProceduralHumanoidAnimator] {_rigError}", this);
            }

            _frame.Rig = rig;
        }

        private void OnEnable()
        {
            DisableAnimator();
            _frame.Motion.Forget();
        }

        private void OnDisable()
        {
            _blows.Forget();
            ReleaseAnimator();
        }

        private void LateUpdate()
        {
            try
            {
                PoseThisFrame();
            }
            catch (System.Exception exception) when (exception is MissingReferenceException or System.NullReferenceException
                && _frame.Rig?.FirstDestroyedBone() is string destroyed)
            {
                // One error naming what went, not one a frame: the body goes back to its Animator.
                UnityEngine.Debug.LogError($"[ProceduralHumanoidAnimator] {name} lost '{destroyed}', which the rig bound when it "
                    + $"was built; the body goes back to its Animator. {exception.GetType().Name}: {exception.Message}", this);
                enabled = false;
            }
        }

        private void PoseThisFrame()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Pose.Auto();
            _unposedSeconds += Time.deltaTime;
            HeldPoseThisFrame = Holds();
            if (HeldPoseThisFrame)
            {
                HoldPose();
                return;
            }

            _posedSlot = SlotNow();
            Tick(_unposedSeconds);
            _unposedSeconds = 0f;
        }

        /// <summary>Takes what was posed over this frame's pose (the hold poses) into the pose shown again between full ones.</summary>
        public void RecordPose() => _frame.Bones.Record(Rig);

        /// <summary>For whatever lays the hold poses over this body, after them (<see cref="BlowLayers.SettleOverHolds"/>); true when the pose is to be recorded.</summary>
        public bool SettleArmsOverHolds() => _blows.SettleOverHolds(_frame, _actions);

        /// <summary>
        /// The other hand reaches the held item's second grip again: for after the arm that holds the item was turned once the
        /// arms were posed (the item's arm turns), which moved the item and its grip with it. Not recorded; the caller records
        /// the pose when it has finished.
        /// </summary>
        public void ReachSecondaryGrip() => _aim.ReachSecondaryAgain(_frame);

        /// <summary>
        /// With two guns aimed at once, once their hands are posed: the hand turns until its gun's muzzle points at the aim again
        /// (<see cref="AimLayer.ReaimGunHand"/>). <paramref name="item"/> is the gun when it does not follow the hand by itself.
        /// </summary>
        public void ReaimGunHand(bool left, Transform muzzle, Transform item, float weight) => _aim.ReaimGunHand(_frame, left, muzzle, item, weight);

        /// <summary>
        /// Moves a world pose as the shot's kick moved the gun hand this frame, for a gun placed from the body instead of hung
        /// from that hand (<see cref="Recoil.Carry"/>).
        /// </summary>
        public void CarryByShotKick(ref Vector3 position, ref Quaternion rotation) => _recoil.Carry(Rig.Chest, ref position, ref rotation);

        /// <summary>The free hand takes a pistol's magazine out and pulls its slide back in a reload (<see cref="PistolReloadHand"/>); false when it does not.</summary>
        public bool PoseReloadHand(Hands hands) => PistolReloadHand.Pose(_frame, hands);

        private bool Holds() => UpdateInterval > 0f && SlotNow() == _posedSlot && CanHoldPose;

        /// <summary>
        /// Time cut into intervals, each body's shifted by its stagger: a body poses in the first frame of each. Counting
        /// from the clock rather than from the last pose keeps bodies apart and holds the rate at any frame rate.
        /// </summary>
        private long SlotNow() => UpdateInterval > 0f ? (long)System.Math.Floor((Time.timeAsDouble / UpdateInterval) + _stagger) : 0L;

        private void DisableAnimator()
        {
            if (_frame.OverAnimator)
            {
                return;
            }

            if (_animator != null && _animator.enabled)
            {
                _stoppedAnimator = BodyAnimator.Of(_animator);
                _stoppedAnimator.SuppressPosing(BodyAnimator.Suppression.DrawnProcedurally, true);
            }
        }

        private void ReleaseAnimator()
        {
            if (_stoppedAnimator != null && _animator != null)
            {
                _stoppedAnimator.SuppressPosing(BodyAnimator.Suppression.DrawnProcedurally, false);
            }

            _stoppedAnimator = null;
        }

        /// <summary>Writes the last full pose again, over whatever the Animator wrote this frame.</summary>
        private void HoldPose()
        {
            _frame.Bones.Hold(transform, Rig);
            OnPosed?.Invoke();
        }

        /// <summary>Hands this frame's settings to the layers.</summary>
        private void ReadSettings()
        {
            _frame.Body = _body;
            _frame.ActionLibrary = _actionLibrary;
            _frame.GroundMask = _groundMask;
            _stances.Use(_poseLibrary, _stancePose);
        }

        private bool EnsureStance()
        {
            if (Rig == null)
            {
                return false;
            }

            if (_stances.Standing != null)
            {
                return true;
            }

            if (!_stances.TryReadStanding())
            {
                return false;
            }

            MeasureStance();
            return true;
        }

        /// <summary>Reads the standing stance's feet, head and width in root space, then plants the feet.</summary>
        private void MeasureStance()
        {
            _frame.Measure = _stances.Restart(_frame);
            _frame.Gait = new GaitGenerator(_gait, _frame.Measure.Left.AnkleRoot, _frame.Measure.Right.AnkleRoot);
            _frame.Gait.Reset(transform.position, transform.eulerAngles.y, _probe);
            _frame.Blends.PlaceFloor(transform.position.y);
            _frame.Motion.Forget();
            ResetSecondaryMotion();
        }

        private bool TryShowPreviewPose()
        {
            if (string.IsNullOrEmpty(_previewPose) || _poseLibrary == null || !_poseLibrary.TryGet(_previewPose, out HumanoidKeyPose pose))
            {
                return false;
            }

            Rig.ApplyPose(pose);
            // The body was not walked while it held the pose: re-plant the feet under it when the preview ends.
            _frame.Motion.Forget();
            return true;
        }

        /// <summary>
        /// What the body is doing this frame: how the root moved, the floor states, the stance and the injuries, and the hits,
        /// actions and loops that start, run or stop.
        /// </summary>
        private void UpdateState(float dt)
        {
            if (_climb.TakesDrop(_frame, dt, out GridShift drop)) Carry(drop);
            TrackRoot(dt);
            LeaveSeatOnFloor();
            if (_floor.Update(_frame, dt))
            {
                StandAtRoot();
            }

            _stances.Update(_frame, dt);
            _aim.UpdateBlends(_frame, _stances.PistolCaptured, dt);
            _limp.Update(_frame, _stances, dt);
            if (_reactions.Update(_frame, _probe, dt))
            {
                _actions.CutOff();
            }

            bool onFloor = _floor.Timeline.Phase != ProceduralFloorPhase.None;
            _limp.UpdateWave(_frame, _actions, onFloor);
            _actions.Update(_frame, onFloor, dt);
            _blows.Update(_frame, _actions, TargetPullOff, dt);
        }

        /// <summary>Writes the pose the body starts from: the stance, the upper-body action and the hurting overlay.</summary>
        private void PoseStance(float dt)
        {
            _stances.Apply(_frame, _limp.InjuredBlend, dt);
            _actions.ApplyPose(_frame, _stances.Standing);
            _hurting.Apply(_frame, dt);
        }

        /// <summary>Plans this frame's steps, then reads how far into the walk the body is and the floor it stands on.</summary>
        private void StepGait(float dt)
        {
            bool floating = _frame.State.Floating;
            if (_floatedLastFrame && !floating)
            {
                _frame.Gait.Reset(transform.position, transform.eulerAngles.y, _probe);
            }

            _floatedLastFrame = floating;
            if (floating)
            {
                _frame.Gait.Hover(transform.position, transform.eulerAngles.y, _frame.State.Hovering ? JetpackHeight : 0f);
            }
            else
            {
                _frame.Gait.Tick(new GaitInput
                {
                    RootPosition = transform.position,
                    RootYaw = transform.eulerAngles.y,
                    Velocity = _frame.Motion.Velocity,
                    YawRate = _frame.Motion.YawRate,
                    VelocityTurnRate = _frame.Motion.VelocityTurnRate,
                    IntendedVelocity = _frame.State.IntendedVelocity,
                    HasIntent = _frame.State.HasIntent,
                    DeltaTime = dt,
                    LimpFoot = _frame.LimpSign,
                    Limp = _limp.Amount,
                    LeftStretched = _legs.LeftStretched,
                    RightStretched = _legs.RightStretched,
                }, _probe);
                RaiseLanding(_frame.Gait.Left);
                RaiseLanding(_frame.Gait.Right);
            }

            _frame.Blends.Update(_frame, _gait, _limp.Amount, _stances.CombatBlend, _limp.InjuredBlend, dt, _stances.CycleShare);
            _frame.Blends.TrackFloor(_frame, dt);
        }

        private void RaiseLanding(FootState foot)
        {
            if (foot.Landed)
            {
                FootLanded?.Invoke(foot);
            }
        }

        /// <summary>The body over the feet: foot targets, pelvis, spine, legs and arms.</summary>
        private void PoseBody(float dt)
        {
            _float.KeepStance(_frame);
            _legs.PlaceFeet(_frame, _limp);
            _frame.Blends.AdvanceIdle(dt);
            float pelvisYaw = _pelvis.Place(_frame, _stances, _limp, _legs, dt);
            _actions.Throw.ShiftPelvis(_frame);
            _reactions.ShiftPelvis(_frame);
            _blows.ShiftPelvis(_frame);
            _torso.Track(_frame, dt);
            // A throw, or its ready, aims the torso itself, as an aim does (Harm without a gun too): no turn toward the walk then.
            _torso.UpdateTurnLead(_frame, Mathf.Max(Mathf.Max(_stances.CombatBlend, _aim.Blend), _actions.Throw.Weight), dt);
            _torso.BendSpine(_frame, _limp, pelvisYaw);
            Vector3 step = _actions.Throw.StepOffset(_frame, out bool leftSteps);
            _legs.Nudge(leftSteps, step);
            _actions.Step.Apply(_frame, _legs);
            _legs.Solve(_frame);
            // An empty hand reaching for an interaction is open (the owner, 2026-12-12: a shove pushes with an open hand, not
            // a fist): Harm curls the active hand (StanceMixer's grip curl), and an action's arm takes that curl in full.
            float openHand = _actions.Kind == ProceduralAction.Interact && _frame.Combat.ArmHold == ArmHoldPose.Default
                ? _actions.Ownership
                : 0f;
            _arms.Pose(_frame, _stances, _actions.LeftArmOwnership, _actions.RightArmOwnership, openHand, dt);
            _float.Apply(_frame, dt);
        }

        /// <summary>
        /// Everything laid over the walking body: the aim, the actions, the head, the kicks and hits, the floor pose and the
        /// turn lean.
        /// </summary>
        private void PoseOverBody(float dt)
        {
            _seat.Pose(_frame, _actions, _aim.GunHold(_frame), _stances.CombatBlend, dt);
            bool seated = _seat.Active;
            _aim.Apply(_frame, _stances.PistolCaptured, _actions.Ownership, Mathf.Max(_actions.SwingAimAside, _actions.Throw.Weight), dt);
            _throwTwist.Apply(_frame, _actions, dt);
            _blows.LeanIn(_frame);
            _actions.Throw.Apply(_frame);
            if (!TargetPullOff)
            {
                _actions.Strike.Apply(_frame, _actions, dt);
            }

            _actions.ApplyWholeBody(_frame, reach: !TargetPullOff);
            _actions.HandOver.Apply(_frame, _actions.Ownership > 0f, dt);

            // The look twists the torso before the head is stabilised, so the head rides the twist level, then turns it.
            _look.Track(_frame, _aim.Blend, _actions.WholeBodyWeight, dt);
            _torso.StabilizeHead(_frame, _actions.WholeBodyWeight, Mathf.Max(_stances.CombatBlend, _aim.Blend));
            _aim.LookAtAim(_frame, _actions.WholeBodyWeight, dt);
            _look.TurnHead(_frame);
            _actions.ApplyHead(_frame);
            _recoil.Apply(_frame, dt);
            _blows.ThrowBack(_frame);
            _seat.HoldHandles(_frame);
            // Seated, a hit tips the body after the seat has eased it (owner, 2026-12-15: a hit sitter showed nothing).
            if (!seated) _reactions.Apply(_frame);

            _floor.Apply(_frame, dt);
            _seat.Carry(_frame, dt);
            _climb.Apply(_frame, dt);
            if (seated) _reactions.Apply(_frame);

            _reactions.Touch.Apply(_frame, _actions.Ownership);
            _turnLean.Apply(_frame, _floor.Timeline.Phase == ProceduralFloorPhase.None && !_seat.Active && !_climb.Climbs, dt);
        }

        private void TrackRoot(float dt)
        {
            Vector3 position = transform.position;
            float yaw = transform.eulerAngles.y;
            if (_frame.Motion.Track(position, yaw, dt))
            {
                return;
            }

            // The first frame, or the root was placed here: the body stands here at once.
            _frame.Blends.PlaceFloor(position.y);
            _frame.Gait.Reset(position, yaw, _probe);
            ResetSecondaryMotion();
        }

        /// <summary>
        /// Out of a seat, the feet stand on the floor at once. A get-up moves the root, which plants them (<see cref="TrackRoot"/>),
        /// but a seat destroyed under the body doesn't, and the gait plants a foot again only when it steps: the feet stayed on
        /// the chair that was gone, and the body stood half a metre up in the air (owner, 2026-12-15).
        /// </summary>
        private void LeaveSeatOnFloor()
        {
            bool sits = _frame.State.Seated;
            if (_satLastFrame && !sits)
            {
                _frame.Blends.PlaceFloor(transform.position.y);
                _frame.Gait.Reset(transform.position, transform.eulerAngles.y, _probe);
            }

            _satLastFrame = sits;
        }

        /// <summary>
        /// A get-up starts: the stance it ends in stands at the root, unseen, its feet planted and its springs settled, so the feet
        /// and hands the get-up reaches for stay where they are.
        /// </summary>
        private void StandAtRoot()
        {
            float yaw = transform.eulerAngles.y;
            _frame.Gait.Reset(transform.position, yaw, _probe);
            _frame.Blends.PlaceFloor(transform.position.y);
            Vector3 hips = transform.position + (transform.rotation * _frame.Measure.HipsPosition);
            _torso.Reset(yaw, hips);
            _pelvis.Reset(yaw, hips.y);
            _arms.Reset();
        }

        /// <summary>Settles every spring where the body is now (first frame, teleports).</summary>
        private void ResetSecondaryMotion()
        {
            float yaw = transform.eulerAngles.y;
            Vector3 hips = Rig.Hips.position;
            _torso.Reset(yaw, hips);
            _pelvis.Reset(yaw, hips.y);
            _arms.Reset();
        }

        private bool ProbeGround(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            // From a step above the body's floor, not above the foot spot: a table or chair seat under the spot is no ground.
            return FootGroundProbe.Probe(point, transform.position.y, _body.FootStepUp, _groundMask, out groundPoint, out groundNormal);
        }

        private void DrawDebug()
        {
            _legs.DrawDebug(_frame);
            ProceduralDebugLines.Cross(Rig.Hips.position, 0.06f, Color.cyan);
            Vector3 root = transform.position + (Vector3.up * 0.01f);
            ProceduralDebugLines.Add(root, root + (_frame.Motion.Velocity * 0.5f), Color.white);
            _aim.DrawDebug(_frame);
            _actions.Reach.DrawDebug(_frame, _actions);
            _actions.Strike.DrawDebug(_frame, _actions);
        }
    }
}
