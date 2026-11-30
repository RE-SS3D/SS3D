using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Animates the SS3D humanoid with no clips: a stance key pose (cross-faded between the combat stances), a gait
    /// planned against the real floor, two-bone leg IK, a moving posture, pelvis and spine motion, arm swing, an aim
    /// layer (torso, pistol grip, head) and a stabilised head, written to the bones in LateUpdate.
    /// It reads only how the root moves, so whatever moves the root (the player controller, network interpolation,
    /// the viewer's driver) drives it. Disables the Animator on its object while enabled.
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
        private const float TeleportDistance = 2f;
        /// <summary>
        /// A root moving across the floor faster than this in one frame was placed, not walked (a teleport, a respawn, a network snap):
        /// the feet re-plant under it instead of the gait reading a burst of speed.
        /// </summary>
        private const float TeleportSpeed = 12f;
        private const float ProbeHeight = 0.9f;

        [SerializeField] private HumanoidKeyPoseLibrary _poseLibrary;
        [SerializeField] private string _stancePose = HumanoidKeyPoseLibrary.IdlePose;
        [SerializeField] private GaitSettings _gait = new();
        [SerializeField] private ProceduralBodySettings _body = new();
        [SerializeField] private LayerMask _groundMask = Physics.DefaultRaycastLayers;
        [SerializeField] private bool _debugDraw = true;

        private ProceduralRig _rig;
        private bool _overAnimator;
        private float _coverWeight = 1f;
        private readonly AnimatorUnderlay _underlay = new();
        /// <summary>
        /// The game's turn lean (decision 45): it replaces the body's own lean into acceleration and bank into turns, and its lean
        /// with speed stays off, since the moving posture leans the walk and the run.
        /// </summary>
        private readonly TurnLeanModel _turnLean = new() { PitchPerSpeed = 0f };
        private Vector3 _turnLeanLastRoot;
        private string _rigError;
        private GaitGenerator _gaitGenerator;
        private HumanoidKeyPose _stance;
        private Animator _animator;
        private bool _disabledAnimator;
        private GroundProbe _probe;

        private FootPose _leftPose;
        private FootPose _rightPose;

        private bool _hasLastRoot;
        private Vector3 _lastRootPosition;
        private float _lastRootYaw;
        private Vector3 _velocity;
        private Vector3 _velocitySmoothing;
        private float _yawRate;
        private float _yawRateSmoothing;
        /// <summary>How fast the way the root travels is turning, degrees per second: its path's curve, whatever it faces.</summary>
        private float _velocityTurnRate;
        private float _velocityTurnSmoothing;
        private float _forwardAcceleration;
        private float _accelerationSmoothing;
        private float _moveBlend;
        private float _moveBlendSmoothing;
        private float _lean;
        private float _leanSmoothing;
        private SpinePosture _posture;
        private float _squareUp;
        private float _bank;
        private float _bankSmoothing;
        private float _smoothedFloorY;
        private float _floorYSmoothing;
        private float _reachDrop;
        private float _reachDropSmoothing;
        private SecondOrderFloat _armSwing;
        private SecondOrderFloat _elbowLeft;
        private SecondOrderFloat _elbowRight;
        private SecondOrderFloat _wristLeft;
        private SecondOrderFloat _wristRight;
        private SecondOrderVector _torsoFollow;
        private SecondOrderFloat _hipsWeight;
        private Vector3 _torsoLag;
        /// <summary>How far the upper body looks into the turn ahead of the hips, degrees (positive right).</summary>
        private float _turnLead;
        private float _turnLeadSmoothing;
        private float _idleTime;

        /// <summary>The foot planner; null until the animator has a rig and a stance.</summary>
        public GaitGenerator Gait => _gaitGenerator;

        public ProceduralRig Rig => _rig;

        /// <summary>Smoothed planar velocity of the root, m/s.</summary>
        public Vector3 Velocity => _velocity;

        public bool DebugDraw
        {
            get => _debugDraw;
            set => _debugDraw = value;
        }

        public GaitSettings GaitSettings => _gait;

        public ProceduralBodySettings BodySettings => _body;

        /// <summary>Raised once the body has its pose for the frame (end of LateUpdate): what rides on the bones can follow it.</summary>
        public event System.Action Posed;

        /// <summary>What the foot and floor probes stand on. In the game it leaves out the bodies' own colliders.</summary>
        public LayerMask GroundMask
        {
            get => _groundMask;
            set => _groundMask = value;
        }

        /// <summary>Why the animator is not running, or null when it is.</summary>
        public string Problem => _rig == null ? _rigError : _stance == null ? $"No '{_stancePose}' pose in the library." : null;

        /// <summary>Sets the pose library (for bodies built at runtime) and re-reads the stance.</summary>
        public void Configure(HumanoidKeyPoseLibrary library)
        {
            _poseLibrary = library;
            _stance = null;
            _hasLastRoot = false;
        }

        private void Awake()
        {
            _probe = ProbeGround;
            _animator = GetComponent<Animator>();
            DisableAnimator();
            if (!ProceduralRig.TryCreate(transform, out _rig, out _rigError))
            {
                UnityEngine.Debug.LogWarning($"[ProceduralHumanoidAnimator] {_rigError}", this);
            }
        }

        private void OnEnable()
        {
            DisableAnimator();
            _hasLastRoot = false;
        }

        private void OnDisable()
        {
            if (_disabledAnimator && _animator != null)
            {
                _animator.enabled = true;
            }

            _disabledAnimator = false;
        }

        /// <summary>
        /// The game's procedural body (Phase 5, decision 48): the Animator keeps evaluating underneath as the game's timing
        /// source, and this body draws over it in LateUpdate, laying the Animator's pose back over what it does not cover
        /// (<see cref="CoverWeight"/>). Call right after adding the component; the rig was read from the pose the bones held
        /// then, so put them at rest first (<c>Animator.WriteDefaultValues</c>).
        /// </summary>
        public void RunOverAnimator()
        {
            _overAnimator = true;
            if (_disabledAnimator && _animator != null)
            {
                _animator.enabled = true;
            }

            _disabledAnimator = false;
        }

        /// <summary>
        /// Over the Animator: how much of the body this one draws (1: all of it; 0: the Animator's pose shows). The game's
        /// bridge lowers it for states the procedural body does not cover yet.
        /// </summary>
        public float CoverWeight
        {
            get => _coverWeight;
            set => _coverWeight = Mathf.Clamp01(value);
        }

        private void DisableAnimator()
        {
            if (_overAnimator)
            {
                return;
            }

            if (_animator != null && _animator.enabled)
            {
                _animator.enabled = false;
                _disabledAnimator = true;
            }
        }

        private void LateUpdate()
        {
            Tick(Time.deltaTime);
        }

        /// <summary>Advances the body by <paramref name="dt"/> seconds and poses it: LateUpdate calls it with the frame's time, tests step it.</summary>
        public void Tick(float dt)
        {
            // A character's height scales the armature (it can arrive after the body does): the stance's measures follow it.
            if (_rig != null && _rig.RefreshBodyScale() && _stance != null)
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

            bool underlay = _overAnimator && _coverWeight < 0.999f;
            if (underlay)
            {
                // The Animator wrote this frame's pose before LateUpdate: keep it for what this body does not cover.
                EnsureBones();
                _underlay.Capture(_wholeBodyBones, _rig.Hips);
            }

            TrackRoot(dt);
            UpdateFloor(dt);
            UpdateStance(dt);
            UpdateInjuries(dt);
            UpdateReactions();
            UpdateWave();
            UpdateAction(dt);
            ApplyStancePose(dt);
            ApplyActionPose();
            ApplyHurtingOverlay(dt);
            _gaitGenerator.Tick(new GaitInput
            {
                RootPosition = transform.position,
                RootYaw = transform.eulerAngles.y,
                Velocity = _velocity,
                YawRate = _yawRate,
                VelocityTurnRate = _velocityTurnRate,
                IntendedVelocity = _bodyState.IntendedVelocity,
                HasIntent = _bodyState.HasIntent,
                DeltaTime = dt,
                LimpFoot = LimpSign,
                Limp = _limp,
            }, _probe);

            UpdateBlends(dt);
            TrackFloor(dt);
            ComputeFootPose(_gaitGenerator.Left, _measure.Left, ref _leftPose, dt);
            ComputeFootPose(_gaitGenerator.Right, _measure.Right, ref _rightPose, dt);
            _idleTime += dt;
            float pelvisYaw = PlacePelvis(dt);
            TrackTorso(dt);
            UpdateTurnLead(dt);
            BendSpine(pelvisYaw);
            SolveLeg(_rig.LegLeft, _rig.ToesLeft, _gaitGenerator.Left, _measure.Left, ref _leftPose);
            SolveLeg(_rig.LegRight, _rig.ToesRight, _gaitGenerator.Right, _measure.Right, ref _rightPose);
            PoseArms(dt);
            ApplyAim(dt);
            ApplyThrowTwist(dt);
            ApplyStrikePull();
            ApplyWholeBodyPose();
            ApplyReach();
            StabilizeHead();
            LookAtAim();
            ApplyRecoil(dt);
            ApplyReactions(dt);
            ApplyFloorPose(dt);
            ApplyTurnLean(dt);
            if (underlay)
            {
                _underlay.Blend(1f - _coverWeight);
            }

            RecordFinalPose();
            Posed?.Invoke();

            if (_debugDraw)
            {
                DrawDebug();
            }
        }

        private bool EnsureStance()
        {
            if (_rig == null)
            {
                return false;
            }

            if (_stance != null)
            {
                return true;
            }

            if (_poseLibrary == null || !_poseLibrary.TryGet(_stancePose, out _stance))
            {
                return false;
            }

            MeasureStance();
            return true;
        }

        /// <summary>Reads the standing stance's feet, head and width in root space, then plants the feet.</summary>
        private void MeasureStance()
        {
            RefreshPoses();
            _stanceFrom = _stance;
            _stanceTo = _stance;
            _stanceBlend = 1f;
            _measure = MeasurePose(_stance);

            _gaitGenerator = new GaitGenerator(_gait, _measure.Left.AnkleRoot, _measure.Right.AnkleRoot);
            _gaitGenerator.Reset(transform.position, transform.eulerAngles.y, _probe);
            _smoothedFloorY = transform.position.y;
            _hasLastRoot = false;
            ResetSecondaryMotion();
        }

        /// <summary>How far a left and right pair of joints is turned from the root's facing, degrees about up (+ turns right).</summary>
        private float AcrossYaw(Transform left, Transform right)
        {
            Vector3 across = _rig.ToRootSpace(right.position) - _rig.ToRootSpace(left.position);
            return Mathf.Atan2(-across.z, across.x) * Mathf.Rad2Deg;
        }

        /// <summary>How far an upper arm hangs forward of plumb in the root's frame, degrees.</summary>
        private float HangAngle(TwoBoneChain arm)
        {
            Vector3 down = _rig.ToRootSpace(arm.Lower.position) - _rig.ToRootSpace(arm.Upper.position);
            return Mathf.Atan2(down.z, -down.y) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Banks into turns and pitches into starts and stops (the game's <c>HumanoidTurnLean</c>, decision 45): the whole skeleton
        /// rotated about the feet after the pose. On the floor it settles and nothing is applied.
        /// </summary>
        private void ApplyTurnLean(float dt)
        {
            if ((transform.position - _turnLeanLastRoot).sqrMagnitude > 1f)
            {
                // A teleport (a restart, a respawn) is no acceleration.
                _turnLean.Reset();
            }

            _turnLeanLastRoot = transform.position;
            _turnLean.Step(transform.position, transform.forward, dt);
            if (_floorPhase != ProceduralFloorPhase.None)
            {
                _turnLean.Settle();
                return;
            }

            Quaternion lean = transform.rotation * Quaternion.Euler(_turnLean.Pitch, 0f, _turnLean.Roll) * Quaternion.Inverse(transform.rotation);
            Vector3 pivot = transform.position;
            _rig.Hips.SetPositionAndRotation(pivot + (lean * (_rig.Hips.position - pivot)), lean * _rig.Hips.rotation);
        }

        /// <summary>Settles every spring where the body is now (first frame, teleports).</summary>
        private void ResetSecondaryMotion()
        {
            _armSwing.Reset(0f);
            _elbowLeft.Reset(0f);
            _elbowRight.Reset(0f);
            _wristLeft.Reset(0f);
            _wristRight.Reset(0f);
            _torsoFollow.Reset(_rig.Hips.position);
            _hipsWeight.Reset(_rig.Hips.position.y);
            _torsoLag = Vector3.zero;
        }

        private void TrackRoot(float dt)
        {
            Vector3 position = transform.position;
            float yaw = transform.eulerAngles.y;
            // Across the floor only: the controller drops the root a whole stair step in one frame.
            Vector3 step = position - _lastRootPosition;
            float moved = new Vector2(step.x, step.z).magnitude;
            if (!_hasLastRoot || step.magnitude > TeleportDistance || moved > TeleportSpeed * dt)
            {
                _hasLastRoot = true;
                _lastRootPosition = position;
                _lastRootYaw = yaw;
                _velocity = Vector3.zero;
                _yawRate = 0f;
                _velocityTurnRate = 0f;
                _smoothedFloorY = position.y;
                _gaitGenerator.Reset(position, yaw, _probe);
                ResetSecondaryMotion();
                return;
            }

            Vector3 rawVelocity = (position - _lastRootPosition) / dt;
            rawVelocity.y = 0f;
            Vector3 previousVelocity = _velocity;
            _velocity = Vector3.SmoothDamp(_velocity, rawVelocity, ref _velocitySmoothing, 0.05f, Mathf.Infinity, dt);
            float rawTurn = previousVelocity.sqrMagnitude > 0.09f && _velocity.sqrMagnitude > 0.09f
                ? Vector3.SignedAngle(previousVelocity, _velocity, Vector3.up) / dt
                : 0f;
            _velocityTurnRate = Mathf.SmoothDamp(_velocityTurnRate, rawTurn, ref _velocityTurnSmoothing, 0.1f, Mathf.Infinity, dt);
            float rawYawRate = Mathf.DeltaAngle(_lastRootYaw, yaw) / dt;
            _yawRate = Mathf.SmoothDamp(_yawRate, rawYawRate, ref _yawRateSmoothing, 0.08f, Mathf.Infinity, dt);

            float rawAcceleration = Vector3.Dot((_velocity - previousVelocity) / dt, transform.forward);
            _forwardAcceleration = Mathf.SmoothDamp(_forwardAcceleration, rawAcceleration, ref _accelerationSmoothing, 0.15f, Mathf.Infinity, dt);

            _lastRootPosition = position;
            _lastRootYaw = yaw;
        }

        private void UpdateBlends(float dt)
        {
            float speed = _gaitGenerator.Speed;
            // A limping body walks slower (health's movement multiplier, down to 0.35 at a disabled leg) and is fully walking
            // sooner, as the game's blend tree goes by its gait input, not its speed.
            float fullMove = _gait.WalkSpeed * 0.6f * Mathf.Lerp(1f, _body.LimpSlowestShare, _limp);
            float targetMove = _gaitGenerator.IsMoving ? Mathf.InverseLerp(_gait.MoveThreshold, Mathf.Max(_gait.MoveThreshold + 0.05f, fullMove), speed) : 0f;
            _moveBlend = Mathf.SmoothDamp(_moveBlend, targetMove, ref _moveBlendSmoothing, 0.12f, Mathf.Infinity, dt);

            float runBlend = _gaitGenerator.RunBlend;
            _posture = SpinePosture.Lerp(_body.WalkPosture, _body.RunPosture, runBlend).Scaled(_moveBlend);
            // Combat stances and the Injured stance keep their own twist and shape (their walking poses are captured); the
            // walking posture is a healthy Peaceful one.
            float peaceful = 1f - Mathf.Max(_combatBlend, _injuredBlend);
            _posture = _posture.Scaled(peaceful);
            _squareUp = _moveBlend * _body.SquareUpWhileMoving * peaceful;
            // The game's turn lean (ApplyTurnLean) leans into acceleration and banks into turns now (decision 45): these stay at rest.
            float targetLean = 0f;
            _lean = Mathf.SmoothDamp(_lean, targetLean, ref _leanSmoothing, _body.LeanSmoothing, Mathf.Infinity, dt);

            float targetBank = 0f;
            _bank = Mathf.SmoothDamp(_bank, targetBank, ref _bankSmoothing, _body.LeanSmoothing, Mathf.Infinity, dt);
        }

        /// <summary>
        /// The floor the hips stand on: between the feet's floor heights, so on stairs the hips rise and fall with
        /// the steps rather than with the root, which jumps a whole step at a time.
        /// </summary>
        private void TrackFloor(float dt)
        {
            float left = _gaitGenerator.Left.Point.y;
            float right = _gaitGenerator.Right.Point.y;
            float floor = Mathf.Lerp((left + right) * 0.5f, Mathf.Max(left, right), _body.FloorHighFootBias);
            _smoothedFloorY = Mathf.SmoothDamp(_smoothedFloorY, floor, ref _floorYSmoothing, _body.FloorHeightSmoothing, Mathf.Infinity, dt);
        }

        /// <summary>Foot pitch and ankle target for this frame, before the pelvis is placed.</summary>
        private void ComputeFootPose(FootState foot, FootGeometry geometry, ref FootPose pose, float dt)
        {
            float runBlend = _gaitGenerator.RunBlend;
            float heelStrike = Mathf.Lerp(_body.WalkHeelStrike, _body.RunHeelStrike, runBlend);
            if (foot.IsSwinging && !pose.WasSwinging)
            {
                pose.LiftoffPitch = pose.Pitch;
            }

            pose.WasSwinging = foot.IsSwinging;
            float pitch;
            if (foot.IsSwinging)
            {
                float t = foot.SwingProgress;
                float strike = foot.IsGaitStep ? heelStrike * SmoothStep(0.55f, 1f, t) : 0f;
                pitch = Mathf.Lerp(pose.LiftoffPitch, 0f, SmoothStep(0f, 0.35f, t)) + strike;
            }
            else
            {
                float settle = foot.IsGaitStep ? 1f - SmoothStep(0f, _body.HeelStrikeSettle, foot.PlantedTime) : 0f;
                pitch = heelStrike * settle;

                // Heel lifts as the foot trails the body (toe-off).
                Vector3 behind = transform.position - foot.Point;
                behind.y = 0f;
                float trailing = Vector3.Dot(behind, _velocity.sqrMagnitude > 0.01f ? _velocity.normalized : transform.forward);
                float lift = Mathf.Max(0f, trailing - _body.HeelLiftDeadZone) * _body.HeelLiftPerMetre * _moveBlend;
                pitch -= Mathf.Min(lift, _body.MaxHeelLift);
                pitch += LimpFootPitch(foot);
            }

            pose.Pitch = pitch;
            pose.Frame = Quaternion.FromToRotation(Vector3.up, foot.Normal) * Quaternion.Euler(0f, foot.Yaw, 0f);
            pose.Ground = foot.Point + (Vector3.up * (foot.Lift + LimpHover(foot)));
            pose.Ankle = geometry.AnkleAt(pose.Ground, pose.Frame, pitch);
        }

        /// <summary>Places and turns the hips; returns the pelvis yaw so the spine can counter it.</summary>
        private float PlacePelvis(float dt)
        {
            GaitGenerator gait = _gaitGenerator;
            float runBlend = gait.RunBlend;
            float midStance = 1f - (gait.DutyFactor * 0.5f);
            float stepWave = Mathf.Cos(2f * Mathf.PI * 2f * (gait.Phase - midStance));
            float strideWave = Mathf.Cos(2f * Mathf.PI * (gait.Phase - midStance));

            float crouch = _moveBlend * Mathf.Lerp(_body.WalkCrouch, _body.RunCrouch, runBlend);
            float bob = _moveBlend * Mathf.Lerp(_body.WalkBob, -_body.RunBob, runBlend) * stepWave;
            float sway = -_moveBlend * Mathf.Lerp(_body.WalkSway, _body.RunSway, runBlend) * strideWave;

            Vector3 forward = transform.forward;
            Vector3 right = transform.right;
            float leftAhead = Vector3.Dot(gait.Left.Point - transform.position, forward);
            float rightAhead = Vector3.Dot(gait.Right.Point - transform.position, forward);
            // A staggered stance (a fighting stance's lead foot) already turns its hips: only stagger beyond the
            // stance's own turns the pelvis.
            float stanceStagger = (_measure.Left.AnkleRoot.z - _measure.Right.AnkleRoot.z) * (1f - _moveBlend);
            float yaw = Mathf.Clamp((leftAhead - rightAhead - stanceStagger) * _body.PelvisYawPerMetre, -_body.MaxPelvisYaw, _body.MaxPelvisYaw);
            float roll = _body.PelvisRoll * (SwingArc(gait.Left) - SwingArc(gait.Right));
            // The hips turn partway toward where the feet face, so in a turn they trail behind the planted feet.
            float feetYaw = Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.LerpAngle(gait.Left.Yaw, gait.Right.Yaw, 0.5f));
            yaw += Mathf.Clamp(feetYaw * _body.PelvisFollowFeet, -_body.MaxPelvisFollowFeet, _body.MaxPelvisFollowFeet);

            // Standing: a slow shift of weight from foot to foot; the unweighted side's hip drops.
            float idle = 1f - _moveBlend;
            float idleWave = Mathf.Sin(2f * Mathf.PI * _body.IdleSwayRate * _idleTime);
            sway += idle * _body.IdleSway * idleWave;
            roll += idle * _body.IdleSwayRoll * idleWave;

            // The stance pose's hips (with its walking poses mixed in as the body moves).
            Vector3 hipsRoot = _poseHipsPosition + new Vector3(sway, bob - crouch + LimpHipsLift(), _injuredHipsShift);
            Vector3 hips = transform.TransformPoint(hipsRoot);
            hips.y += _smoothedFloorY - transform.position.y;

            // Sink the hips when a leading foot would be out of reach (a trailing one lifts its heel instead).
            float drop = Mathf.Max(
                RequiredDrop(hips, _rig.LegLeft, _leftPose.Ankle, forward),
                RequiredDrop(hips, _rig.LegRight, _rightPose.Ankle, forward));
            _reachDrop = Mathf.SmoothDamp(_reachDrop, Mathf.Min(drop, 0.25f), ref _reachDropSmoothing, 0.04f, Mathf.Infinity, dt);
            hips.y -= _reachDrop;
            // Weight: the spring may dip below what the legs need (the knees give), never rise above it.
            hips.y = Mathf.Min(_hipsWeight.Update(hips.y, dt, _body.HipsWeightSpring), hips.y);

            Quaternion rotation = Quaternion.AngleAxis(yaw - (_measure.PelvisYaw * _squareUp), Vector3.up)
                * Quaternion.AngleAxis(roll + (_bank * 0.5f), forward)
                * Quaternion.AngleAxis((_lean * 0.3f) + _posture.Hips, right)
                * transform.rotation * _poseHipsRotation;
            _rig.Hips.SetPositionAndRotation(hips, rotation);
            return yaw;
        }

        /// <summary>How far the hips must sink for a leg to reach <paramref name="ankle"/> (0 when it already can).</summary>
        private float RequiredDrop(Vector3 hips, TwoBoneChain leg, Vector3 ankle, Vector3 forward)
        {
            // Thigh joint as it will sit once the hips move (the pose keeps it fixed relative to the hips).
            Vector3 thigh = hips + (leg.Upper.position - _rig.Hips.position);
            Vector3 offset = ankle - thigh;
            if (Vector3.Dot(offset, forward) < 0f)
            {
                return 0f;
            }

            float reach = leg.Length * _body.MaxLegExtension;
            Vector3 planar = new(offset.x, 0f, offset.z);
            float planarSq = planar.sqrMagnitude;
            if (planarSq >= reach * reach)
            {
                return 0.25f;
            }

            float allowedHeight = Mathf.Sqrt((reach * reach) - planarSq);
            return Mathf.Max(0f, -offset.y - allowedHeight);
        }

        /// <summary>
        /// The upper body as a mass on a spring above the hips: it trails their bob, sway and changes of speed, and
        /// the spine bends by how far it trails.
        /// </summary>
        private void TrackTorso(float dt)
        {
            Vector3 hips = _rig.Hips.position;
            Vector3 follow = _torsoFollow.Update(hips, dt, _body.TorsoSpring);
            _torsoLag = Quaternion.Inverse(transform.rotation) * (follow - hips);
        }

        private void BendSpine(float pelvisYaw)
        {
            Vector3 forward = transform.forward;
            Vector3 right = transform.right;
            // Counters the hips' stride turn, and takes back the share of the stance's twist the hips no longer hold.
            float counterYaw = (-pelvisYaw * _body.ChestCounterYaw) + ((_measure.PelvisYaw - _measure.ShoulderYaw) * _squareUp);
            float roll = _body.PelvisRoll * (SwingArc(_gaitGenerator.Left) - SwingArc(_gaitGenerator.Right));

            float max = _body.MaxTorsoFollow;
            float followPitch = Mathf.Clamp((_torsoLag.y * _body.TorsoFlexPerMetre) + (_torsoLag.z * _body.TorsoTiltPerMetre), -max, max);
            float followRoll = Mathf.Clamp(-_torsoLag.x * _body.TorsoSideBendPerMetre, -max, max);
            float breath = Mathf.Sin(2f * Mathf.PI * _body.BreathRate * _idleTime) * Mathf.Lerp(1f, 0.4f, _moveBlend);
            float pitch = _lean * 0.35f;
            float bend = (_bank * 0.25f) + (followRoll * 0.5f) + LimpLean();

            _rig.Spine.rotation = Quaternion.AngleAxis((counterYaw * 0.4f) + (_turnLead * _body.TurnLeadSpine), Vector3.up)
                * Quaternion.AngleAxis((-roll * 0.6f) + bend, forward)
                * Quaternion.AngleAxis(pitch + _posture.Spine + (followPitch * 0.4f), right)
                * _rig.Spine.rotation;
            _rig.Chest.rotation = Quaternion.AngleAxis((counterYaw * 0.6f) + (_turnLead * _body.TurnLeadChest), Vector3.up)
                * Quaternion.AngleAxis((-roll * 0.4f) + bend, forward)
                * Quaternion.AngleAxis(pitch + _posture.Chest + (followPitch * 0.6f) - (breath * _body.BreathChestPitch), right)
                * _rig.Chest.rotation;
            _rig.Neck.rotation = Quaternion.AngleAxis(_turnLead * _body.TurnLeadNeck, Vector3.up)
                * Quaternion.AngleAxis(_posture.Neck, right)
                * _rig.Neck.rotation;
        }

        /// <summary>
        /// Where the upper body looks into a turn: on the owner toward where the input means to go, elsewhere where the body
        /// will face <see cref="ProceduralBodySettings.TurnLeadSeconds"/> ahead; eased, and none in a combat stance.
        /// </summary>
        private void UpdateTurnLead(float dt)
        {
            Vector3 intended = new(_bodyState.IntendedVelocity.x, 0f, _bodyState.IntendedVelocity.z);
            float target = _bodyState.HasIntent && intended.sqrMagnitude > 0.04f
                ? Mathf.DeltaAngle(transform.eulerAngles.y, Quaternion.LookRotation(intended).eulerAngles.y)
                : _yawRate * _body.TurnLeadSeconds;
            target = Mathf.Clamp(target, -_body.MaxTurnLead, _body.MaxTurnLead) * (1f - _combatBlend);
            _turnLead = Mathf.SmoothDamp(_turnLead, target, ref _turnLeadSmoothing, Mathf.Max(0.01f, _body.TurnLeadSmoothing), Mathf.Infinity, dt);
        }

        private void SolveLeg(TwoBoneChain leg, Transform toes, FootState foot, FootGeometry geometry, ref FootPose pose)
        {
            // A planted foot the leg cannot reach rolls onto its ball (heel up) until it can.
            float reach = leg.Length * _body.MaxLegExtension;
            Vector3 thigh = leg.Upper.position;
            if (!foot.IsSwinging && pose.Pitch <= 0f && Vector3.Distance(thigh, pose.Ankle) > reach)
            {
                float low = pose.Pitch;
                float high = -_body.MaxHeelLift;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (low + high) * 0.5f;
                    if (Vector3.Distance(thigh, geometry.AnkleAt(pose.Ground, pose.Frame, mid)) > reach)
                    {
                        low = mid;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                pose.Pitch = high;
                pose.Ankle = geometry.AnkleAt(pose.Ground, pose.Frame, high);
            }

            // Knee toward the foot's facing, eased toward the body's. Blended as angles: a vector slerp between
            // near-opposite directions is undefined and flips the knee. A swinging foot's knee leads it, partway toward the
            // facing it lands with, and the shin follows (the owner, 2026-11-29: in quick turns the lower legs did not
            // follow the knees).
            float footYaw = foot.IsSwinging ? Mathf.LerpAngle(foot.Yaw, foot.TargetYaw, 0.5f) : foot.Yaw;
            float poleYaw = Mathf.LerpAngle(footYaw, transform.eulerAngles.y, 0.3f);
            // Natural hip rotation: the knee turns out at most HipExternalRotation and in at most HipInternalRotation from
            // the way the pelvis faces (read from the thighs, so a bladed stance counts), never twisting across the body.
            Vector3 across = _rig.LegRight.Upper.position - _rig.LegLeft.Upper.position;
            across.y = 0f;
            if (across.sqrMagnitude > 1e-6f)
            {
                float pelvisYaw = Quaternion.LookRotation(Vector3.Cross(across, Vector3.up)).eulerAngles.y;
                float side = leg == _rig.LegLeft ? -1f : 1f;
                float outward = Mathf.DeltaAngle(pelvisYaw, poleYaw) * side;
                poleYaw = pelvisYaw + (Mathf.Clamp(outward, -_body.HipInternalRotation, _body.HipExternalRotation) * side);
            }

            Vector3 pole = Quaternion.Euler(0f, poleYaw, 0f) * Vector3.forward;
            leg.Solve(pose.Ankle, pole);

            Quaternion pitchRotation = geometry.PitchRotation(pose.Frame, pose.Pitch);
            Quaternion toesFlat = pose.Frame * geometry.ToesRoot;
            leg.End.rotation = pitchRotation * pose.Frame * geometry.FootRoot;
            // Toes stay flat on the floor while the heel is up; with the toes lifted they ride the foot.
            toes.rotation = pose.Pitch < 0f ? toesFlat : pitchRotation * toesFlat;
        }

        /// <summary>
        /// Shoulders, then arms: the swing follows the legs through a spring (a little behind, overshooting at each end),
        /// the forearm trails it, and the arms spread out from the stance pose, clear of the body's sides.
        /// </summary>
        private void PoseArms(float dt)
        {
            GaitGenerator gait = _gaitGenerator;
            float runBlend = gait.RunBlend;
            Vector3 forward = transform.forward;
            float leftAhead = Vector3.Dot(gait.Left.Point - transform.position, forward);
            float rightAhead = Vector3.Dot(gait.Right.Point - transform.position, forward);
            float perMetre = Mathf.Lerp(_body.WalkArmSwingPerMetre, _body.RunArmSwingPerMetre, runBlend);
            float max = Mathf.Lerp(_body.WalkMaxArmSwing, _body.RunMaxArmSwing, runBlend);
            float target = _moveBlend * Mathf.Clamp((rightAhead - leftAhead) * perMetre, -max, max);
            float swing = _armSwing.Update(target, dt, _body.ArmSwingSpring);

            float flex = _moveBlend * Mathf.Lerp(_body.WalkElbowFlex, _body.RunElbowFlex, runBlend);
            float leftFlex = _elbowLeft.Update(flex + (Mathf.Max(0f, swing) * _body.ForwardSwingElbowFlex), dt, _body.ElbowSpring);
            float rightFlex = _elbowRight.Update(flex + (Mathf.Max(0f, -swing) * _body.ForwardSwingElbowFlex), dt, _body.ElbowSpring);
            float spread = Mathf.Lerp(_body.IdleArmSpread, Mathf.Lerp(_body.WalkArmSpread, _body.RunArmSpread, runBlend), _moveBlend);
            float flare = _moveBlend * Mathf.Lerp(_body.WalkElbowFlare, _body.RunElbowFlare, runBlend);
            // Running, each forearm comes across the body as its arm swings forward.
            float cross = _moveBlend * runBlend * _body.RunCrossBody;
            float leftCross = cross * Mathf.Clamp01(swing / Mathf.Max(1f, max));
            float rightCross = cross * Mathf.Clamp01(-swing / Mathf.Max(1f, max));

            float breath = Mathf.Sin(2f * Mathf.PI * _body.BreathRate * _idleTime) * Mathf.Lerp(1f, 0.4f, _moveBlend);
            // Moving, both arms swing about one hang, wherever the stance holds them. A chest pitched forward by the
            // posture carries them back with it, so they take that back too.
            float armHang = Mathf.Lerp(_body.WalkArmHang, _body.RunArmHang, runBlend);
            float hangLeft = (_moveBlend * (armHang - _measure.ArmHangLeft)) + _posture.ChestPitch;
            float hangRight = (_moveBlend * (armHang - _measure.ArmHangRight)) + _posture.ChestPitch;
            // An action holds the arms it plays: no walking swing on them.
            float freeLeft = _armFreeLeft * (1f - ActionOwnership);
            float freeRight = _armFreeRight * (1f - ActionOwnership);
            PoseShoulder(_rig.ShoulderLeft, swing * _body.ShoulderSwingShare * freeLeft, -breath * _body.BreathShoulderLift);
            PoseShoulder(_rig.ShoulderRight, swing * _body.ShoulderSwingShare * freeRight, breath * _body.BreathShoulderLift);
            PoseArm(_rig.ArmLeft, (swing + hangLeft) * freeLeft, Mathf.Max(0f, leftFlex) * freeLeft, -spread * freeLeft, -(flare + leftCross) * freeLeft);
            PoseArm(_rig.ArmRight, (-swing + hangRight) * freeRight, Mathf.Max(0f, rightFlex) * freeRight, spread * freeRight, (flare + rightCross) * freeRight);

            float droop = Mathf.Lerp(_body.IdleWristDroop, Mathf.Lerp(_body.WalkWristDroop, _body.RunWristDroop, runBlend), _moveBlend);
            float curl = Mathf.Lerp(_body.IdleFingerCurl, Mathf.Lerp(_body.WalkFingerCurl, _body.RunFingerCurl, runBlend), _moveBlend);
            PoseHand(_rig.ArmLeft.End, _rig.FingersLeft, swing + hangLeft, ref _wristLeft, droop * freeLeft, freeLeft,
                Mathf.Lerp(_gripCurlLeft, curl, freeLeft), dt);
            PoseHand(_rig.ArmRight.End, _rig.FingersRight, -swing + hangRight, ref _wristRight, droop * freeRight, freeRight,
                Mathf.Lerp(_gripCurlRight, curl, freeRight), dt);
        }

        /// <summary>Turns the shoulder girdle about the vertical (with the arms) and lifts it about the forward axis (breath).</summary>
        private void PoseShoulder(Transform shoulder, float yaw, float lift)
        {
            shoulder.rotation = Quaternion.AngleAxis(yaw, Vector3.up)
                * Quaternion.AngleAxis(lift, transform.forward)
                * shoulder.rotation;
        }

        /// <summary>
        /// Positive <paramref name="swing"/> carries the hand forward. Positive <paramref name="towardRight"/> turns the
        /// arm toward the body's right (outward for the right arm, inward for the left). <paramref name="roll"/> turns the
        /// arm about its own length; positive rolls a right arm inward (its bent forearm toward the body's left), so the
        /// left arm passes it negative.
        /// </summary>
        private void PoseArm(TwoBoneChain arm, float swing, float flex, float towardRight, float roll)
        {
            arm.Upper.rotation = Quaternion.AngleAxis(-swing, transform.right)
                * Quaternion.AngleAxis(towardRight, transform.forward)
                * arm.Upper.rotation;
            arm.Flex(flex);
            Vector3 along = arm.Lower.position - arm.Upper.position;
            arm.Upper.rotation = Quaternion.AngleAxis(roll, along) * arm.Upper.rotation;
        }

        /// <summary>
        /// The hand at the wrist: it hangs <paramref name="droop"/> forward of the pose's and trails the arm's swing
        /// (<paramref name="armSwing"/>, degrees forward) through a spring, by <paramref name="lagShare"/> of the lag (a
        /// gripping hand does not flop). The fingers curl <paramref name="curl"/> more at each joint.
        /// </summary>
        private void PoseHand(Transform hand, IReadOnlyList<Transform[]> fingers, float armSwing, ref SecondOrderFloat wrist,
            float droop, float lagShare, float curl, float dt)
        {
            float lag = lagShare * Mathf.Clamp(wrist.Update(armSwing, dt, _body.WristSpring) - armSwing, -_body.MaxWristLag, _body.MaxWristLag);
            hand.rotation = Quaternion.AngleAxis(-(droop + lag), transform.right) * hand.rotation;

            if (Mathf.Abs(curl) < 0.01f)
            {
                return;
            }

            for (int i = 0; i < fingers.Count; i++)
            {
                Transform[] joints = fingers[i];
                // About the finger's own bend plane, so it curls further the way the pose already bends it.
                Vector3 handDirection = joints[0].position - hand.position;
                Vector3 fingerDirection = joints[joints.Length - 1].position - joints[0].position;
                Vector3 axis = Vector3.Cross(handDirection, fingerDirection);
                if (axis.sqrMagnitude < 1e-8f)
                {
                    continue;
                }

                for (int j = 0; j < joints.Length; j++)
                {
                    joints[j].rotation = Quaternion.AngleAxis(curl, axis) * joints[j].rotation;
                }
            }
        }

        private void StabilizeHead()
        {
            // A whole-body action or loop keeps its own head (a floor bend looks down at the floor).
            float free = 1f - WholeBodyWeight;
            Quaternion level = transform.rotation * _measure.HeadRootRotation;
            _rig.Head.rotation = Quaternion.Slerp(_rig.Head.rotation, level, _body.HeadStabilization * free);
            float nod = Mathf.Clamp(_torsoLag.y * _body.HeadNodPerMetre, -4f, 4f) * free;
            _rig.Head.rotation = Quaternion.AngleAxis(nod, transform.right) * _rig.Head.rotation;
            // The head's own share of the turn lead, after the levelling (which would take half of it back).
            _rig.Head.rotation = Quaternion.AngleAxis(_turnLead * _body.TurnLeadHead * free, Vector3.up) * _rig.Head.rotation;
        }

        private static float SwingArc(FootState foot)
        {
            return foot.IsSwinging && foot.IsGaitStep ? Mathf.Sin(foot.SwingProgress * Mathf.PI) : 0f;
        }

        private static float SmoothStep(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / Mathf.Max(1e-5f, to - from));
            return t * t * (3f - (2f * t));
        }

        private bool ProbeGround(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            Vector3 origin = point + (Vector3.up * ProbeHeight);
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, ProbeHeight * 2f, _groundMask, QueryTriggerInteraction.Ignore))
            {
                groundPoint = hit.point;
                groundNormal = hit.normal;
                return true;
            }

            groundPoint = point;
            groundNormal = Vector3.up;
            return false;
        }

        private void DrawDebug()
        {
            DrawFoot(_gaitGenerator.Left, _leftPose, new Color(0.3f, 0.6f, 1f));
            DrawFoot(_gaitGenerator.Right, _rightPose, new Color(1f, 0.45f, 0.3f));
            ProceduralDebugLines.Cross(_rig.Hips.position, 0.06f, Color.cyan);
            Vector3 root = transform.position + (Vector3.up * 0.01f);
            ProceduralDebugLines.Add(root, root + (_velocity * 0.5f), Color.white);
            DrawChain(_rig.LegLeft, Color.green);
            DrawChain(_rig.LegRight, Color.green);
            DrawAimDebug();
            DrawActionDebug();
        }

        private static void DrawFoot(FootState foot, FootPose pose, Color color)
        {
            ProceduralDebugLines.Circle(foot.PlantPoint + (foot.PlantNormal * 0.005f), foot.PlantNormal, 0.05f, foot.IsSwinging ? color * 0.5f : color);
            if (foot.IsSwinging)
            {
                ProceduralDebugLines.Circle(foot.TargetPoint + (foot.TargetNormal * 0.005f), foot.TargetNormal, 0.07f, Color.yellow);
                ProceduralDebugLines.Add(pose.Ground, foot.TargetPoint, Color.yellow * 0.8f);
            }

            ProceduralDebugLines.Cross(pose.Ankle, 0.025f, color);
        }

        private static void DrawChain(TwoBoneChain chain, Color color)
        {
            ProceduralDebugLines.Add(chain.Upper.position, chain.Lower.position, color);
            ProceduralDebugLines.Add(chain.Lower.position, chain.End.position, color);
        }

        /// <summary>A foot's shape in root space, measured from the stance pose.</summary>
        private struct FootGeometry
        {
            /// <summary>Ankle position in root space.</summary>
            public Vector3 AnkleRoot;
            /// <summary>Ankle above its floor point.</summary>
            public Vector3 AnkleOffset;
            /// <summary>Ball (toe joint) contact relative to the floor point under the ankle.</summary>
            public Vector3 BallOffset;
            /// <summary>Heel contact relative to the floor point under the ankle.</summary>
            public Vector3 HeelOffset;
            public Quaternion FootRoot;
            public Quaternion ToesRoot;

            public static FootGeometry Measure(ProceduralRig rig, Transform foot, Transform toes, float heelBack)
            {
                Vector3 ankle = rig.ToRootSpace(foot.position);
                Vector3 ball = rig.ToRootSpace(toes.position);
                Vector3 toeDirection = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z).normalized;
                return new FootGeometry
                {
                    AnkleRoot = ankle,
                    AnkleOffset = new Vector3(0f, ankle.y, 0f),
                    BallOffset = new Vector3(ball.x - ankle.x, 0f, ball.z - ankle.z),
                    HeelOffset = -toeDirection * heelBack,
                    FootRoot = rig.ToRootSpace(foot.rotation),
                    ToesRoot = rig.ToRootSpace(toes.rotation),
                };
            }

            public static FootGeometry Lerp(FootGeometry a, FootGeometry b, float t)
            {
                return new FootGeometry
                {
                    AnkleRoot = Vector3.Lerp(a.AnkleRoot, b.AnkleRoot, t),
                    AnkleOffset = Vector3.Lerp(a.AnkleOffset, b.AnkleOffset, t),
                    BallOffset = Vector3.Lerp(a.BallOffset, b.BallOffset, t),
                    HeelOffset = Vector3.Lerp(a.HeelOffset, b.HeelOffset, t),
                    FootRoot = Quaternion.Slerp(a.FootRoot, b.FootRoot, t),
                    ToesRoot = Quaternion.Slerp(a.ToesRoot, b.ToesRoot, t),
                };
            }

            /// <summary>Positive pitch lifts the toes about the heel; negative lifts the heel about the ball.</summary>
            public Quaternion PitchRotation(Quaternion frame, float pitch)
            {
                return Quaternion.AngleAxis(-pitch, frame * Vector3.right);
            }

            public Vector3 AnkleAt(Vector3 ground, Quaternion frame, float pitch)
            {
                Vector3 pivot = frame * (pitch >= 0f ? HeelOffset : BallOffset);
                Vector3 ankle = frame * AnkleOffset;
                return ground + pivot + (PitchRotation(frame, pitch) * (ankle - pivot));
            }
        }

        /// <summary>This frame's foot placement (and the pitch carried into a swing at lift-off).</summary>
        private struct FootPose
        {
            public Vector3 Ground;
            public Quaternion Frame;
            public Vector3 Ankle;
            public float Pitch;
            public float LiftoffPitch;
            public bool WasSwinging;
        }
    }
}
