using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A throw, posed in code (the owner, 2026-11-30: livelier, close targets thrown from below and far ones from above).
    /// The body winds up, whips through the release at the game's release time and follows through: the hips drop and drive
    /// forward, the foot opposite the throwing arm steps in, the torso twists back and then past the target, the throwing
    /// hand travels a path about its shoulder and the other arm points, then pulls back. Hands are written in arm lengths
    /// from their own shoulder (out to that arm's side, up, toward the target), hips in metres at full height. The legs
    /// keep walking under a throw on the move, without the step. A short wind-up, through the release, one follow-through
    /// and straight back to rest: no beat, overshoot or bounce (the owner asked for it quick but not intense). Before it,
    /// throw mode holds the body readied (<see cref="ThrowReady"/>); a throw out of that coils a little deeper first.
    /// </summary>
    internal sealed class ThrowMotion
    {
        private const float BlendInSeconds = 0.05f;
        private const float BlendOutSeconds = 0.14f;
        /// <summary>The torso turns toward a target off its facing by up to this, degrees.</summary>
        private const float MaxAimTwist = 70f;
        /// <summary>How the torso's twist is shared up the body.</summary>
        private const float HipsTwist = 0.35f;
        private const float SpineTwist = 0.3f;
        private const float ChestTwist = 0.35f;
        private const float StepLiftMetres = 0.05f;
        /// <summary>A throw out of a ready coils to its wind-up and this much further, turned and dipped, before it goes.</summary>
        private const float CoilTwist = 3f;
        private static readonly Vector3 CoilDip = new(0f, -0.02f, -0.015f);
        /// <summary>A ready held less than this is not worth starting from.</summary>
        private const float LeastReady = 0.05f;
        /// <summary>The head looks where the throw goes, this much of the way and no further than these, degrees.</summary>
        private const float LookWeight = 0.8f;
        private const float MaxLookYaw = 60f;
        private const float MaxLookPitch = 30f;
        private const float LeanPerDegreeUp = 0.2f;

        /// <summary>One moment of a throw, its time in seconds from the release.</summary>
        public readonly struct Key
        {
            public Key(float time, Vector3 hand, Vector3 elbow, Vector3 offHand, float twist, float lean, Vector3 hips, float step)
            {
                Time = time;
                Hand = hand;
                Elbow = elbow;
                OffHand = offHand;
                Twist = twist;
                Lean = lean;
                Hips = hips;
                Step = step;
            }

            public float Time { get; }
            public Vector3 Hand { get; }
            public Vector3 Elbow { get; }
            public Vector3 OffHand { get; }
            /// <summary>Degrees the throwing shoulder is turned back.</summary>
            public float Twist { get; }
            /// <summary>Degrees the torso leans toward the target.</summary>
            public float Lean { get; }
            public Vector3 Hips { get; }
            /// <summary>0 with the front foot where the gait has it, 1 stepped in.</summary>
            public float Step { get; }

            /// <summary><paramref name="t"/> of the way from <paramref name="a"/> to <paramref name="b"/>, past it above 1.</summary>
            public static Key Lerp(Key a, Key b, float t) => new(Mathf.LerpUnclamped(a.Time, b.Time, t),
                Vector3.LerpUnclamped(a.Hand, b.Hand, t), Vector3.LerpUnclamped(a.Elbow, b.Elbow, t),
                Vector3.LerpUnclamped(a.OffHand, b.OffHand, t), Mathf.LerpUnclamped(a.Twist, b.Twist, t),
                Mathf.LerpUnclamped(a.Lean, b.Lean, t), Vector3.LerpUnclamped(a.Hips, b.Hips, t),
                Mathf.LerpUnclamped(a.Step, b.Step, t));

            public Key At(float time) => new(time, Hand, Elbow, OffHand, Twist, Lean, Hips, Step);

            public Key Stepped(float step) => new(Time, Hand, Elbow, OffHand, Twist, Lean, Hips, step);

            public Key Nudged(Vector3 hand, float twist, Vector3 hips) =>
                new(Time, Hand + hand, Elbow, OffHand, Twist + twist, Lean, Hips + hips, Step);

            /// <summary>Aimed <paramref name="pitch"/> degrees up: the free hand points that high and the torso leans away from it.</summary>
            public Key Tilted(float pitch)
            {
                float sin = Mathf.Sin(pitch * Mathf.Deg2Rad);
                float cos = Mathf.Cos(pitch * Mathf.Deg2Rad);
                Vector3 off = new(OffHand.x, (OffHand.y * cos) + (OffHand.z * sin), (OffHand.z * cos) - (OffHand.y * sin));
                return new Key(Time, Hand, Elbow, off, Twist, Lean - (pitch * LeanPerDegreeUp), Hips, Step);
            }
        }

        /// <summary>The held ready, from below or from above, for a target <paramref name="reach"/> of the way to the furthest.</summary>
        public static Key Ready(bool underhand, float reach) => underhand
            ? Key.Lerp(ReadyBelowNear, ReadyBelowFar, reach)
            : Key.Lerp(ReadyAboveNear, ReadyAboveFar, reach);

        // Elbows point down or back, never out to the side, or the arm reads as a wing (the owner, 2026-11-30: "angles are
        // weird"). From behind the head, over the top, down across the body.
        private static readonly Key[] Overhand =
        {
            new(-0.22f, new Vector3(0.35f, -0.9f, 0.1f), new Vector3(0.4f, -0.3f, -0.9f), new Vector3(0.2f, -0.92f, 0.15f), 0f, 0f, Vector3.zero, 0f),
            new(-0.11f, new Vector3(0.42f, 0.44f, -0.4f), new Vector3(0.5f, -0.75f, -0.3f), new Vector3(0.18f, -0.25f, 0.9f), 30f, -9f, new Vector3(0.015f, -0.025f, -0.05f), 0.25f),
            new(0f, new Vector3(0.22f, 0.62f, 0.72f), new Vector3(1f, -0.3f, -0.1f), new Vector3(0.32f, -0.9f, 0.15f), -8f, 8f, new Vector3(0f, -0.02f, 0.06f), 1f),
            new(0.11f, new Vector3(-0.25f, -0.35f, 0.72f), new Vector3(0.8f, -0.55f, -0.1f), new Vector3(0.3f, -0.92f, -0.22f), -24f, 18f, new Vector3(-0.01f, -0.05f, 0.08f), 1f),
            new(0.36f, new Vector3(0.35f, -0.9f, 0.1f), new Vector3(0.4f, -0.3f, -0.9f), new Vector3(0.2f, -0.95f, 0.1f), 0f, 0f, Vector3.zero, 0f),
        };

        // A straight arm swung back, then up from below.
        private static readonly Key[] Underhand =
        {
            new(-0.22f, new Vector3(0.3f, -0.93f, 0.1f), new Vector3(0.3f, -0.2f, -1f), new Vector3(0.2f, -0.92f, 0.1f), 0f, 0f, Vector3.zero, 0f),
            new(-0.11f, new Vector3(0.18f, -0.8f, -0.67f), new Vector3(0f, 0.1f, -1f), new Vector3(0.28f, -0.5f, 0.78f), 18f, 17f, new Vector3(0.015f, -0.085f, -0.025f), 0.25f),
            new(0f, new Vector3(0.18f, -0.8f, 0.57f), new Vector3(0.25f, -0.2f, -1f), new Vector3(0.35f, -0.92f, 0f), -4f, 10f, new Vector3(0f, -0.065f, 0.05f), 1f),
            new(0.11f, new Vector3(0.12f, -0.15f, 0.93f), new Vector3(0.35f, -1f, -0.1f), new Vector3(0.35f, -0.9f, -0.1f), -10f, 0f, new Vector3(0f, -0.02f, 0.065f), 1f),
            new(0.36f, new Vector3(0.3f, -0.93f, 0.1f), new Vector3(0.3f, -0.2f, -1f), new Vector3(0.2f, -0.95f, 0.1f), 0f, 0f, Vector3.zero, 0f),
        };

        // Held ready (ThrowReady), for the nearest and the furthest target. From above: the elbow about a hand below the
        // shoulder, the forearm up beside the head. From below: the arm back and nearly straight.
        private static readonly Key ReadyAboveNear = new(-0.22f, new Vector3(0.42f, 0.28f, -0.14f), new Vector3(0.5f, -0.75f, -0.4f),
            new Vector3(0.2f, -0.4f, 0.82f), 14f, -3f, new Vector3(0.01f, -0.012f, -0.025f), 1f);

        private static readonly Key ReadyAboveFar = new(-0.22f, new Vector3(0.43f, 0.36f, -0.3f), new Vector3(0.5f, -0.75f, -0.4f),
            new Vector3(0.18f, -0.25f, 0.9f), 24f, -7f, new Vector3(0.015f, -0.018f, -0.04f), 1f);

        private static readonly Key ReadyBelowNear = new(-0.22f, new Vector3(0.2f, -0.97f, -0.4f), new Vector3(0f, 0.1f, -1f),
            new Vector3(0.2f, -0.65f, 0.72f), 10f, 12f, new Vector3(0.012f, -0.055f, -0.015f), 1f);

        private static readonly Key ReadyBelowFar = new(-0.22f, new Vector3(0.19f, -0.9f, -0.57f), new Vector3(0f, 0.1f, -1f),
            new Vector3(0.2f, -0.55f, 0.8f), 15f, 15f, new Vector3(0.015f, -0.072f, -0.02f), 1f);

        private static readonly Vector3 OffElbow = new(0.45f, -0.7f, -0.55f);

        private readonly ThrowReady _ready = new();
        private Key[] _keys;
        private bool _underhand;
        private float _startWeight;
        private float _lookPitch;
        private float _lookYaw;
        private bool _left;
        private float _clock;
        private float _release;
        private float _weight;
        private float _cut;
        private Key _now;
        private float _targetYaw;
        private bool _hasTarget;
        private float _releasedAt = float.NegativeInfinity;
        private float _startedAt = float.NegativeInfinity;

        /// <summary>A throw is posing the body.</summary>
        public bool Playing => _keys != null;

        /// <summary>How much of the body the throw, or its ready, holds now, 0 to 1.</summary>
        public float Weight => Playing ? _weight : _ready.Weight;

        /// <summary>When the playing (or last) throw started and released (<see cref="Time.time"/>).</summary>
        public float StartedAt => _startedAt;

        public float ReleasedAt => _releasedAt;

        public string Name { get; private set; }

        /// <summary>The playing throw's time since it started, seconds.</summary>
        public float Clock => _clock;

        /// <summary>
        /// How far the throw (or its ready) is from above the head rather than from below the waist, 0 (below) to 1 (above):
        /// what picks the throw grip and hand pose between the two.
        /// </summary>
        public float OverFraction => Playing ? (_underhand ? 0f : 1f) : _ready.AboveFraction;

        /// <summary>
        /// Starts the throw <paramref name="variant"/> (<see cref="ThrowAnimation"/>) with the left or right hand, toward
        /// <paramref name="targetYaw"/> when it has one.
        /// </summary>
        public void Start(int variant, bool left, bool hasTarget, float targetYaw)
        {
            bool underhand = variant == ThrowAnimation.Underhand;
            Key[] keys = underhand ? Underhand : Overhand;
            _startWeight = 0f;
            if (!Playing && _ready.Weight > LeastReady)
            {
                // Out of the held ready: from the pose it shows, back to a deeper wind-up, and through.
                keys = (Key[])keys.Clone();
                keys[0] = _now.At(keys[0].Time);
                keys[1] = keys[1].Nudged(Vector3.zero, CoilTwist, CoilDip).Tilted(_ready.Pitch).Stepped(1f);
                _startWeight = _ready.Weight;
            }
            else
            {
                _lookPitch = 0f;
            }

            _lookYaw = targetYaw;
            _ready.Reset();
            _keys = keys;
            _underhand = underhand;
            Name = underhand ? "Throw Underhand" : "Throw";
            _release = ThrowAnimation.ReleaseSeconds(variant);
            _left = left;
            _hasTarget = hasTarget;
            _targetYaw = targetYaw;
            _clock = 0f;
            _weight = _startWeight;
            _cut = 1f;
            // This frame advances the clock by a whole frame, as the Animator does on the frame its trigger is set.
            _startedAt = Time.time - Time.deltaTime;
            _releasedAt = float.NegativeInfinity;
        }

        public void Stop()
        {
            _keys = null;
            _ready.Reset();
        }

        /// <summary>
        /// The clock, the blend and this frame's pose, or the ready's; <paramref name="cut"/> when a stagger or the floor ends
        /// a throw, <paramref name="noReady"/> while neither lets one be readied.
        /// </summary>
        public void Update(ProceduralFrame frame, bool cut, bool noReady, float cutSeconds, float dt)
        {
            _ready.Update(frame, noReady || Playing, dt);
            if (!Playing)
            {
                if (_ready.Weight > 0f)
                {
                    _now = _ready.Pose();
                    _left = frame.Combat.WeaponInLeftHand;
                    _underhand = !_ready.Above;
                    _hasTarget = true;
                    _targetYaw = _ready.Yaw;
                    _lookYaw = _ready.LookYaw;
                    _lookPitch = _ready.Pitch;
                }

                return;
            }

            _clock += dt;
            if (_clock >= _release && float.IsNegativeInfinity(_releasedAt))
            {
                _releasedAt = Time.time;
            }

            float time = _clock - _release;
            float end = _keys[_keys.Length - 1].Time;
            _cut = Mathf.MoveTowards(_cut, cut ? 0f : 1f, dt / Mathf.Max(0.01f, cutSeconds));
            _weight = Mathf.Lerp(_startWeight, 1f, ProceduralMath.SmoothStep(0f, BlendInSeconds, _clock))
                * (1f - ProceduralMath.SmoothStep(end - BlendOutSeconds, end, time)) * _cut;
            if (time >= end || _cut <= 0f)
            {
                _keys = null;
                return;
            }

            _now = Sample(_keys, time);
        }

        /// <summary>Before the legs: the hips move and turn with the throw.</summary>
        public void ShiftPelvis(ProceduralFrame frame)
        {
            if (Weight <= 0f)
            {
                return;
            }

            Transform hips = frame.Rig.Hips;
            Quaternion toward = Quaternion.Euler(0f, Heading(frame), 0f);
            Vector3 shift = _now.Hips;
            shift.x *= Side;
            hips.position += toward * (shift * (Weight * frame.Rig.BodyScale));
            hips.rotation = Quaternion.AngleAxis(Twist(frame) * HipsTwist, Vector3.up) * hips.rotation;
        }

        /// <summary>Before the legs: the foot opposite the throwing arm steps toward the target, on a standing body.</summary>
        public Vector3 StepOffset(ProceduralFrame frame, out bool leftFoot)
        {
            leftFoot = !_left;
            if (Weight <= 0f)
            {
                return Vector3.zero;
            }

            float standing = 1f - frame.Blends.MoveBlend;
            float length = (_underhand ? 0.16f : 0.2f) * frame.Rig.BodyScale;
            float step = Mathf.Clamp01(_now.Step) * standing;
            Vector3 ahead = Quaternion.Euler(0f, Heading(frame), 0f) * Vector3.forward;
            // The foot lifts on its way in: with the throw's step, or with the ready coming up.
            float lift = Playing ? Mathf.Sin(step * Mathf.PI) * Weight : Mathf.Sin(Weight * Mathf.PI) * step;
            return (ahead * (length * step * Weight)) + (Vector3.up * (StepLiftMetres * lift));
        }

        /// <summary>Over the stance: the spine and chest twist and lean, then both arms take their paths.</summary>
        public void Apply(ProceduralFrame frame)
        {
            if (Weight <= 0f)
            {
                return;
            }

            ProceduralRig rig = frame.Rig;
            float twist = Twist(frame);
            float heading = Heading(frame);
            Vector3 across = Quaternion.Euler(0f, heading, 0f) * Vector3.right;
            float lean = _now.Lean * Weight;
            Turn(rig.Spine, twist * SpineTwist, lean * 0.5f, across);
            Turn(rig.Chest, twist * ChestTwist, lean * 0.5f, across);

            Quaternion toward = Quaternion.Euler(0f, heading, 0f);
            PoseArm(_left ? rig.ArmLeft : rig.ArmRight, toward, Side, _now.Hand, _now.Elbow);
            PoseArm(_left ? rig.ArmRight : rig.ArmLeft, toward, -Side, _now.OffHand, OffElbow);
        }

        /// <summary>Once the head is steady: it looks where the throw goes.</summary>
        public void LookAtTarget(ProceduralFrame frame)
        {
            if (Weight <= 0f || !_hasTarget)
            {
                return;
            }

            Transform root = frame.Root;
            Transform head = frame.Rig.Head;
            float yaw = Mathf.Clamp(Mathf.DeltaAngle(root.eulerAngles.y, _lookYaw), -MaxLookYaw, MaxLookYaw);
            float pitch = Mathf.Clamp(_lookPitch, -MaxLookPitch, MaxLookPitch);
            Quaternion look = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, root.right)
                * (root.rotation * frame.Measure.HeadRootRotation);
            head.rotation = Quaternion.Slerp(head.rotation, look, Weight * LookWeight);
        }

        private float Side => _left ? -1f : 1f;

        /// <summary>The way the throw faces: the root's yaw turned toward the target, as far as the torso goes.</summary>
        private float Heading(ProceduralFrame frame)
        {
            float root = frame.Root.eulerAngles.y;
            return _hasTarget ? root + Mathf.Clamp(Mathf.DeltaAngle(root, _targetYaw), -MaxAimTwist, MaxAimTwist) : root;
        }

        /// <summary>The torso's yaw this frame, degrees about up: toward the target, plus the throwing shoulder turned back.</summary>
        private float Twist(ProceduralFrame frame) =>
            (Mathf.DeltaAngle(frame.Root.eulerAngles.y, Heading(frame)) + (_now.Twist * Side)) * Weight;

        private static void Turn(Transform bone, float yaw, float pitch, Vector3 across)
        {
            if (bone != null)
            {
                bone.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(pitch, across) * bone.rotation;
            }
        }

        private void PoseArm(TwoBoneChain arm, Quaternion toward, float side, Vector3 hand, Vector3 elbow)
        {
            hand.x *= side;
            elbow.x *= side;
            Vector3 target = arm.Upper.position + (toward * (hand * (arm.Length * 0.98f)));
            Quaternion upper = arm.Upper.localRotation;
            Quaternion lower = arm.Lower.localRotation;
            arm.Solve(target, toward * elbow);
            if (Weight < 1f)
            {
                arm.Upper.localRotation = Quaternion.Slerp(upper, arm.Upper.localRotation, Weight);
                arm.Lower.localRotation = Quaternion.Slerp(lower, arm.Lower.localRotation, Weight);
            }
        }

        /// <summary>The pose at <paramref name="time"/>: a smooth curve through the keys, each key's slope that of its neighbours.</summary>
        private static Key Sample(Key[] keys, float time)
        {
            int last = keys.Length - 1;
            if (time <= keys[0].Time)
            {
                return keys[0];
            }

            int i = 0;
            while (i < last - 1 && time > keys[i + 1].Time)
            {
                i++;
            }

            Key before = keys[Mathf.Max(0, i - 1)];
            Key from = keys[i];
            Key to = keys[i + 1];
            Key after = keys[Mathf.Min(last, i + 2)];
            float span = Mathf.Max(0.001f, to.Time - from.Time);
            float t = Mathf.Clamp01((time - from.Time) / span);
            // Hermite weights, and each end's slope scale from its neighbours.
            float t2 = t * t;
            float t3 = t2 * t;
            float h00 = (2f * t3) - (3f * t2) + 1f;
            float h10 = t3 - (2f * t2) + t;
            float h01 = (-2f * t3) + (3f * t2);
            float h11 = t3 - t2;
            float inScale = i == 0 ? 0f : span / Mathf.Max(0.001f, to.Time - before.Time);
            float outScale = i + 1 == last ? 0f : span / Mathf.Max(0.001f, after.Time - from.Time);

            float Value(float p0, float p1, float p2, float p3) =>
                (h00 * p1) + (h10 * (p2 - p0) * inScale) + (h01 * p2) + (h11 * (p3 - p1) * outScale);

            Vector3 Point(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) =>
                (p1 * h00) + ((p2 - p0) * (h10 * inScale)) + (p2 * h01) + ((p3 - p1) * (h11 * outScale));

            return new Key(time,
                Point(before.Hand, from.Hand, to.Hand, after.Hand),
                Point(before.Elbow, from.Elbow, to.Elbow, after.Elbow),
                Point(before.OffHand, from.OffHand, to.OffHand, after.OffHand),
                Value(before.Twist, from.Twist, to.Twist, after.Twist),
                Value(before.Lean, from.Lean, to.Lean, after.Lean),
                Point(before.Hips, from.Hips, to.Hips, after.Hips),
                Value(before.Step, from.Step, to.Step, after.Step));
        }
    }
}
