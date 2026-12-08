using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Finds the floor under a point. Returns false when there is none (the gait then keeps the root's height).</summary>
    public delegate bool GroundProbe(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal);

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
        /// <summary>
        /// A turn this fast or slower (degrees per second) is walked however far it went in the tick: bodies posed at a low
        /// rate turn a long way between ticks.
        /// </summary>
        private const float FastestWalkedTurn = 900f;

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

        /// <summary>
        /// The recent top of <see cref="RunBlend"/>, falling by <see cref="RecentRunFadeRate"/> a second: a hard stop or a 180
        /// at a run is still a run while it slows down, a walking turn never is.
        /// </summary>
        private float _recentRun;

        /// <summary>How fast <see cref="_recentRun"/> falls, per second.</summary>
        private const float RecentRunFadeRate = 1f;
        // After a stumble against the way the body walks, the stride runs this much faster for this long.
        private float _stumbleCadence = 1f;
        private float _stumbleCadenceLeft;
        // The other foot was kept down through its turn (by a stumble, or a correction step still landing as the walk starts): it
        // may lift late in its swing window, not only in the first half.
        private bool _lateLift;
        // The stride rate the speed and the turn ask for, followed at a bounded rate.
        private float _cadence;
        // Where the body means to go, eased (see IntentSmoothing).
        private Vector3 _intent;
        private bool _hasIntent;
        // The keys are up: the body is coasting to a stop, and the feet land where it will stand.
        private bool _stopping;
        private float _lastRootYaw = float.NaN;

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
        /// <summary>How far the feet were taken round by a snap turn this tick, degrees; 0 otherwise.</summary>
        public float SnapTurned { get; private set; }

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
            ForgetTurn();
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
            foot.Landed = false;
            foot.Pivoted = 0f;
            foot.WantsStep = false;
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
            ForgetTurn();
            PlantAtRest(Left, rootPosition, rootYaw, probe);
            PlantAtRest(Right, rootPosition, rootYaw, probe);
        }

        /// <summary>The feet are placed afresh: the next tick's facing is not a turn from the last one.</summary>
        private void ForgetTurn()
        {
            _lastRootYaw = float.NaN;
            SnapTurned = 0f;
        }

        public void Tick(in GaitInput raw, GroundProbe probe)
        {
            float dt = Mathf.Max(0f, raw.DeltaTime);
            Left.Landed = false;
            Right.Landed = false;
            GaitInput input = raw;
            FollowSnapTurn(raw, dt);
            if (raw.HasIntent)
            {
                Vector3 keys = new(raw.IntendedVelocity.x, 0f, raw.IntendedVelocity.z);
                _stopping = keys.sqrMagnitude < 0.01f;
                _intent = _hasIntent && !_stopping && Settings.IntentSmoothing > 0f
                    ? Vector3.Lerp(_intent, keys, 1f - Mathf.Exp(-dt / Settings.IntentSmoothing))
                    : keys;
                input.IntendedVelocity = _intent;
            }

            _hasIntent = raw.HasIntent;
            _stopping &= raw.HasIntent;
            Vector3 planar = input.Velocity;
            planar.y = 0f;
            Speed = planar.magnitude;
            RunBlend = Mathf.InverseLerp(Settings.WalkSpeed, Settings.RunSpeed, Speed);
            _recentRun = Mathf.Max(RunBlend, _recentRun - (RecentRunFadeRate * dt));
            float turningFast = Mathf.InverseLerp(TurnTwistFrom, TurnTwistFull, Mathf.Abs(input.YawRate));
            _turningShare = turningFast;
            float limit = Mathf.Lerp(Settings.MaxFootTwist, Mathf.Min(Settings.MaxFootTwist, Settings.TurningFootTwist), turningFast);
            // Eased, so a turn that starts at once winds the planted foot round instead of snapping it.
            _twistLimit = _twistLimit < 0f ? limit : Mathf.MoveTowards(_twistLimit, limit, TwistLimitRate * dt);
            // Quicker steps for strafing and backing up, not for a body turning to face where it goes (a turnaround
            // passes through travelling backward, and cutting a swing short there lands it behind the turned body).
            float turning = Mathf.Clamp01(Mathf.Abs(input.YawRate) / OffAxisTurnRate);
            float wanted = FrequencyForSpeed(Speed) * (1f + (Settings.OffAxisCadence * OffAxis(planar, input.RootYaw) * (1f - turning)));
            // Turning, quicker steps (each carrying at most StepTurnBudget of the turn), up to MaxTurnStrideFrequency.
            float turnCadence = Mathf.Abs(input.YawRate) / (2f * Mathf.Max(1f, Settings.StepTurnBudget));
            wanted = Mathf.Max(wanted, Mathf.Min(turnCadence, Settings.MaxTurnStrideFrequency));
            float cadenceRate = wanted > _cadence ? Settings.CadenceRiseRate : Settings.CadenceFallRate;
            _cadence = IsMoving ? Mathf.MoveTowards(_cadence, wanted, cadenceRate * dt) : wanted;
            StrideFrequency = _cadence;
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
                    // The first step goes where the keys say now, not where they were easing from.
                    _intent = new Vector3(raw.IntendedVelocity.x, 0f, raw.IntendedVelocity.z);
                    input.IntendedVelocity = raw.IntendedVelocity;
                    StartMoving(input);
                }

                AdvancePhase(dt);
                TryCatchUpStep(input);
                TryReachStep(input, dt);
            }
            else if (!Left.IsSwinging && !Right.IsSwinging)
            {
                TryStartCorrectionStep(input, probe);
            }
            else if (Left.WantsStep && Right.IsSwinging)
            {
                HurrySwing(Right, Settings.HurriedLanding);
            }
            else if (Right.WantsStep && Left.IsSwinging)
            {
                HurrySwing(Left, Settings.HurriedLanding);
            }

            IsMoving = moving;
            UpdateFoot(Left, Right, input, probe, dt);
            UpdateFoot(Right, Left, input, probe, dt);
        }

        /// <summary>
        /// A body turned further in one tick than it could walk (a throw or a pickup snapping it to face) takes its feet
        /// round with it, as it takes the rest of itself, so the legs are not left crossed under it.
        /// </summary>
        private void FollowSnapTurn(in GaitInput input, float dt)
        {
            float turned = float.IsNaN(_lastRootYaw) ? 0f : Mathf.DeltaAngle(_lastRootYaw, input.RootYaw);
            _lastRootYaw = input.RootYaw;
            SnapTurned = 0f;
            if (Mathf.Abs(turned) > Settings.SnapTurnDegrees && Mathf.Abs(turned) > FastestWalkedTurn * dt)
            {
                SnapTurned = turned;
                Quaternion round = Quaternion.Euler(0f, turned, 0f);
                CarryRound(Left, input.RootPosition, round, turned);
                CarryRound(Right, input.RootPosition, round, turned);
            }
        }

        private static void CarryRound(FootState foot, Vector3 pivot, Quaternion round, float degrees)
        {
            foot.PlantPoint = pivot + (round * (foot.PlantPoint - pivot));
            foot.Point = pivot + (round * (foot.Point - pivot));
            foot.TargetPoint = pivot + (round * (foot.TargetPoint - pivot));
            foot.SwingFromPoint = pivot + (round * (foot.SwingFromPoint - pivot));
            foot.SwingBulge = round * foot.SwingBulge;
            foot.PlantYaw += degrees;
            foot.Yaw += degrees;
            foot.TargetYaw += degrees;
            foot.SwingFromYaw += degrees;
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
            Vector3 point = FootLanding.KeepFeetApart(Settings, foot, other, (inAir ? foot.TargetPoint : foot.PlantPoint) + push, rootPosition, rootYaw,
                Mathf.Lerp(Settings.StumbleSideStepPull, Mathf.Max(Settings.StumbleSideStepPull, 0.4f), _turningShare));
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
            float leftError = Left.IsSwinging
                ? 0f
                : PlanarDistance(Left.PlantPoint, FootLanding.RestSpot(Left, input.RootPosition, input.RootYaw, halfWidth));
            float rightError = Right.IsSwinging
                ? 0f
                : PlanarDistance(Right.PlantPoint, FootLanding.RestSpot(Right, input.RootPosition, input.RootYaw, halfWidth));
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

            LiftNow(foot);
        }

        /// <summary>Lifts <paramref name="foot"/> at once and moves the stride clock so the step is its own.</summary>
        private void LiftNow(FootState foot)
        {
            bool left = foot == Left;
            Phase = left ? LeftPhaseOffset : RightPhaseOffset;
            _cycle++;
            if (left)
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
        /// A planted foot about to be out of reach (<see cref="GaitInput.LeftStretched"/>) steps now. With the other foot
        /// still in the air (walking keeps a foot down), that one lands quickly first.
        /// </summary>
        private void TryReachStep(in GaitInput input, float dt)
        {
            bool left = (input.LeftStretched || Left.WantsStep || TrailsTooFar(Left, input)) && !Left.IsSwinging;
            bool right = (input.RightStretched || Right.WantsStep || TrailsTooFar(Right, input)) && !Right.IsSwinging;
            if (!left && !right)
            {
                return;
            }

            FootState foot = left && (!right || Left.PlantedTime >= Right.PlantedTime) ? Left : Right;
            FootState other = foot == Left ? Right : Left;
            if (foot.PlantedTime < Settings.IdleMinPlantedTime)
            {
                return;
            }

            if (CanLift(other))
            {
                LiftNow(foot);
            }
            else if (!other.IsStumble)
            {
                HurrySwing(other, Settings.HurriedLanding);
            }
        }

        /// <summary>
        /// Running, a planted foot more than <see cref="GaitSettings.RunMaxTrail"/> behind the body: it lifts before the
        /// leg stretches out after it.
        /// </summary>
        private bool TrailsTooFar(FootState foot, in GaitInput input)
        {
            if (RunBlend < 0.5f || Speed < Settings.MoveThreshold)
            {
                return false;
            }

            Vector3 behind = input.RootPosition - foot.PlantPoint;
            behind.y = 0f;
            return Vector3.Dot(behind, _planarVelocity / Speed) > Settings.RunMaxTrail;
        }

        /// <summary>
        /// Makes a swing land within <paramref name="remaining"/> seconds (no quicker than
        /// <see cref="GaitSettings.MinSwingDuration"/> for a whole swing) without moving the foot this frame: it keeps its
        /// progress and covers the rest faster.
        /// </summary>
        private void HurrySwing(FootState foot, float remaining)
        {
            float progress = Mathf.Clamp01(foot.SwingElapsed / foot.SwingDuration);
            float left = Mathf.Max(remaining, Settings.MinSwingDuration * (1f - progress));
            if (foot.SwingDuration - foot.SwingElapsed <= left || progress >= 0.999f)
            {
                return;
            }

            foot.SwingDuration = left / (1f - progress);
            foot.SwingElapsed = progress * foot.SwingDuration;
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

            float left = WoundTwist(Left, input);
            float right = WoundTwist(Right, input);
            return left <= 0f && right <= 0f ? null : left >= right ? Left : Right;
        }

        /// <summary>A planted foot's twist from the body when it is at the limit, else 0.</summary>
        private float WoundTwist(FootState foot, in GaitInput input)
        {
            float twist = Mathf.Abs(Mathf.DeltaAngle(foot.PlantYaw, input.RootYaw));
            return !foot.IsSwinging && twist >= _twistLimit - 0.5f ? twist : 0f;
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
            float leftError = Left.WantsStep ? 2f : CorrectionError(Left, input);
            float rightError = Right.WantsStep ? 2f : CorrectionError(Right, input);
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
            foot.SwingOwnSide = -1f;
            foot.SwingClear = 0f;
            foot.SwingRoundEnd = 0f;
            foot.SwingElapsed = 0f;
            foot.SwingDuration = Mathf.Max(0.05f, duration);
            foot.SwingHeight = height;
            foot.SwingLiftFrom = 0f;
            foot.IsStumble = false;
            foot.Pivoted = 0f;
            foot.WantsStep = false;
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
                    float turned = Mathf.MoveTowardsAngle(foot.PlantYaw, input.RootYaw - (Mathf.Sign(twist) * TwistLimit), MaxSwingTurnRate * dt);
                    float turn = Mathf.DeltaAngle(foot.PlantYaw, turned);
                    float allowed = Mathf.Max(0f, Settings.MaxPlantPivot - foot.Pivoted);
                    // Never further from the body than MaxFootTwist, whatever the stance has turned already.
                    float over = Mathf.Max(0f, Mathf.Abs(Mathf.DeltaAngle(foot.PlantYaw, input.RootYaw)) - Settings.MaxFootTwist);
                    allowed = Mathf.Max(allowed, over);
                    float applied = Mathf.Clamp(turn, -allowed, allowed);
                    foot.Pivoted += Mathf.Abs(applied);
                    // Ask for the step early, while there is still room to turn until it comes.
                    foot.WantsStep |= Mathf.Abs(turn) > allowed || foot.Pivoted > Settings.PivotStepAt;
                    foot.PlantYaw += applied;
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

            bool firstTick = foot.SwingElapsed <= 0f;
            if (foot.IsGaitStep && IsMoving)
            {
                // A stride step lands by the time its swing window closes. Speeding up closes it sooner, so a first step
                // planned while the body was still slow keeps up instead of leaving the planted foot far behind.
                float footPhase = Mathf.Repeat(Phase - (foot == Left ? LeftPhaseOffset : RightPhaseOffset), 1f);
                float window = 1f - DutyFactor;
                if (footPhase < window)
                {
                    HurrySwing(foot, ((window - footPhase) / Mathf.Max(0.05f, StrideFrequency)) + dt);
                }
            }

            foot.SwingElapsed += dt;
            float t = Mathf.Clamp01(foot.SwingElapsed / foot.SwingDuration);
            // A stumble's landing was fixed when it started.
            if (!foot.IsStumble && (t < RetargetUntil || firstTick))
            {
                Retarget(foot, other, input, probe, firstTick ? float.PositiveInfinity : Settings.MaxRetargetSpeed * dt);
            }

            float s = t * t * (3f - (2f * t));
            Vector3 from = foot.SwingFromPoint;
            Vector3 to = foot.TargetPoint;
            Vector3 point = Vector3.Lerp(from, to, s) + (foot.SwingBulge * Mathf.Sin(t * Mathf.PI));
            point = FootLanding.KeepSwingClear(Settings, foot, other, point, to, t, input.RootYaw, dt);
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
                foot.Landed = true;
                foot.LandedStumble = foot.IsStumble;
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
            // A foot lifted wound past the limit comes back at the swing's turn rate instead of snapping to it.
            float allowed = Mathf.Max(max, Mathf.Abs(twist) - (MaxSwingTurnRate * dt));
            float wanted = Mathf.DeltaAngle(input.RootYaw, Mathf.LerpAngle(foot.SwingFromYaw, foot.TargetYaw, s));
            wanted = Mathf.Clamp(twist + Mathf.DeltaAngle(twist, wanted), -max, max);
            twist = Mathf.Clamp(Mathf.MoveTowards(twist, wanted, MaxSwingTurnRate * dt), -allowed, allowed);
            return input.RootYaw + twist;
        }

        /// <summary>Re-aims the swing; the landing spot moves at most <paramref name="maxMove"/> metres this tick.</summary>
        private void Retarget(FootState foot, FootState other, in GaitInput input, GroundProbe probe, float maxMove)
        {
            Vector3 point;
            float yaw;
            if (foot.IsGaitStep && _stopping)
            {
                // The body coasts about its velocity times IntentResponse further: land at the standing spot there, so one
                // closing step ends the walk instead of a stride and then correction steps.
                Vector3 stop = input.RootPosition + (_planarVelocity * Settings.IntentResponse);
                yaw = input.RootYaw;
                point = FootLanding.KeepFeetApart(Settings, foot, other, IdleRestSpot(foot, stop, yaw), stop, yaw, Settings.MaxSideStepPull);
                foot.SwingBulge = Vector3.MoveTowards(foot.SwingBulge, Bulge(foot, other, point, stop, yaw, input), maxMove);
            }
            else if (foot.IsGaitStep)
            {
                float remaining = Mathf.Max(0f, foot.SwingDuration - foot.SwingElapsed);
                float frequency = Mathf.Max(0.05f, StrideFrequency);
                float stanceTime = DutyFactor / frequency;
                yaw = input.RootYaw + Mathf.Clamp(input.YawRate * remaining, -60f, 60f);
                Vector3 landingVelocity = FootLanding.PredictTravel(Settings, input, remaining, out Vector3 travel);
                Vector3 landingRoot = input.RootPosition + travel;
                float halfWidth = Mathf.Lerp(Settings.WalkHalfWidth, Settings.RunHalfWidth, RunBlend);
                Vector3 hipSpot = FootLanding.RestSpot(foot, landingRoot, yaw, halfWidth);
                float leadFraction = Mathf.Lerp(Settings.LeadFraction, Settings.RunLeadFraction, RunBlend);
                Vector3 lead = Vector3.ClampMagnitude(landingVelocity * (stanceTime * leadFraction), Settings.MaxStepReach) * LimpShare(foot, Settings.LimpStepShare);
                point = hipSpot + lead;
                float strafing = OffAxis(_planarVelocity, input.RootYaw);
                float pull = Mathf.Lerp(Settings.MaxSideStepPull, Mathf.Max(Settings.MaxSideStepPull, Settings.StrafeSideStepPull), strafing);
                pull = Mathf.Lerp(pull, Mathf.Max(Settings.MaxSideStepPull, Settings.TurningSideStepPull), _turningShare);
                point = FootLanding.KeepFeetApart(Settings, foot, other, point, landingRoot, yaw, pull);
                foot.SwingBulge = Vector3.MoveTowards(foot.SwingBulge, Bulge(foot, other, point, landingRoot, yaw, input), maxMove);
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
        /// How a swing bows on its way to <paramref name="target"/>: round the end of the other leg when its path would cross it,
        /// otherwise round the other foot when it crosses over.
        /// </summary>
        private Vector3 Bulge(FootState foot, FootState other, Vector3 target, Vector3 landingRoot, float landingYaw, in GaitInput input)
        {
            Vector3 past = FootLanding.BulgePast(Settings, foot, other, target, landingRoot, landingYaw);
            // The bow round the other leg is a running catch-up's (hard stops and 180s at a run, so from the recent run, not this
            // tick's speed). Walking turns and strafes keep the crossing bulge: the bow's quick sideways start and finish brought
            // their shins together (locomotion metrics).
            float running = Mathf.InverseLerp(0.05f, 0.3f, _recentRun);
            if (running <= 0f)
            {
                return past;
            }

            float halfWidth = Mathf.Lerp(Settings.WalkHalfWidth, Settings.RunHalfWidth, RunBlend);
            Vector3 ownHip = FootLanding.RestSpot(foot, input.RootPosition, input.RootYaw, halfWidth);
            Vector3 otherHip = FootLanding.RestSpot(other, input.RootPosition, input.RootYaw, halfWidth);
            float t = Mathf.Clamp01(foot.SwingElapsed / Mathf.Max(0.05f, foot.SwingDuration));
            Vector3 roundLeg = FootLanding.BulgeRoundLeg(Settings, foot, other, target, ownHip, otherHip, t * t * (3f - (2f * t)));
            return roundLeg != Vector3.zero ? Vector3.Lerp(past, roundLeg, running) : past;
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
            foot.Landed = false;
            foot.Pivoted = 0f;
            foot.WantsStep = false;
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
