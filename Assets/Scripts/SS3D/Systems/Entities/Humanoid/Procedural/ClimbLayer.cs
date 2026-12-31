using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Climbing onto furniture and dropping off it (catalog U45), laid over the finished standing pose. The game moves the root
    /// at once: to the edge as the climb starts, onto the top as it ends, and down to the floor off an edge. The body shows the
    /// way between.
    /// <para>
    /// Climbing, everything is placed from the furniture's edge, not from the root: the free hands go flat on the top, the hips
    /// dip and are pushed up over it, and one foot steps up beside the hands. On top the other foot follows, the body crouches
    /// until it has its balance and stands up. A root that jumps while it climbs, or a climb that starts, stops or goes on to the
    /// next part, eases from the pose shown last (<see cref="Begin"/>), whichever this peer hears of first.
    /// </para>
    /// <para>
    /// Off an edge the step puts the root on the floor in one tick. The body's own pose goes down with it
    /// (<see cref="TakesDrop"/>) and is drawn that much higher, falling, and gives in the knees as it lands.
    /// </para>
    /// </summary>
    internal sealed class ClimbLayer
    {
        /// <summary>A root that comes down faster than this, m/s, dropped: a walk down steps doesn't.</summary>
        private const float DropSpeed = 4f;
        private const float LongestDrop = 2f;
        /// <summary>How fast a drop speeds up, m/s²: twice what a body falls at, so a step off a table takes a quarter of a second.</summary>
        private const float DropPull = 20f;
        /// <summary>The knees give this much per m/s of the landing, metres, at most <see cref="DeepestGive"/>.</summary>
        private const float GivePerSpeed = 0.022f;
        private const float DeepestGive = 0.12f;
        private const float GiveSeconds = 0.38f;
        /// <summary>A root that jumps further than this in a frame, metres, was placed.</summary>
        private const float JumpDistance = 0.15f;

        private const float StartSeconds = 0.35f;
        private const float StopSeconds = 0.35f;
        private const float OntoTopSeconds = 0.18f;

        /// <summary>The crouch's hips over the feet, as a share of the stance's.</summary>
        private const float CrouchShare = 0.5f;
        private const float LeadFootIn = 0.2f;
        private const float FootSide = 0.11f;
        private const float TrailFootOut = 0.2f;
        private const float TrailFootBelow = 0.3f;
        private const float HandIn = 0.09f;
        private const float HandSideways = 0.21f;
        private const float WristHeight = 0.045f;
        /// <summary>
        /// Degrees an arm that holds nothing comes forward, and out to its side, per degree of the lean: past hanging straight down
        /// from a bent body, held out for balance.
        /// </summary>
        private const float ArmForward = 1.5f;
        private const float ArmOut = 0.4f;
        private const float StandUpBegins = 1.05f;
        private const float StandUpEnds = 1.95f;

        // The climb, by how much of it is done.
        /// <summary>The hips' height above the stance's while the feet are down, metres.</summary>
        private readonly AnimationCurve _dip = Smooth((0f, 0f), (0.16f, -0.05f), (0.42f, -0.15f), (0.56f, -0.1f), (1f, 0f));
        /// <summary>How much of the way from the floor to the crouch on the edge the hips have been pushed.</summary>
        private readonly AnimationCurve _push = Smooth((0f, 0f), (0.44f, 0f), (0.72f, 0.72f), (1f, 1f));
        /// <summary>The hips over the edge, metres in from it (behind it below 0), from where the body stands to climb.</summary>
        private readonly AnimationCurve _over = Smooth((0f, 0f), (0.18f, -0.06f), (0.44f, -0.09f), (0.75f, 0.14f), (1f, 0.36f));
        private readonly AnimationCurve _climbLean = Smooth((0f, 0f), (0.16f, 26f), (0.42f, 40f), (0.72f, 34f), (1f, 46f));

        // On top, by seconds.
        private readonly AnimationCurve _topLean = Smooth((0f, 46f), (0.35f, 40f), (0.9f, 34f), (1.3f, 24f), (1.9f, 0f));

        private Transform[] _bones;
        private Quaternion[] _shown;
        private Quaternion[] _from;
        private Vector3 _shownHips;
        private Quaternion _shownHipsRotation;
        private Vector3 _fromHips;
        private Quaternion _fromHipsRotation;
        private bool _hasShown;

        private ClimbPhase _phase;
        private Vector3 _edge;
        private Vector3 _outward;
        private bool _hasEdge;
        private Vector3 _lastRoot;
        private bool _hasRoot;

        /// <summary>1 at the start of a carry from the pose shown before, 0 once it has eased out.</summary>
        private float _carry;
        private float _carrySeconds = 1f;

        /// <summary>How far above its root the body is still drawn after a drop, metres, and how fast that closes.</summary>
        private float _aloft;
        private float _fallSpeed;
        private float _give;
        private float _giveTime = GiveSeconds;

        /// <summary>The body climbs, or eases in or out of it: the furniture places it, not its walk.</summary>
        public bool Climbs => _phase != ClimbPhase.None || _carry > 0f;

        /// <summary>It poses every frame meanwhile.</summary>
        public bool Active => Climbs || _aloft > 0f || _giveTime < GiveSeconds;

        /// <summary>The moving grid under the body, or a drop, took it along, and the pose it eases from with it.</summary>
        public void Carry(in GridShift shift)
        {
            _shownHips = shift.Point(_shownHips);
            _shownHipsRotation = shift.Rotation(_shownHipsRotation);
            _fromHips = shift.Point(_fromHips);
            _fromHipsRotation = shift.Rotation(_fromHipsRotation);
            _edge = shift.Point(_edge);
            _outward = shift.Direction(_outward);
            _lastRoot = shift.Point(_lastRoot);
        }

        /// <summary>
        /// Before the root's move is read: whether it dropped off something since last frame. The body's planted feet and springs
        /// are to go down by <paramref name="drop"/> with it, and the finished pose is drawn that much higher, falling.
        /// </summary>
        public bool TakesDrop(ProceduralFrame frame, float dt, out GridShift drop)
        {
            drop = default;
            Vector3 root = frame.Root.position;
            float fell = _lastRoot.y - root.y;
            Vector3 across = root - _lastRoot;
            across.y = 0f;
            bool drops = _hasRoot && frame.Standing && !frame.State.Floating && !frame.State.HasSeat
                && fell > DropSpeed * dt && fell < LongestDrop && across.sqrMagnitude < 1f
                && (_aloft > 0f || ClimbRules.IsOffFloor(_lastRoot.y));
            _hasRoot = true;
            if (!drops)
            {
                // Kept for the climb's own look at the root (Apply), which takes it from there.
                _lastRoot.y = _phase == ClimbPhase.None ? root.y : _lastRoot.y;
                return false;
            }

            _aloft += fell;
            frame.Blends.PlaceFloor(frame.Blends.FloorY - fell);
            drop = new GridShift(new GridFrame(Vector3.zero, 0f), new GridFrame(Vector3.down * fell, 0f));
            return true;
        }

        /// <summary>
        /// Knocked off it: the ragdoll takes the body from the pose shown. Nothing here poses a ragdoll, so what it showed last must
        /// go, or the body eases out of its old climb as it gets up.
        /// </summary>
        public void Forget()
        {
            _phase = ClimbPhase.None;
            (_carry, _aloft, _fallSpeed, _giveTime) = (0f, 0f, 0f, GiveSeconds);
            (_hasEdge, _hasShown, _hasRoot) = (false, false, false);
        }

        /// <summary>Poses the climb over the finished pose, then the fall of a drop.</summary>
        public void Apply(ProceduralFrame frame, float dt)
        {
            Ensure(frame.Rig);
            Vector3 root = frame.Root.position;
            if (!frame.Standing)
            {
                Forget();
                return;
            }

            ClimbPhase phase = frame.State.Climb;
            bool jumped = (root - _lastRoot).sqrMagnitude > JumpDistance * JumpDistance;
            _lastRoot = root;
            if (_hasShown && phase != _phase)
            {
                Begin(phase == ClimbPhase.Climbing ? StartSeconds : phase == ClimbPhase.Recovering ? OntoTopSeconds : StopSeconds);
            }
            else if (_hasShown && jumped && Climbs)
            {
                Begin(Mathf.Max(_carry * _carrySeconds, OntoTopSeconds));
            }

            _phase = phase;
            if (phase == ClimbPhase.None)
            {
                _hasEdge = false;
            }
            else
            {
                FindEdge(frame, phase);
                if (phase == ClimbPhase.Climbing)
                {
                    PoseClimb(frame);
                }
                else
                {
                    PoseOnTop(frame);
                }
            }

            if (_carry > 0f)
            {
                CarryFrom(frame.Rig, Mathf.SmoothStep(0f, 1f, _carry));
                _carry = Mathf.Max(0f, _carry - (dt / _carrySeconds));
            }

            Give(frame, dt);
            Remember(frame.Rig);
            Fall(frame.Rig, dt);
        }

        private static AnimationCurve Smooth(params (float Time, float Value)[] keys)
        {
            AnimationCurve curve = new();
            foreach ((float time, float value) in keys)
            {
                curve.AddKey(new Keyframe(time, value));
            }

            // The ends stay flat: a climb starts and ends at rest.
            for (int i = 1; i < curve.length - 1; i++)
            {
                curve.SmoothTangents(i, 0f);
            }

            return curve;
        }

        /// <summary>
        /// The edge climbed over, from where the body stands to climb it: read while it is still on the floor, and kept once it is
        /// up. A body first seen on top (a late joiner's) came over the nearest one.
        /// </summary>
        private void FindEdge(ProceduralFrame frame, ClimbPhase phase)
        {
            ClimbSurface top = frame.State.ClimbTop;
            Vector3 root = frame.Root.position;
            bool below = top.Height - root.y > ClimbRules.StepHeight;
            if (!_hasEdge || (phase == ClimbPhase.Climbing && below))
            {
                _edge = top.NearestEdge(root, out _outward);
                _hasEdge = true;
            }
        }

        /// <summary>From standing at the edge to crouched on it, one foot up and the other still hanging.</summary>
        private void PoseClimb(ProceduralFrame frame)
        {
            ProceduralRig rig = frame.Rig;
            float done = Mathf.Clamp01(frame.State.ClimbElapsed / Mathf.Max(0.05f, frame.State.ClimbSeconds));
            Vector3 ahead = -_outward;
            Vector3 right = Vector3.Cross(Vector3.up, ahead);
            Legs legs = Legs.Of(rig);

            float stance = frame.Measure.HipsPosition.y;
            float push = _push.Evaluate(done);
            Vector3 hips = rig.Hips.position;
            float height = Mathf.Lerp(hips.y + _dip.Evaluate(done), _edge.y + (stance * CrouchShare), push);
            // One that climbs from further back leans in the rest of the way.
            float further = Vector3.Dot(frame.Root.position - _edge, _outward) - ClimbRules.StandOff;
            hips += ahead * (_over.Evaluate(done) + (further * ProceduralMath.SmoothStep(0.05f, 0.45f, done)));
            hips.y = height;
            Lean(frame, hips, _climbLean.Evaluate(done), ahead, ProceduralMath.SmoothStep(0f, 0.15f, done));

            // The right foot goes up in front of the furniture first, then in over it.
            float up = ProceduralMath.SmoothStep(0.5f, 0.7f, done);
            float over = ProceduralMath.SmoothStep(0.58f, 0.8f, done);
            Vector3 lead = OnTop(right, ahead, LeadFootIn, FootSide, legs.RightAnkleHeight(frame));
            Vector3 ankle = Vector3.Lerp(legs.Right, lead, over);
            ankle.y = Mathf.Lerp(legs.Right.y, lead.y, up) + (0.1f * Mathf.Sin(Mathf.PI * ProceduralMath.SmoothStep(0.5f, 0.82f, done)));
            Place(rig.LegRight, ankle, legs.RightFoot, KneePole(ahead, right, 1f), right, 25f * Mathf.Sin(Mathf.PI * up));

            // The left pushes off, and hangs behind.
            float leave = ProceduralMath.SmoothStep(0.62f, 1f, done);
            Vector3 trail = _edge + (_outward * TrailFootOut) - (right * FootSide) + (Vector3.down * TrailFootBelow);
            Place(rig.LegLeft, Vector3.Lerp(legs.Left, trail, leave), legs.LeftFoot, KneePole(ahead, right, -1f), right, 50f * leave);

            float hold = ProceduralMath.SmoothStep(0.03f, 0.16f, done);
            HoldEdge(frame, rig.ArmLeft, rig.HandAxesLeft, -1f, frame.State.ClimbsWithLeft ? hold : 0f, right, ahead);
            HoldEdge(frame, rig.ArmRight, rig.HandAxesRight, 1f,
                frame.State.ClimbsWithRight ? hold * (1f - ProceduralMath.SmoothStep(0.86f, 1f, done)) : 0f, right, ahead);
        }

        /// <summary>On top: the other foot comes up, the body crouches there and then stands up.</summary>
        private void PoseOnTop(ProceduralFrame frame)
        {
            ProceduralRig rig = frame.Rig;
            // Timed for two seconds; a shorter one goes through it faster.
            float time = frame.State.ClimbElapsed * Mathf.Max(1f, StandUpEnds / Mathf.Max(0.05f, frame.State.ClimbSeconds));
            Vector3 ahead = -_outward;
            Vector3 right = Vector3.Cross(Vector3.up, ahead);
            Legs legs = Legs.Of(rig);

            float stands = ProceduralMath.SmoothStep(StandUpBegins, StandUpEnds, time);
            float arrives = ProceduralMath.SmoothStep(0f, 0.42f, time);
            float stance = frame.Measure.HipsPosition.y;
            Vector3 standing = rig.Hips.position;
            Vector3 onEdge = _edge + (ahead * (_over.Evaluate(1f) - ClimbRules.StandOff));
            Vector3 hips = Vector3.Lerp(onEdge, standing, arrives);
            // Finding its balance: a slow sway that dies away as it stands.
            float sway = (1f - stands) * arrives;
            hips += right * (0.025f * sway * Mathf.Sin(time * 5.2f));
            hips.y = Mathf.Lerp(_edge.y + (stance * CrouchShare), standing.y, stands);
            Lean(frame, hips, _topLean.Evaluate(time), ahead, 1f - ProceduralMath.SmoothStep(0f, 0.5f, time));

            Vector3 lead = OnTop(right, ahead, LeadFootIn, FootSide, legs.RightAnkleHeight(frame));
            float shuffle = ProceduralMath.SmoothStep(0.4f, 0.66f, time);
            Place(rig.LegRight, Vector3.Lerp(lead, legs.Right, shuffle) + (Vector3.up * (0.05f * Mathf.Sin(Mathf.PI * shuffle))), legs.RightFoot,
                KneePole(ahead, right, 1f), right, 0f);

            float up = ProceduralMath.SmoothStep(0f, 0.26f, time);
            float over = ProceduralMath.SmoothStep(0.1f, 0.42f, time);
            Vector3 trail = _edge + (_outward * TrailFootOut) - (right * FootSide) + (Vector3.down * TrailFootBelow);
            Vector3 ankle = Vector3.Lerp(trail, legs.Left, over);
            ankle.y = Mathf.Lerp(trail.y, legs.Left.y, up) + (0.09f * Mathf.Sin(Mathf.PI * ProceduralMath.SmoothStep(0f, 0.44f, time)));
            Place(rig.LegLeft, ankle, legs.LeftFoot, KneePole(ahead, right, -1f), right, 50f * (1f - over));

            HoldEdge(frame, rig.ArmLeft, rig.HandAxesLeft, -1f,
                frame.State.ClimbsWithLeft ? 1f - ProceduralMath.SmoothStep(0.12f, 0.45f, time) : 0f, right, ahead);
        }

        private Vector3 OnTop(Vector3 right, Vector3 ahead, float forward, float sideways, float up) =>
            _edge + (ahead * forward) + (right * sideways) + (Vector3.up * up);

        private static Vector3 KneePole(Vector3 ahead, Vector3 right, float side) => (ahead + (right * (0.35f * side)) + (Vector3.up * 0.25f)).normalized;

        /// <summary>
        /// Puts the hips there, the trunk leaning <paramref name="degrees"/> forward from them, the head keeping up most of its look
        /// ahead and the arms out in front. <paramref name="faces"/> of the way it faces the furniture, however the root still turns.
        /// </summary>
        private static void Lean(ProceduralFrame frame, Vector3 hips, float degrees, Vector3 ahead, float faces)
        {
            ProceduralRig rig = frame.Rig;
            float yaw = Vector3.SignedAngle(frame.Root.forward, ahead, Vector3.up) * faces;
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
            Vector3 across = turn * frame.Root.right;
            rig.Hips.SetPositionAndRotation(hips, Quaternion.AngleAxis(degrees * 0.4f, across) * turn * rig.Hips.rotation);
            rig.Spine.rotation = Quaternion.AngleAxis(degrees * 0.35f, across) * rig.Spine.rotation;
            rig.Chest.rotation = Quaternion.AngleAxis(degrees * 0.25f, across) * rig.Chest.rotation;
            rig.Neck.rotation = Quaternion.AngleAxis(-degrees * 0.3f, across) * rig.Neck.rotation;
            rig.Head.rotation = Quaternion.AngleAxis(-degrees * 0.35f, across) * rig.Head.rotation;
            Quaternion forward = Quaternion.AngleAxis(-degrees * ArmForward, across);
            rig.ArmLeft.Upper.rotation = Quaternion.AngleAxis(-degrees * ArmOut, ahead) * forward * rig.ArmLeft.Upper.rotation;
            rig.ArmRight.Upper.rotation = Quaternion.AngleAxis(degrees * ArmOut, ahead) * forward * rig.ArmRight.Upper.rotation;
        }

        /// <summary>The ankle there, the foot as the stance has it but tipped <paramref name="toesDown"/> degrees.</summary>
        private static void Place(TwoBoneChain leg, Vector3 ankle, Quaternion foot, Vector3 knee, Vector3 right, float toesDown)
        {
            leg.Solve(ankle, knee);
            leg.End.rotation = Quaternion.AngleAxis(toesDown, right) * foot;
        }

        /// <summary>A hand flat on the top just in from the edge, the fingers pointing in over it.</summary>
        private void HoldEdge(ProceduralFrame frame, TwoBoneChain arm, HandAxes axes, float side, float weight, Vector3 right, Vector3 ahead)
        {
            if (weight <= 0f)
            {
                return;
            }

            Quaternion hand = arm.End.rotation;
            Vector3 elbow = ((right * (side * 0.8f)) - ahead + (Vector3.up * 0.1f)).normalized;
            arm.Solve(OnTop(right, ahead, HandIn, HandSideways * side, WristHeight * frame.Rig.BodyScale), elbow, weight);
            if (axes.IsValid)
            {
                Quaternion flat = axes.TurnToward(arm.End, (ahead + (right * (0.25f * side))).normalized, Vector3.down) * arm.End.rotation;
                arm.End.rotation = Quaternion.Slerp(hand, flat, weight);
            }
        }

        /// <summary>The knees give as a drop lands: the hips sink and come back over planted feet.</summary>
        private void Give(ProceduralFrame frame, float dt)
        {
            if (_giveTime >= GiveSeconds || Climbs)
            {
                _giveTime = GiveSeconds;
                return;
            }

            _giveTime += dt;
            float sink = _give * ProceduralMath.SmoothStep(0f, 0.09f, _giveTime) * (1f - ProceduralMath.SmoothStep(0.11f, GiveSeconds, _giveTime));
            ProceduralRig rig = frame.Rig;
            Legs legs = Legs.Of(rig);
            rig.Hips.position += Vector3.down * sink;
            rig.LegLeft.Shift(legs.Left);
            rig.LegLeft.End.rotation = legs.LeftFoot;
            rig.LegRight.Shift(legs.Right);
            rig.LegRight.End.rotation = legs.RightFoot;
        }

        private void Fall(ProceduralRig rig, float dt)
        {
            if (_aloft <= 0f)
            {
                return;
            }

            _fallSpeed += DropPull * dt;
            _aloft -= _fallSpeed * dt;
            if (_aloft > 0f)
            {
                rig.Hips.position += Vector3.up * _aloft;
                return;
            }

            _give = Mathf.Min(DeepestGive, _fallSpeed * GivePerSpeed);
            _giveTime = 0f;
            _aloft = 0f;
            _fallSpeed = 0f;
        }

        private void Ensure(ProceduralRig rig)
        {
            if (_bones != null)
            {
                return;
            }

            _bones = rig.WholeBodyBones();
            _shown = new Quaternion[_bones.Length];
            _from = new Quaternion[_bones.Length];
        }

        /// <summary>Starts easing from the pose shown last frame into what the body poses now, over <paramref name="seconds"/>.</summary>
        private void Begin(float seconds)
        {
            System.Array.Copy(_shown, _from, _shown.Length);
            _fromHips = _shownHips;
            _fromHipsRotation = _shownHipsRotation;
            _carry = 1f;
            _carrySeconds = Mathf.Max(0.05f, seconds);
        }

        private void Remember(ProceduralRig rig)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _shown[i] = _bones[i].localRotation;
            }

            _shownHips = rig.Hips.position;
            _shownHipsRotation = rig.Hips.rotation;
            _hasShown = true;
        }

        /// <summary>The pose shown before, <paramref name="weight"/> of the way (1 is all of it).</summary>
        private void CarryFrom(ProceduralRig rig, float weight)
        {
            rig.Hips.SetPositionAndRotation(
                Vector3.Lerp(rig.Hips.position, _fromHips, weight),
                Quaternion.Slerp(rig.Hips.rotation, _fromHipsRotation, weight));
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _from[i], weight);
            }
        }

        /// <summary>Where the finished pose has the feet, before the hips are moved over them.</summary>
        private readonly struct Legs
        {
            public readonly Vector3 Left;
            public readonly Vector3 Right;
            public readonly Quaternion LeftFoot;
            public readonly Quaternion RightFoot;

            private Legs(ProceduralRig rig)
            {
                rig.LegLeft.End.GetPositionAndRotation(out Left, out LeftFoot);
                rig.LegRight.End.GetPositionAndRotation(out Right, out RightFoot);
            }

            public static Legs Of(ProceduralRig rig) => new(rig);

            /// <summary>The right ankle over the ground its foot is on.</summary>
            public float RightAnkleHeight(ProceduralFrame frame) => frame.Measure.Right.AnkleRoot.y;
        }
    }
}
