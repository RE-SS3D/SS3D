using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The seated body flopping with its seat (Documents/plans/sitting.plan.md, "The flop"): read from the root's motion on
    /// every peer, so it needs no network data. The torso leans against the seat's acceleration and twists behind its spin,
    /// the head lags the torso, free arms swing and fling out on a spin, and the feet lift and dangle while the seat rolls.
    /// Each on an underdamped spring, so it overshoots and wobbles back. Cartoony, not physical: no ragdoll joints.
    /// </summary>
    internal sealed class SeatFlop
    {
        /// <summary>Longest spring step, seconds: a slow frame is stepped in pieces so the springs never blow up.</summary>
        private const float MaxSpringStep = 1f / 120f;
        /// <summary>How quickly the measured velocity and acceleration follow the root, per second (ticks step the root unevenly).</summary>
        private const float MeasureSmoothing = 14f;

        private bool _hasLast;
        private Vector3 _lastPosition;
        private float _lastYaw;
        private Vector3 _velocity;
        private Vector3 _acceleration;
        private float _spinRate;

        // Springs: torso (pitch, roll, twist), head (the same, following the torso), arms (forward swing, side swing, fling).
        private Vector3 _torso, _torsoRate;
        private Vector3 _head, _headRate;
        private Vector3 _arms, _armsRate;
        private float _lift;

        /// <summary>Back at rest, measuring afresh next time (the body left its seat, or the root jumped).</summary>
        public void Reset()
        {
            _hasLast = false;
            _velocity = _acceleration = Vector3.zero;
            _spinRate = 0f;
            _torso = _torsoRate = _head = _headRate = _arms = _armsRate = Vector3.zero;
            _lift = 0f;
        }

        /// <summary>Lays the flop over the seated pose, <paramref name="weight"/> of it (less while easing in or out of the seat).</summary>
        public void Apply(ProceduralFrame frame, float dt, bool jumped, float weight) =>
            Apply(frame.Rig, frame.Root, frame.Body, frame.State.SeatFacing, frame.Combat.Mode == HumanoidCombatMode.Peaceful, dt,
                jumped, weight);

        /// <summary>
        /// The same, from plain values (the viewer's Roll preview): the body on <paramref name="rig"/> moving with
        /// <paramref name="root"/>, sitting facing <paramref name="facing"/>.
        /// </summary>
        public void Apply(ProceduralRig rig, Transform root, ProceduralBodySettings settings, Quaternion facing, bool peaceful,
            float dt, bool jumped, float weight)
        {
            if (dt <= 0f)
            {
                return;
            }

            Measure(root, dt, jumped);

            Vector3 local = Quaternion.Inverse(facing) * _acceleration;
            float lean = settings.SeatFlopLeanPerAccel;
            float maxLean = settings.SeatFlopMaxLean;
            Vector3 torsoTarget = new(
                Mathf.Clamp(-local.z * lean, -maxLean, maxLean),
                Mathf.Clamp(local.x * lean, -maxLean, maxLean),
                Mathf.Clamp(-_spinRate * settings.SeatFlopTwistPerSpin, -maxLean, maxLean));
            Vector3 headTarget = _torso * settings.SeatFlopHeadFollow;
            float maxArm = settings.SeatFlopArmMax;
            Vector3 armsTarget = new(
                Mathf.Clamp(local.z * settings.SeatFlopArmSwingPerAccel, -maxArm, maxArm),
                Mathf.Clamp(-local.x * settings.SeatFlopArmSwingPerAccel, -maxArm, maxArm),
                Mathf.Clamp(Mathf.Abs(_spinRate) * settings.SeatFlopArmSpinFling, 0f, maxArm));

            for (float left = dt; left > 0f; left -= MaxSpringStep)
            {
                float step = Mathf.Min(left, MaxSpringStep);
                Spring(ref _torso, ref _torsoRate, torsoTarget, settings.SeatFlopFrequency, settings.SeatFlopDamping, step);
                Spring(ref _head, ref _headRate, headTarget, settings.SeatFlopHeadFrequency, settings.SeatFlopDamping, step);
                Spring(ref _arms, ref _armsRate, armsTarget, settings.SeatFlopArmFrequency, settings.SeatFlopDamping, step);
            }

            Vector3 planar = new(_velocity.x, 0f, _velocity.z);
            float lifted = planar.magnitude > settings.SeatFootLiftSpeed ? 1f : 0f;
            _lift = Mathf.MoveTowards(_lift, lifted, dt / Mathf.Max(0.01f, settings.SeatFootLiftSeconds));

            // In a combat stance the upper body holds the aim: only a little of the lean, and the arms stay where they are.
            float torsoWeight = weight * (peaceful ? 1f : 0.3f);
            Pose(rig, settings, facing, torsoWeight, peaceful ? weight : 0f, weight);
        }

        private void Measure(Transform root, float dt, bool jumped)
        {
            Vector3 position = root.position;
            float yaw = root.eulerAngles.y;
            if (!_hasLast || jumped)
            {
                _hasLast = true;
                _lastPosition = position;
                _lastYaw = yaw;
                return;
            }

            float follow = 1f - Mathf.Exp(-MeasureSmoothing * dt);
            Vector3 velocity = Vector3.Lerp(_velocity, (position - _lastPosition) / dt, follow);
            _acceleration = Vector3.Lerp(_acceleration, (velocity - _velocity) / dt, follow);
            _velocity = velocity;
            _spinRate = Mathf.Lerp(_spinRate, Mathf.DeltaAngle(_lastYaw, yaw) / dt, follow);
            _lastPosition = position;
            _lastYaw = yaw;
        }

        /// <summary>One step of an underdamped spring toward <paramref name="target"/> (frequency in hertz, damping below 1 overshoots).</summary>
        private static void Spring(ref Vector3 value, ref Vector3 rate, Vector3 target, float frequency, float damping, float dt)
        {
            float omega = 2f * Mathf.PI * Mathf.Max(0.05f, frequency);
            rate += ((omega * omega * (target - value)) - (2f * damping * omega * rate)) * dt;
            value += rate * dt;
        }

        private void Pose(ProceduralRig rig, ProceduralBodySettings settings, Quaternion facing, float torsoWeight, float armWeight,
            float legWeight)
        {
            Vector3 right = facing * Vector3.right;
            Vector3 forward = facing * Vector3.forward;

            // The torso bends half at the spine, half at the chest; the head's lag behind it at the neck and head.
            Quaternion torsoHalf = Turn(_torso * (0.5f * torsoWeight), right, forward);
            Rotate(rig.Spine, torsoHalf);
            Rotate(rig.Chest, torsoHalf);
            Quaternion headHalf = Turn((_head - _torso) * (0.5f * torsoWeight), right, forward);
            Rotate(rig.Neck, headHalf);
            Rotate(rig.Head, headHalf);

            if (armWeight > 0f)
            {
                SwingArm(rig.ArmLeft, -1f, right, forward, armWeight);
                SwingArm(rig.ArmRight, 1f, right, forward, armWeight);
            }

            if (legWeight > 0f && _lift > 0f)
            {
                // Knees up and the shins swinging out in front, trailing the seat's acceleration like the arms.
                float thigh = -_lift * settings.SeatFootLiftDegrees * legWeight;
                float shin = (-_lift * settings.SeatFootKickDegrees) + (_arms.x * 0.5f * _lift);
                LiftLeg(rig.LegLeft, right, thigh, shin * legWeight);
                LiftLeg(rig.LegRight, right, thigh, shin * legWeight);
            }
        }

        private void SwingArm(TwoBoneChain arm, float side, Vector3 right, Vector3 forward, float weight)
        {
            if (arm?.Upper == null)
            {
                return;
            }

            // Positive about right swings the hand back; positive about forward swings it to the right.
            float swing = _arms.x * weight;
            float sideways = (_arms.y + (side * _arms.z)) * weight;
            Quaternion turn = Quaternion.AngleAxis(sideways, forward) * Quaternion.AngleAxis(swing, right);
            arm.Upper.rotation = turn * arm.Upper.rotation;
        }

        private static void LiftLeg(TwoBoneChain leg, Vector3 right, float thigh, float shin)
        {
            if (leg?.Upper == null)
            {
                return;
            }

            leg.Upper.rotation = Quaternion.AngleAxis(thigh, right) * leg.Upper.rotation;
            leg.Lower.rotation = Quaternion.AngleAxis(shin, right) * leg.Lower.rotation;
        }

        /// <summary>Pitch about the seat's right (positive leans forward), roll about its forward (positive tips left), twist about up.</summary>
        private static Quaternion Turn(Vector3 angles, Vector3 right, Vector3 forward) =>
            Quaternion.AngleAxis(angles.z, Vector3.up) * Quaternion.AngleAxis(angles.y, forward) * Quaternion.AngleAxis(angles.x, right);

        private static void Rotate(Transform bone, Quaternion turn)
        {
            if (bone != null)
            {
                bone.rotation = turn * bone.rotation;
            }
        }
    }
}
