using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Finds the floor under a point. Returns false when there is none (the gait then keeps the root's height).</summary>
    public delegate bool GroundProbe(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal);

    /// <summary>Tunables for <see cref="GaitGenerator"/>. Speeds in m/s; stride frequency in full strides (two steps) per second.</summary>
    [Serializable]
    public sealed class GaitSettings
    {
        [Tooltip("Below this planar speed the body stands and only takes correction steps.")]
        public float MoveThreshold = 0.15f;
        [Tooltip("Speed the walk values apply at (Peaceful walk is 1.5 m/s).")]
        public float WalkSpeed = 1.5f;
        [Tooltip("Speed the run values apply at (Peaceful run is 4 m/s).")]
        public float RunSpeed = 4f;

        public float SlowStrideFrequency = 0.7f;
        public float WalkStrideFrequency = 1.1f;
        public float RunStrideFrequency = 1.7f;
        [Tooltip("Stepping sideways or backward, the stride quickens by up to this share (shorter, quicker steps): a leg "
            + "reaches much less far to the side than ahead, so a sideways stride the length of a forward one leaves the "
            + "trailing foot out of reach.")]
        public float OffAxisCadence = 0.6f;
        [Tooltip("Fraction of a stride each foot is on the floor. Above 0.5 both feet overlap (walk); below, the body flies (run).")]
        public float WalkDutyFactor = 0.56f;
        public float RunDutyFactor = 0.32f;

        [Tooltip("Half the distance between the feet across the body while moving.")]
        public float WalkHalfWidth = 0.07f;
        public float RunHalfWidth = 0.045f;
        [Tooltip("Smallest gap kept between the feet across the body, so side steps do not cross the legs.")]
        public float MinFootGap = 0.14f;
        [Tooltip("A side step pulls a landing back to its own side of the other foot by at most this much, metres. A step "
            + "that would need more (strafing faster than a shuffle keeps up) crosses over instead.")]
        public float MaxSideStepPull = 0.15f;
        [Tooltip("Turning fast (as for TurningFootTwist), a landing is pulled back to its own side by up to this much before it "
            + "crosses over: the body's frame turns under the feet, and a crossing step there reads as the legs trampling each "
            + "other (the owner, 2026-11-30).")]
        public float TurningSideStepPull = 0.4f;
        [Tooltip("A foot crossing the other lands at least this far in front of or behind it, metres, and a swing that "
            + "passes the other foot bows round it by as much, so the legs pass instead of going through each other.")]
        public float CrossOverClearance = 0.25f;
        [Tooltip("Furthest a foot lands from its hip along the ground.")]
        public float MaxStepReach = 0.62f;
        [Tooltip("How far ahead of the hip a foot lands, as a fraction of the distance the body travels while it is down. 0.5 centres the stance under the hip; less leaves room for the heel-to-toe roll.")]
        public float LeadFraction = 0.4f;
        [Tooltip("LeadFraction at run speed: running lands further ahead, so the trailing leg does not reach as far back.")]
        public float RunLeadFraction = 0.45f;

        public float WalkStepHeight = 0.08f;
        public float RunStepHeight = 0.2f;

        [Tooltip("Standing: a foot steps when it is further than this from its rest spot.")]
        public float IdleStepDistance = 0.13f;
        [Tooltip("Standing: a foot steps when it is turned further than this from the body.")]
        public float IdleStepYaw = 32f;
        public float IdleStepDuration = 0.28f;
        public float IdleStepHeight = 0.06f;
        [Tooltip("A foot stays down at least this long before a correction step.")]
        public float IdleMinPlantedTime = 0.08f;

        [Tooltip("A foot never faces further than this from the body: a planted one pivots in place, a swinging one turns with the body.")]
        public float MaxFootTwist = 50f;
        [Tooltip("Turning fast (from 90°/s, fully at 300°/s), a foot never faces further than this from the body: a planted one "
            + "turns with it and a wound one steps round, so the whole leg turns together instead of the body twisting over a "
            + "foot left behind (the owner, 2026-11-29: the legs looked spider-like in quick turns).")]
        public float TurningFootTwist = 20f;
        [Tooltip("Turning while moving, the stride quickens so no single step carries more than this much of the turn, degrees: "
            + "the feet step round with the body instead of one planted foot spinning under it.")]
        public float StepTurnBudget = 70f;
        [Tooltip("Fastest the stride quickens for a turn, full strides (two steps) per second.")]
        public float MaxTurnStrideFrequency = 2.2f;
        [Tooltip("A swing that lands on its own side of the other foot passes it at least this far to the side, metres, so the "
            + "legs do not brush through each other (the owner, 2026-11-30: the legs looked like they trampled each other).")]
        public float SwingClearance = 0.2f;
        [Tooltip("Moving, a planted foot this far across to the other foot's side of it (metres, across the body) steps back "
            + "to its own side as soon as the other foot is down.")]
        public float CrossedTolerance = 0.03f;
        [Tooltip("Knowing where the body means to go (the owner's input), how quickly its velocity is expected to get there, "
            + "seconds: about the movement's inertia (MovementInertia's turn and speed-up). The feet aim their landings along it.")]
        public float IntentResponse = 0.15f;
        [Tooltip("Fastest a swing's landing spot may move while the foot is in the air, m/s. A sudden reversal bends the swing instead of snapping it.")]
        public float MaxRetargetSpeed = 6f;
        [Tooltip("Moving, a planted foot further than this from its hip (a turnaround, a sudden change of direction) steps at once "
            + "instead of waiting for its turn in the stride, metres.")]
        public float CatchUpDistance = 0.66f;
        [Tooltip("A stumble step (a stagger's forced step) takes this long, seconds, and lifts the foot this high, metres.")]
        public float StumbleStepDuration = 0.25f;
        [Tooltip("Moving, a stumble by a foot already in the air keeps the rest of its swing, but takes at least this long, seconds.")]
        public float StumbleMinDuration = 0.15f;
        [Tooltip("At a full limp the bad leg's swing lifts this share of a normal step's height: it drags along the floor "
            + "(the twin's injured walk drags it 1-2 cm up).")]
        public float LimpSwingHeight = 0.15f;
        [Tooltip("At a full limp the bad leg lands this share of a normal step's lead ahead of its hip (the twin's injured walk: "
            + "its bad foot travels 52 cm a stride to the good one's 61).")]
        public float LimpStepShare = 0.85f;
        public float StumbleStepHeight = 0.05f;
    }

    /// <summary>Per-frame input: where the character root is and how it moves.</summary>
    public struct GaitInput
    {
        public Vector3 RootPosition;
        public float RootYaw;
        /// <summary>Planar world velocity, m/s.</summary>
        public Vector3 Velocity;
        /// <summary>Yaw rate, degrees per second (positive turns right).</summary>
        public float YawRate;
        /// <summary>How fast the way it travels is turning, degrees per second (positive turns right): its path's curve.</summary>
        public float VelocityTurnRate;
        /// <summary>Where the body means to go, planar world velocity m/s, when <see cref="HasIntent"/> (the owner's input).</summary>
        public Vector3 IntendedVelocity;
        public bool HasIntent;
        public float DeltaTime;
        /// <summary>The limping leg: -1 the left, +1 the right, 0 none.</summary>
        public float LimpFoot;
        /// <summary>How much it limps, 0 to 1.</summary>
        public float Limp;
    }

    /// <summary>One foot: planted on the floor, or swinging between two plants.</summary>
    public sealed class FootState
    {
        public FootState(float side)
        {
            Side = side;
        }

        /// <summary>-1 for the left foot, +1 for the right.</summary>
        public float Side { get; }

        public bool IsSwinging { get; internal set; }
        /// <summary>True for a stride step while moving, false for a standing correction step.</summary>
        public bool IsGaitStep { get; internal set; }
        /// <summary>The foot is in a stumble step: forced by a stagger, it lands where the push sent it, wherever the body goes.</summary>
        public bool IsStumbling => IsSwinging && IsStumble;

        /// <summary>Floor point under the ankle where the foot is (or will be) planted.</summary>
        public Vector3 PlantPoint { get; internal set; }
        public float PlantYaw { get; internal set; }
        public Vector3 PlantNormal { get; internal set; } = Vector3.up;
        /// <summary>Seconds since the foot last landed.</summary>
        public float PlantedTime { get; internal set; }

        internal Vector3 SwingFromPoint;
        internal float SwingFromYaw;
        internal Vector3 SwingFromNormal = Vector3.up;
        internal float SwingElapsed;
        internal float SwingDuration;
        internal float SwingHeight;
        /// <summary>Sideways offset at the middle of the swing (a crossing foot bows round the other).</summary>
        internal Vector3 SwingBulge;
        /// <summary>A stumble step: its landing is fixed when it starts.</summary>
        internal bool IsStumble;
        /// <summary>How high the foot was when a swing in the air was turned into this one; the lift eases down from it.</summary>
        internal float SwingLiftFrom;

        /// <summary>Where the swing will land (equals the plant while planted).</summary>
        public Vector3 TargetPoint { get; internal set; }
        public float TargetYaw { get; internal set; }
        public Vector3 TargetNormal { get; internal set; } = Vector3.up;

        /// <summary>Current floor-level point under the ankle (along the swing path while swinging).</summary>
        public Vector3 Point { get; internal set; }
        /// <summary>Height above <see cref="Point"/> the foot is lifted.</summary>
        public float Lift { get; internal set; }
        public float Yaw { get; internal set; }
        public Vector3 Normal { get; internal set; } = Vector3.up;
        /// <summary>0..1 through the current swing; 0 while planted.</summary>
        public float SwingProgress { get; internal set; }
        public int StepCount { get; internal set; }
    }

    /// <summary>
    /// Plans where and when the feet step. Moving, a stride clock sets lift-off times from speed and each swing aims
    /// at where its hip will be when it lands; standing, a foot steps only when it drifts or twists too far from its
    /// rest spot. A planted foot never moves, so the feet cannot slide.
    /// </summary>
    public sealed class GaitGenerator
    {
        private const float LeftPhaseOffset = 0f;
        private const float RightPhaseOffset = 0.5f;
        private const float RetargetUntil = 0.85f;
        /// <summary>
        /// Where in the leading foot's swing window the stride clock starts, from standing. A first step is short and
        /// quick, and the trailing foot's turn comes sooner, before the body has carried on far past it.
        /// </summary>
        private const float FirstStepHeadStart = 0.45f;
        /// <summary>
        /// A correction step less far through its swing than this when the walk starts becomes the walk's first step (there is
        /// time to aim it ahead); further through, it lands where it was going.
        /// </summary>
        private const float ConvertCorrectionStepBefore = 0.5f;
        /// <summary>Turning this fast (degrees per second) or faster, stepping off-axis gets no quicker cadence.</summary>
        private const float OffAxisTurnRate = 90f;
        /// <summary>Fastest a swinging foot turns relative to the body, degrees per second.</summary>
        private const float MaxSwingTurnRate = 720f;
        /// <summary>The body's yaw rate (degrees per second) from which, and at which fully, its feet keep to TurningFootTwist.</summary>
        private const float TurnTwistFrom = 90f;
        private const float TurnTwistFull = 300f;
        /// <summary>How fast the twist limit follows the turn, degrees per second.</summary>
        private const float TwistLimitRate = 300f;
        /// <summary>Furthest round the curve it is on the body is expected to go before a foot lands, degrees.</summary>
        private const float MaxPredictedTurn = 90f;

        private Vector3 _leftRest;
        private Vector3 _rightRest;
        private int _cycle;
        private int _leftLiftCycle = int.MinValue;
        private int _rightLiftCycle = int.MinValue;
        private Vector3 _planarVelocity;
        private float _limpFoot;
        private float _limp;
        // How far a foot may face from the body now: MaxFootTwist, down to TurningFootTwist while the body turns fast.
        private float _twistLimit = -1f;
        // How fast the body is turning, 0 (below 90°/s) to 1 (300°/s and faster).
        private float _turningShare;
        // After a stumble against the way the body walks, the stride runs this much faster for this long.
        private float _stumbleCadence = 1f;
        private float _stumbleCadenceLeft;
        // The other foot was kept down through its turn (by a stumble, or a correction step still landing as the walk starts): it
        // may lift late in its swing window, not only in the first half.
        private bool _lateLift;

        /// <summary>Standing feet rest <paramref name="idleHalfWidth"/> either side of the root.</summary>
        public GaitGenerator(GaitSettings settings, float idleHalfWidth)
            : this(settings, new Vector3(-idleHalfWidth, 0f, 0f), new Vector3(idleHalfWidth, 0f, 0f))
        {
        }

        /// <summary>Standing feet rest at these root-space floor offsets (a stance pose's feet).</summary>
        public GaitGenerator(GaitSettings settings, Vector3 leftRest, Vector3 rightRest)
        {
            Settings = settings;
            Left = new FootState(-1f);
            Right = new FootState(1f);
            SetIdleStance(leftRest, rightRest);
        }

        public GaitSettings Settings { get; }
        public FootState Left { get; }
        public FootState Right { get; }

        /// <summary>Stride phase 0..1: the left foot lifts at 0, the right at 0.5.</summary>
        public float Phase { get; private set; }
        public float StrideFrequency { get; private set; }
        public float DutyFactor { get; private set; }
        public float Speed { get; private set; }
        /// <summary>0 at walk speed and below, 1 at run speed.</summary>
        public float RunBlend { get; private set; }
        public bool IsMoving { get; private set; }

        /// <summary>Sets where standing feet rest, as root-space floor offsets.</summary>
        public void SetIdleStance(Vector3 leftRest, Vector3 rightRest)
        {
            _leftRest = new Vector3(leftRest.x, 0f, leftRest.z);
            _rightRest = new Vector3(rightRest.x, 0f, rightRest.z);
        }

        /// <summary>Where <paramref name="foot"/> rests when standing at this root.</summary>
        public Vector3 IdleRestSpot(FootState foot, Vector3 rootPosition, float rootYaw)
        {
            Vector3 offset = foot.Side < 0f ? _leftRest : _rightRest;
            return rootPosition + (Quaternion.Euler(0f, rootYaw, 0f) * offset);
        }

        /// <summary>
        /// Plants each foot where it is (a get-up hands the body back with its feet where the clip left them), on the floor under
        /// it (or at <paramref name="floorHeight"/>), standing still. The settle steps then bring them to their rest spots.
        /// </summary>
        public void PlantAt(Vector3 left, float leftYaw, Vector3 right, float rightYaw, float floorHeight, GroundProbe probe)
        {
            Phase = 0f;
            IsMoving = false;
            PlantFoot(Left, left, leftYaw, floorHeight, probe);
            PlantFoot(Right, right, rightYaw, floorHeight, probe);
        }

        private void PlantFoot(FootState foot, Vector3 point, float yaw, float floorHeight, GroundProbe probe)
        {
            Vector3 normal = Vector3.up;
            if (probe != null && probe(point, out Vector3 ground, out Vector3 groundNormal))
            {
                point = ground;
                normal = groundNormal;
            }
            else
            {
                point.y = floorHeight;
            }

            foot.IsSwinging = false;
            foot.PlantPoint = point;
            foot.PlantYaw = yaw;
            foot.PlantNormal = normal;
            foot.PlantedTime = 0f;
            foot.Point = point;
            foot.Yaw = yaw;
            foot.Normal = normal;
            foot.Lift = 0f;
            foot.TargetPoint = point;
            foot.TargetYaw = yaw;
            foot.TargetNormal = normal;
        }

        /// <summary>Plants both feet at their rest spots around the root.</summary>
        public void Reset(Vector3 rootPosition, float rootYaw, GroundProbe probe)
        {
            Phase = 0f;
            IsMoving = false;
            PlantAtRest(Left, rootPosition, rootYaw, probe);
            PlantAtRest(Right, rootPosition, rootYaw, probe);
        }

        public void Tick(in GaitInput input, GroundProbe probe)
        {
            float dt = Mathf.Max(0f, input.DeltaTime);
            Vector3 planar = input.Velocity;
            planar.y = 0f;
            Speed = planar.magnitude;
            RunBlend = Mathf.InverseLerp(Settings.WalkSpeed, Settings.RunSpeed, Speed);
            float turningFast = Mathf.InverseLerp(TurnTwistFrom, TurnTwistFull, Mathf.Abs(input.YawRate));
            _turningShare = turningFast;
            float limit = Mathf.Lerp(Settings.MaxFootTwist, Mathf.Min(Settings.MaxFootTwist, Settings.TurningFootTwist), turningFast);
            // Eased, so a turn that starts at once winds the planted foot round instead of snapping it.
            _twistLimit = _twistLimit < 0f ? limit : Mathf.MoveTowards(_twistLimit, limit, TwistLimitRate * dt);
            // Quicker steps for strafing and backing up, not for a body turning to face where it goes (a turnaround
            // passes through travelling backward, and cutting a swing short there lands it behind the turned body).
            float turning = Mathf.Clamp01(Mathf.Abs(input.YawRate) / OffAxisTurnRate);
            StrideFrequency = FrequencyForSpeed(Speed) * (1f + (Settings.OffAxisCadence * OffAxis(planar, input.RootYaw) * (1f - turning)));
            // Turning, quicker steps (each carrying at most StepTurnBudget of the turn), up to MaxTurnStrideFrequency.
            float turnCadence = Mathf.Abs(input.YawRate) / (2f * Mathf.Max(1f, Settings.StepTurnBudget));
            StrideFrequency = Mathf.Max(StrideFrequency, Mathf.Min(turnCadence, Settings.MaxTurnStrideFrequency));
            _planarVelocity = planar;
            _limpFoot = input.LimpFoot;
            _limp = Mathf.Clamp01(input.Limp);
            if (_stumbleCadenceLeft > 0f)
            {
                StrideFrequency *= _stumbleCadence;
                _stumbleCadenceLeft -= dt;
            }
            DutyFactor = Mathf.Lerp(Settings.WalkDutyFactor, Settings.RunDutyFactor, RunBlend);

            // Hysteresis: a reversal passes through zero speed without dropping out of the gait.
            bool moving = IsMoving ? Speed > Settings.MoveThreshold * 0.5f : Speed > Settings.MoveThreshold;
            if (moving)
            {
                if (!IsMoving)
                {
                    StartMoving(input);
                }

                AdvancePhase(dt);
                TryCatchUpStep(input);
            }
            else if (!Left.IsSwinging && !Right.IsSwinging)
            {
                TryStartCorrectionStep(input, probe);
            }

            IsMoving = moving;
            UpdateFoot(Left, Right, input, probe, dt);
            UpdateFoot(Right, Left, input, probe, dt);
        }

        /// <summary>0 travelling the way the body faces, 1 sideways or backward.</summary>
        private static float OffAxis(Vector3 planarVelocity, float rootYaw)
        {
            if (planarVelocity.sqrMagnitude < 1e-4f)
            {
                return 0f;
            }

            Vector3 facing = Quaternion.Euler(0f, rootYaw, 0f) * Vector3.forward;
            return Mathf.Clamp01(1f - Vector3.Dot(planarVelocity.normalized, facing));
        }

        private float FrequencyForSpeed(float speed)
        {
            if (speed <= Settings.WalkSpeed)
            {
                float t = Mathf.InverseLerp(Settings.MoveThreshold, Settings.WalkSpeed, speed);
                return Mathf.Lerp(Settings.SlowStrideFrequency, Settings.WalkStrideFrequency, t);
            }

            return Mathf.Lerp(Settings.WalkStrideFrequency, Settings.RunStrideFrequency, RunBlend);
        }

        /// <summary>
        /// A stumble (a stagger): one quick step along <paramref name="push"/>, flat, its length the step's. The foot in the air
        /// takes it (the one less far through its swing when both are); with both down, the foot on the side the push goes
        /// toward, so the legs do not cross. It lands <paramref name="push"/> from where it was going to land (or from where it
        /// stands), kept on its own side of the other foot, and turns no further. A foot in the air keeps its height and eases
        /// down. Moving, it keeps the rest of its swing's time, and the stride runs quicker while it is in the air by as much as
        /// the step went back against the walk, so neither foot is left behind; standing, the correction step brings the foot
        /// back under the body. Returns the
        /// stumbling foot, or null for no push.
        /// </summary>
        public FootState Stumble(Vector3 push, Vector3 rootPosition, float rootYaw, GroundProbe probe)
        {
            push.y = 0f;
            if (push.sqrMagnitude < 1e-6f)
            {
                return null;
            }

            FootState foot;
            if (Left.IsSwinging != Right.IsSwinging)
            {
                foot = Left.IsSwinging ? Left : Right;
            }
            else if (Left.IsSwinging)
            {
                foot = Left.SwingProgress <= Right.SwingProgress ? Left : Right;
            }
            else
            {
                Vector3 right = Quaternion.Euler(0f, rootYaw, 0f) * Vector3.right;
                foot = Vector3.Dot(push, right) >= 0f ? Right : Left;
            }

            FootState other = foot == Left ? Right : Left;
            bool inAir = foot.IsSwinging;
            Vector3 from = inAir ? foot.Point : foot.PlantPoint;
            float yaw = inAir ? foot.Yaw : foot.PlantYaw;
            Vector3 fromNormal = inAir ? foot.Normal : foot.PlantNormal;
            float lift = inAir ? foot.Lift : 0f;
            Vector3 point = KeepFeetApart(foot, other, (inAir ? foot.TargetPoint : foot.PlantPoint) + push, rootPosition, rootYaw);
            Vector3 normal = Vector3.up;
            if (probe != null && probe(point, out Vector3 ground, out Vector3 groundNormal))
            {
                point = ground;
                normal = groundNormal;
            }
            else
            {
                point.y = from.y;
            }

            // Moving, the stride keeps its rhythm: a foot in the air lands about when it was going to (no sooner than the
            // quickest stumble), so the planted foot still lifts in its turn instead of being left behind the walking body.
            float duration = Settings.StumbleStepDuration;
            if (IsMoving && inAir)
            {
                duration = Mathf.Clamp(foot.SwingDuration - foot.SwingElapsed, Settings.StumbleMinDuration, Settings.StumbleStepDuration);
            }

            // A step back against the way the body walks leaves the foot that much further behind the walking body: the
            // stride catches the time up while the foot is in the air (quick steps, as people take when they stumble).
            float back = Speed > Settings.MoveThreshold ? Mathf.Max(0f, -Vector3.Dot(push, _planarVelocity / Speed)) : 0f;
            if (IsMoving && back > 0f)
            {
                _stumbleCadence = 1f + (back / Speed / duration);
                _stumbleCadenceLeft = duration;
            }

            _lateLift = IsMoving;

            BeginSwing(foot, false, duration, Settings.StumbleStepHeight);
            foot.SwingFromPoint = from;
            foot.SwingFromYaw = yaw;
            foot.SwingFromNormal = fromNormal;
            foot.SwingLiftFrom = lift;
            foot.IsStumble = true;
            foot.TargetPoint = point;
            foot.TargetYaw = yaw;
            foot.TargetNormal = normal;
            return foot;
        }

        /// <summary>
        /// The foot furthest behind its next landing spot leads, and lifts this tick on a short first step. A foot already in a
        /// correction step (a turn on the spot, or the feet settling after a stop) is that first step instead while it has most of
        /// its swing to go; nearly down, it lands, and the planted foot leads late in its window.
        /// </summary>
        private void StartMoving(in GaitInput input)
        {
            // Where the body means to go decides which foot is behind, when known: it may set off one way and mean another.
            Vector3 intended = new(input.IntendedVelocity.x, 0f, input.IntendedVelocity.z);
            Vector3 direction = input.HasIntent && intended.sqrMagnitude > 0.01f ? intended.normalized : input.Velocity.normalized;
            float leftBehind = -Vector3.Dot(Left.PlantPoint - input.RootPosition, direction);
            float rightBehind = -Vector3.Dot(Right.PlantPoint - input.RootPosition, direction);
            _cycle++;
            _leftLiftCycle = int.MinValue;
            _rightLiftCycle = int.MinValue;
            float window = 1f - DutyFactor;
            FootState swinging = Left.IsSwinging == Right.IsSwinging ? null : Left.IsSwinging ? Left : Right;
            if (swinging != null && swinging.SwingProgress < ConvertCorrectionStepBefore)
            {
                // Leading with the planted foot makes it wait for the swinging one to land (a walk keeps a foot down), and by
                // then its usual turn has passed: the swinging foot steps again and the planted one is left far behind.
                float remaining = Mathf.Max(0f, swinging.SwingDuration - swinging.SwingElapsed);
                float offset = swinging == Left ? LeftPhaseOffset : RightPhaseOffset;
                // Its window closes when it lands (or sooner, which cuts the swing short), and the other foot's turn follows.
                Phase = offset + Mathf.Clamp(window - (remaining * Mathf.Max(0.05f, StrideFrequency)), 0f, window);
                swinging.IsGaitStep = true;
                if (swinging == Left)
                {
                    _leftLiftCycle = _cycle;
                }
                else
                {
                    _rightLiftCycle = _cycle;
                }

                return;
            }

            // A correction step nearly down has no time left to aim ahead: it lands, and the planted foot leads as soon as it
            // has, late in its window.
            _lateLift = swinging != null;
            bool leftLeads = !Left.IsSwinging && (Right.IsSwinging || leftBehind >= rightBehind);
            Phase = (leftLeads ? LeftPhaseOffset : RightPhaseOffset) + (FirstStepHeadStart * window);
        }

        /// <summary>
        /// Each foot owns a swing window that opens at its phase offset. It lifts at the start of the window, or
        /// late within the first half if the other foot was still in the air, and lands when the window closes.
        /// </summary>
        private void AdvancePhase(float dt)
        {
            float next = Phase + (StrideFrequency * dt);
            while (next >= 1f)
            {
                next -= 1f;
                _cycle++;
            }

            Phase = next;
            float height = Mathf.Lerp(Settings.WalkStepHeight, Settings.RunStepHeight, RunBlend);
            TryLift(Left, Right, LeftPhaseOffset, ref _leftLiftCycle, height);
            TryLift(Right, Left, RightPhaseOffset, ref _rightLiftCycle, height);
        }

        /// <summary>
        /// A planted foot left far behind (the body turned around, or changed direction faster than the stride) steps
        /// now, and the stride clock moves so this step is its own: the gait carries on in rhythm from here.
        /// </summary>
        private void TryCatchUpStep(in GaitInput input)
        {
            if (Left.IsSwinging && Right.IsSwinging)
            {
                return;
            }

            float halfWidth = Mathf.Lerp(Settings.WalkHalfWidth, Settings.RunHalfWidth, RunBlend);
            float leftError = Left.IsSwinging ? 0f : PlanarDistance(Left.PlantPoint, RestSpot(Left, input.RootPosition, input.RootYaw, halfWidth));
            float rightError = Right.IsSwinging ? 0f : PlanarDistance(Right.PlantPoint, RestSpot(Right, input.RootPosition, input.RootYaw, halfWidth));
            // Turning fast, a planted foot wound to its twist limit steps round now, rather than the body pivoting over it; and
            // a planted foot left on the wrong side of the other (the body turned past them) steps back to its own side.
            FootState wound = WoundFoot(input) ?? CrossedFoot(input, leftError, rightError);
            bool leftWorst = wound != null ? wound == Left : leftError >= rightError;
            FootState foot = leftWorst ? Left : Right;
            FootState other = leftWorst ? Right : Left;
            float error = Mathf.Max(leftError, rightError);
            // Walking keeps a foot down, but a foot this far out cannot wait for the other to land: a quick hop, as
            // people do when they spin round mid-stride.
            bool urgent = wound == null && error > Settings.CatchUpDistance + 0.1f;
            bool due = wound != null || error >= Settings.CatchUpDistance;
            if (!due || foot.PlantedTime < Settings.IdleMinPlantedTime || (!urgent && !CanLift(other)))
            {
                return;
            }

            float offset = leftWorst ? LeftPhaseOffset : RightPhaseOffset;
            Phase = offset;
            _cycle++;
            if (leftWorst)
            {
                _leftLiftCycle = _cycle;
            }
            else
            {
                _rightLiftCycle = _cycle;
            }

            float duration = (1f - DutyFactor) / Mathf.Max(0.05f, StrideFrequency);
            BeginSwing(foot, true, duration, Mathf.Lerp(Settings.WalkStepHeight, Settings.RunStepHeight, RunBlend) * LimpShare(foot, Settings.LimpSwingHeight));
        }

        /// <summary>
        /// With both feet down and crossed (the left one more than <see cref="GaitSettings.CrossedTolerance"/> to the right of the
        /// right one, across the body), the one further from its rest spot; otherwise null.
        /// </summary>
        private FootState CrossedFoot(in GaitInput input, float leftError, float rightError)
        {
            if (Left.IsSwinging || Right.IsSwinging)
            {
                return null;
            }

            Vector3 right = Quaternion.Euler(0f, input.RootYaw, 0f) * Vector3.right;
            float leftOfRight = Vector3.Dot(Right.PlantPoint - Left.PlantPoint, right);
            return leftOfRight < -Settings.CrossedTolerance ? (leftError >= rightError ? Left : Right) : null;
        }

        /// <summary>The planted foot wound furthest to its twist limit while the body turns fast, or null.</summary>
        private FootState WoundFoot(in GaitInput input)
        {
            if (Mathf.Abs(input.YawRate) < TurnTwistFrom)
            {
                return null;
            }

            FootState wound = null;
            float most = 0f;
            foreach (FootState foot in new[] { Left, Right })
            {
                float twist = Mathf.Abs(Mathf.DeltaAngle(foot.PlantYaw, input.RootYaw));
                if (!foot.IsSwinging && twist >= _twistLimit - 0.5f && twist > most)
                {
                    wound = foot;
                    most = twist;
                }
            }

            return wound;
        }

        /// <summary>A share of a normal step for the limping leg (<paramref name="full"/> at a full limp), 1 for the other.</summary>
        private float LimpShare(FootState foot, float full)
        {
            return _limp > 0f && _limpFoot != 0f && Mathf.Sign(_limpFoot) == foot.Side ? Mathf.Lerp(1f, full, _limp) : 1f;
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void TryLift(FootState foot, FootState other, float offset, ref int lastLiftCycle, float height)
        {
            float footPhase = Mathf.Repeat(Phase - offset, 1f);
            int windowCycle = Phase >= offset ? _cycle : _cycle - 1;
            float swingWindow = 1f - DutyFactor;
            float lateLimit = _lateLift ? 0.95f : 0.5f;
            if (foot.IsSwinging || lastLiftCycle == windowCycle || footPhase > swingWindow * lateLimit || !CanLift(other))
            {
                return;
            }

            lastLiftCycle = windowCycle;
            _lateLift = false;
            float duration = (swingWindow - footPhase) / Mathf.Max(0.05f, StrideFrequency);
            BeginSwing(foot, true, duration, height * LimpShare(foot, Settings.LimpSwingHeight));
        }

        /// <summary>Walking keeps a foot down at all times; running lets both leave the floor.</summary>
        private bool CanLift(FootState other) => !other.IsSwinging || DutyFactor < 0.5f;

        private void TryStartCorrectionStep(in GaitInput input, GroundProbe probe)
        {
            float leftError = CorrectionError(Left, input);
            float rightError = CorrectionError(Right, input);
            FootState foot = leftError >= rightError ? Left : Right;
            float error = Mathf.Max(leftError, rightError);
            if (error < 1f || foot.PlantedTime < Settings.IdleMinPlantedTime)
            {
                return;
            }

            BeginSwing(foot, false, Settings.IdleStepDuration, Settings.IdleStepHeight);
        }

        /// <summary>How far a planted foot is from its rest spot, as a multiple of the step thresholds (above 1 steps).</summary>
        private float CorrectionError(FootState foot, in GaitInput input)
        {
            Vector3 rest = IdleRestSpot(foot, input.RootPosition, input.RootYaw);
            Vector3 offset = foot.PlantPoint - rest;
            offset.y = 0f;
            float distanceError = offset.magnitude / Mathf.Max(0.01f, Settings.IdleStepDistance);
            float yawError = Mathf.Abs(Mathf.DeltaAngle(foot.PlantYaw, input.RootYaw)) / Mathf.Max(1f, Settings.IdleStepYaw);
            return Mathf.Max(distanceError, yawError);
        }

        private static void BeginSwing(FootState foot, bool gaitStep, float duration, float height)
        {
            foot.IsSwinging = true;
            foot.IsGaitStep = gaitStep;
            foot.SwingFromPoint = foot.PlantPoint;
            foot.SwingFromYaw = foot.PlantYaw;
            foot.SwingFromNormal = foot.PlantNormal;
            foot.SwingBulge = Vector3.zero;
            foot.SwingElapsed = 0f;
            foot.SwingDuration = Mathf.Max(0.05f, duration);
            foot.SwingHeight = height;
            foot.SwingLiftFrom = 0f;
            foot.IsStumble = false;
            foot.StepCount++;
        }

        private void UpdateFoot(FootState foot, FootState other, in GaitInput input, GroundProbe probe, float dt)
        {
            if (!foot.IsSwinging)
            {
                // Pivot in place (the plant point does not move) rather than wind the leg up.
                float twist = Mathf.DeltaAngle(foot.PlantYaw, input.RootYaw);
                if (Mathf.Abs(twist) > TwistLimit)
                {
                    foot.PlantYaw = input.RootYaw - (Mathf.Sign(twist) * TwistLimit);
                }

                foot.PlantedTime += dt;
                foot.Point = foot.PlantPoint;
                foot.Yaw = foot.PlantYaw;
                foot.Normal = foot.PlantNormal;
                foot.Lift = 0f;
                foot.SwingProgress = 0f;
                foot.TargetPoint = foot.PlantPoint;
                foot.TargetYaw = foot.PlantYaw;
                foot.TargetNormal = foot.PlantNormal;
                return;
            }

            foot.SwingElapsed += dt;
            if (foot.IsGaitStep && IsMoving)
            {
                // A stride step lands by the time its swing window closes. Speeding up closes it sooner, so a first step
                // planned while the body was still slow keeps up instead of leaving the planted foot far behind.
                float footPhase = Mathf.Repeat(Phase - (foot == Left ? LeftPhaseOffset : RightPhaseOffset), 1f);
                float window = 1f - DutyFactor;
                if (footPhase < window)
                {
                    float remaining = (window - footPhase) / Mathf.Max(0.05f, StrideFrequency);
                    foot.SwingDuration = Mathf.Min(foot.SwingDuration, foot.SwingElapsed + remaining);
                }
            }

            float t = Mathf.Clamp01(foot.SwingElapsed / foot.SwingDuration);
            bool firstTick = foot.SwingElapsed <= dt;
            // A stumble's landing was fixed when it started.
            if (!foot.IsStumble && (t < RetargetUntil || firstTick))
            {
                Retarget(foot, other, input, probe, firstTick ? float.PositiveInfinity : Settings.MaxRetargetSpeed * dt);
            }

            float s = t * t * (3f - (2f * t));
            Vector3 from = foot.SwingFromPoint;
            Vector3 to = foot.TargetPoint;
            Vector3 point = Vector3.Lerp(from, to, s) + (foot.SwingBulge * Mathf.Sin(t * Mathf.PI));
            point = KeepSwingClear(foot, other, point, to, t, input.RootYaw);
            // Rise early onto a higher floor, stay high until late onto a lower one.
            float vertical = to.y >= from.y ? 1f - ((1f - t) * (1f - t)) : t * t;
            point.y = Mathf.Lerp(from.y, to.y, vertical);
            // The arc peaks early (toe clearance), and earlier when running (the heel kicks up behind).
            float arc = Mathf.Sin(Mathf.Pow(t, Mathf.Lerp(0.85f, 0.6f, RunBlend)) * Mathf.PI);
            float climb = Mathf.Max(0f, to.y - from.y) * 0.35f;

            foot.Point = point;
            foot.Lift = Mathf.Max((foot.SwingHeight + climb) * arc, foot.SwingLiftFrom * (1f - s));
            foot.Yaw = TurnSwingingFoot(foot, input, s, dt);
            foot.Normal = Vector3.Slerp(foot.SwingFromNormal, foot.TargetNormal, s);
            foot.SwingProgress = t;

            if (t >= 1f)
            {
                foot.IsSwinging = false;
                foot.IsStumble = false;
                foot.PlantPoint = foot.TargetPoint;
                foot.PlantYaw = foot.Yaw;
                foot.PlantNormal = foot.TargetNormal;
                foot.PlantedTime = 0f;
                foot.Point = foot.PlantPoint;
                foot.Lift = 0f;
                foot.SwingProgress = 0f;
            }
        }

        private float TwistLimit => _twistLimit < 0f ? Settings.MaxFootTwist : _twistLimit;

        /// <summary>
        /// Turns a swinging foot toward its landing facing, never further than the twist limit (<see cref="GaitSettings.MaxFootTwist"/>,
        /// <see cref="GaitSettings.TurningFootTwist"/> turning fast)
        /// from the body. Worked as a twist from the body that keeps to the foot's side and changes at a bounded rate:
        /// a yaw clamped to whichever side of the body is nearer flips across when the body spins past the foot, and
        /// the knee flips with it.
        /// </summary>
        private float TurnSwingingFoot(FootState foot, in GaitInput input, float s, float dt)
        {
            float max = TwistLimit;
            float twist = Mathf.DeltaAngle(input.RootYaw, foot.Yaw);
            float wanted = Mathf.DeltaAngle(input.RootYaw, Mathf.LerpAngle(foot.SwingFromYaw, foot.TargetYaw, s));
            wanted = Mathf.Clamp(twist + Mathf.DeltaAngle(twist, wanted), -max, max);
            twist = Mathf.Clamp(Mathf.MoveTowards(twist, wanted, MaxSwingTurnRate * dt), -max, max);
            return input.RootYaw + twist;
        }

        /// <summary>
        /// How the root will be moving in <paramref name="seconds"/>, and where it will have gone (<paramref name="travel"/>).
        /// Knowing where the body means to go (the owner's input), its velocity eases toward that over
        /// <see cref="GaitSettings.IntentResponse"/>, as the movement's inertia turns it; otherwise it carries on round the
        /// curve it is on. Either way, on a zig-zag or a circle a foot lands where the body will be, not on a straight line
        /// from where it is now.
        /// </summary>
        private Vector3 PredictTravel(in GaitInput input, float seconds, out Vector3 travel)
        {
            Vector3 velocity = new(input.Velocity.x, 0f, input.Velocity.z);
            if (seconds <= 0f)
            {
                travel = Vector3.zero;
                return velocity;
            }

            if (input.HasIntent)
            {
                Vector3 intended = new(input.IntendedVelocity.x, 0f, input.IntendedVelocity.z);
                float response = Mathf.Max(0.01f, Settings.IntentResponse);
                float left = Mathf.Exp(-seconds / response);
                travel = (intended * seconds) + ((velocity - intended) * (response * (1f - left)));
                return intended + ((velocity - intended) * left);
            }

            float turn = Mathf.Clamp(input.VelocityTurnRate * seconds, -MaxPredictedTurn, MaxPredictedTurn);
            if (Mathf.Abs(turn) < 1f)
            {
                travel = velocity * seconds;
                return velocity;
            }

            // Round an arc: ahead by sin, to the side it turns toward by 1 - cos, at radius speed / turn rate.
            float radians = turn * Mathf.Deg2Rad;
            float rate = radians / seconds;
            Vector3 side = Vector3.Cross(Vector3.up, velocity);
            travel = (velocity * (Mathf.Sin(radians) / rate)) + (side * ((1f - Mathf.Cos(radians)) / rate));
            return Quaternion.AngleAxis(turn, Vector3.up) * velocity;
        }

        /// <summary>Re-aims the swing; the landing spot moves at most <paramref name="maxMove"/> metres this tick.</summary>
        private void Retarget(FootState foot, FootState other, in GaitInput input, GroundProbe probe, float maxMove)
        {
            Vector3 point;
            float yaw;
            if (foot.IsGaitStep)
            {
                float remaining = Mathf.Max(0f, foot.SwingDuration - foot.SwingElapsed);
                float frequency = Mathf.Max(0.05f, StrideFrequency);
                float stanceTime = DutyFactor / frequency;
                yaw = input.RootYaw + Mathf.Clamp(input.YawRate * remaining, -60f, 60f);
                Vector3 landingVelocity = PredictTravel(input, remaining, out Vector3 travel);
                Vector3 landingRoot = input.RootPosition + travel;
                float halfWidth = Mathf.Lerp(Settings.WalkHalfWidth, Settings.RunHalfWidth, RunBlend);
                Vector3 hipSpot = RestSpot(foot, landingRoot, yaw, halfWidth);
                float leadFraction = Mathf.Lerp(Settings.LeadFraction, Settings.RunLeadFraction, RunBlend);
                Vector3 lead = Vector3.ClampMagnitude(landingVelocity * (stanceTime * leadFraction), Settings.MaxStepReach) * LimpShare(foot, Settings.LimpStepShare);
                point = hipSpot + lead;
                point = KeepFeetApart(foot, other, point, landingRoot, yaw);
                foot.SwingBulge = Vector3.MoveTowards(foot.SwingBulge, BulgePast(foot, other, point, landingRoot, yaw), maxMove);
            }
            else
            {
                yaw = input.RootYaw;
                point = IdleRestSpot(foot, input.RootPosition, input.RootYaw);
            }

            Vector3 normal = Vector3.up;
            if (probe != null && probe(point, out Vector3 ground, out Vector3 groundNormal))
            {
                point = ground;
                normal = groundNormal;
            }
            else
            {
                point.y = input.RootPosition.y;
            }

            foot.TargetPoint = Vector3.MoveTowards(foot.TargetPoint, point, maxMove);
            foot.TargetYaw = yaw;
            foot.TargetNormal = normal;
        }

        /// <summary>
        /// Keeps the landing on its own side of the other foot, so a side step does not cross the legs. When that would
        /// pull the step back too far (fast strafing, or a body turned round so the other foot is on this one's side),
        /// the foot crosses over instead, landing clear in front of or behind the other foot, whichever way it was going.
        /// </summary>
        private Vector3 KeepFeetApart(FootState foot, FootState other, Vector3 point, Vector3 frameOrigin, float frameYaw)
        {
            Quaternion frame = Quaternion.Euler(0f, frameYaw, 0f);
            Quaternion inverse = Quaternion.Inverse(frame);
            Vector3 local = inverse * (point - frameOrigin);
            Vector3 otherLocal = inverse * (other.Point - frameOrigin);
            float shortfall = Settings.MinFootGap - (foot.Side * (local.x - otherLocal.x));
            if (shortfall <= 0f)
            {
                return point;
            }

            float maxPull = Mathf.Lerp(Settings.MaxSideStepPull, Mathf.Max(Settings.MaxSideStepPull, Settings.TurningSideStepPull), _turningShare);
            if (shortfall <= maxPull)
            {
                local.x += foot.Side * shortfall;
            }
            else
            {
                float clearance = Settings.CrossOverClearance;
                local.z = local.z >= otherLocal.z ? Mathf.Max(local.z, otherLocal.z + clearance) : Mathf.Min(local.z, otherLocal.z - clearance);
            }

            return frameOrigin + (frame * local);
        }

        /// <summary>
        /// A swing that lands on its own side of the other foot also passes it on its own side: while it is beside the other
        /// foot (fore and aft) it keeps <see cref="GaitSettings.SwingClearance"/> to the side of it, fading in and out with the
        /// swing so it leaves and lands where it planned. A swing that crosses over is left to its bulge.
        /// </summary>
        private Vector3 KeepSwingClear(FootState foot, FootState other, Vector3 point, Vector3 landing, float t, float rootYaw)
        {
            Quaternion frame = Quaternion.Euler(0f, rootYaw, 0f);
            Vector3 right = frame * Vector3.right;
            Vector3 forward = frame * Vector3.forward;
            // How surely it lands on its own side: 0 for a crossing (or level) landing, 1 from 5 cm out.
            float ownSide = Mathf.InverseLerp(0f, 0.05f, foot.Side * Vector3.Dot(landing - other.Point, right));
            Vector3 fromOther = point - other.Point;
            float shortfall = Settings.SwingClearance - (foot.Side * Vector3.Dot(fromOther, right));
            if (ownSide <= 0f || shortfall <= 0f)
            {
                return point;
            }

            float beside = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.35f, Mathf.Abs(Vector3.Dot(fromOther, forward))));
            return point + (right * (foot.Side * shortfall * beside * ownSide * Mathf.Sin(t * Mathf.PI)));
        }

        /// <summary>
        /// A swing that passes the other foot (starts on one side of it and lands on the other) bows round it, in front or
        /// behind, whichever side its path already passes on, by as much as it needs to clear it. World offset at mid-swing.
        /// </summary>
        private Vector3 BulgePast(FootState foot, FootState other, Vector3 target, Vector3 frameOrigin, float frameYaw)
        {
            Quaternion frame = Quaternion.Euler(0f, frameYaw, 0f);
            Quaternion inverse = Quaternion.Inverse(frame);
            Vector3 start = inverse * (foot.SwingFromPoint - frameOrigin);
            Vector3 end = inverse * (target - frameOrigin);
            Vector3 otherLocal = inverse * (other.Point - frameOrigin);
            float startSide = start.x - otherLocal.x;
            float endSide = end.x - otherLocal.x;
            if (startSide * endSide >= 0f)
            {
                return Vector3.zero;
            }

            // Where along the path it passes the other foot, and how far in front of (or behind) it that is.
            float u = startSide / (startSide - endSide);
            float along = Mathf.Lerp(start.z, end.z, u) - otherLocal.z;
            float need = Settings.CrossOverClearance - Mathf.Abs(along);
            if (need <= 0f)
            {
                return Vector3.zero;
            }

            // The bulge peaks at mid-swing; scale it up when the path passes the other foot early or late.
            float bulge = Mathf.Min(need / Mathf.Max(0.5f, Mathf.Sin(u * Mathf.PI)), 2f * Settings.CrossOverClearance);
            return frame * new Vector3(0f, 0f, along >= 0f ? bulge : -bulge);
        }

        private static Vector3 RestSpot(FootState foot, Vector3 rootPosition, float rootYaw, float halfWidth)
        {
            return rootPosition + (Quaternion.Euler(0f, rootYaw, 0f) * new Vector3(foot.Side * halfWidth, 0f, 0f));
        }

        private void PlantAtRest(FootState foot, Vector3 rootPosition, float rootYaw, GroundProbe probe)
        {
            Vector3 point = IdleRestSpot(foot, rootPosition, rootYaw);
            Vector3 normal = Vector3.up;
            if (probe != null && probe(point, out Vector3 ground, out Vector3 groundNormal))
            {
                point = ground;
                normal = groundNormal;
            }
            else
            {
                point.y = rootPosition.y;
            }

            foot.IsSwinging = false;
            foot.PlantPoint = point;
            foot.PlantYaw = rootYaw;
            foot.PlantNormal = normal;
            foot.PlantedTime = Settings.IdleMinPlantedTime;
            foot.Point = point;
            foot.Yaw = rootYaw;
            foot.Normal = normal;
            foot.Lift = 0f;
            foot.TargetPoint = point;
            foot.TargetYaw = rootYaw;
            foot.TargetNormal = normal;
        }
    }
}
