using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A body getting ready to drop toward a spot (the drop key held; the owner, 2026-11-30: "make the hand and forearm
    /// vaguely point to the direction", tuned by playtest between the arm and the upper body). The upper body turns and
    /// leans toward the spot and the head looks a little further round to it; the arm comes part of the way, the elbow
    /// bent. It springs in past itself a touch and follows the cursor loosely, wrist last. Letting go, the pose stays
    /// a moment while the upper body swings through toward the spot with <see cref="HumanoidHandRelease"/>'s arm, then it
    /// all eases back. Neither arm nor body turns further than it comfortably goes. It runs after the animation (the
    /// Animator, the procedural body at 10, the reach at 20) and gives way to a reach. <see cref="Hands"/> adds it on
    /// clients.
    /// </summary>
    [DefaultExecutionOrder(25)]
    public sealed class HumanoidDropPoint : MonoBehaviour
    {
        /// <summary>Into the pose quickly with a little overshoot; out of it without.</summary>
        private static readonly SpringShape RaiseSpring = new(3.2f, 0.55f, 0f);
        private static readonly SpringShape LowerSpring = new(1.8f, 0.9f, 0f);
        /// <summary>The upper body and the arm follow the cursor, and the wrist follows the arm, loosely.</summary>
        private static readonly SpringShape AimSpring = new(2.6f, 0.55f, 0f);
        private static readonly SpringShape WristSpring = new(2.2f, 0.4f, 0f);

        /// <summary>Furthest the arm points across the body, and out and round behind it, degrees from the facing.</summary>
        private const float MaxAcross = 60f;
        private const float MaxOut = 105f;
        /// <summary>How far the upper arm and the forearm swing from hanging toward the spot: a part of the way.</summary>
        private const float UpperShare = 0.075f;
        private const float ForearmShare = 0.3f;
        private const float HandShare = 0.45f;
        private const float HandWeight = 0.7f;

        /// <summary>The upper body turns this share of the way to the spot, no further than this, and leans toward it, degrees.</summary>
        private const float TorsoShare = 0.3f;
        private const float MaxTorsoTurn = 20f;
        private const float TorsoLean = 8.4f;
        /// <summary>The spine takes this share of the upper body's turn and lean, the chest the rest.</summary>
        private const float SpineShare = 0.45f;
        /// <summary>The head turns this share of what is left toward the spot, no further than this, degrees.</summary>
        private const float HeadShare = 0.24f;
        private const float MaxHeadTurn = 18f;
        /// <summary>Behind the body counts as this far round to the hand's side, degrees.</summary>
        private const float MaxSpotYaw = 100f;

        /// <summary>
        /// Reaching up for a high spot: the arm aims this share of the way toward straight up and goes this much further, the
        /// upper body leans back (the lean turns round by this many times itself), and the head looks up, degrees.
        /// </summary>
        private const float LiftAim = 0.35f;
        private const float LiftForearmShare = 0.3f;
        private const float LiftUpperShare = 0.12f;
        private const float LiftLeanBack = 1.6f;
        private const float LiftHeadUp = 20f;

        /// <summary>
        /// Letting go, the upper body swings on toward the spot: it turns after it (and brings the dropping shoulder through
        /// when the spot is ahead) and leans into it, by about half these degrees at the swing's peak.
        /// </summary>
        private const float SwingTurn = 15.6f;
        private const float SwingShoulderThrough = 10.8f;
        private const float SwingLean = 16.8f;
        private const float SwingHertz = 1.5f;
        private const float SwingDecaySeconds = 0.28f;
        /// <summary>How long the pose stays after letting go, so the swing starts from it, seconds.</summary>
        private const float LingerSeconds = 0.12f;

        /// <summary>A bone turned on top of the animation, without building up where nothing poses it again.</summary>
        private sealed class Joint
        {
            private Quaternion _animated;
            private Quaternion _written = new(0f, 0f, 0f, 0f);

            public Transform Bone;

            public void Turn(Quaternion world)
            {
                if (Bone == null)
                {
                    return;
                }

                Quaternion now = Bone.localRotation;
                _animated = Mathf.Abs(Quaternion.Dot(now, _written)) > 0.999999f ? _animated : now;
                Quaternion parent = Bone.parent != null ? Bone.parent.rotation : Quaternion.identity;
                Bone.localRotation = Quaternion.Inverse(parent) * (world * (parent * _animated));
                _written = Bone.localRotation;
            }
        }

        private sealed class Arm
        {
            public Transform Upper;
            public Transform Lower;
            public Transform Hand;
            public Transform Finger;

            public bool Complete => Upper != null && Lower != null && Hand != null;
        }

        private readonly Arm _left = new();
        private readonly Arm _right = new();
        private readonly Joint _spine = new();
        private readonly Joint _chest = new();
        private readonly Joint _head = new();
        private Ragdoll _ragdoll;
        private HumanoidReachIk _reach;
        private HandSide _side;
        private Vector3 _point;
        private bool _aiming;
        private float _linger;
        private float _swing = float.PositiveInfinity;
        private SecondOrderFloat _raise;
        private SecondOrderFloat _spotYaw;
        private SecondOrderFloat _lift;
        private SecondOrderVector _aim;
        private SecondOrderVector _wrist;
        private float _weight;

        /// <summary>How far into the ready pose the body is now: 0 to a little over 1 as it springs in.</summary>
        public float Weight => _weight;

        /// <summary>Readies that hand's drop toward <paramref name="point"/>, until told otherwise.</summary>
        public void Aim(HandSide side, Vector3 point)
        {
            // Only a new aim starts from rest: the owner calls this every frame while it holds the key.
            bool fresh = side != _side || (!_aiming && _weight <= 0.01f);
            _side = side;
            _point = point;
            _aiming = true;
            _linger = 0f;
            _swing = float.PositiveInfinity;
            if (fresh)
            {
                StartFromRest();
            }
        }

        /// <summary>The drop is called off: everything eases back.</summary>
        public void StopAiming() => _aiming = false;

        /// <summary>
        /// That hand let its item go toward <paramref name="point"/>: the upper body swings on after it as the pose eases back.
        /// </summary>
        public void LetGo(HandSide side, Vector3 point)
        {
            bool ready = _weight > 0.01f && side == _side;
            _side = side;
            _point = point;
            if (ready)
            {
                _linger = LingerSeconds;
            }
            else
            {
                StartFromRest();
            }

            _aiming = false;
            _swing = 0f;
        }

        private void StartFromRest()
        {
            _raise.Reset(0f);
            _weight = 0f;
            _linger = 0f;
            Vector3 heading = Heading();
            _aim.Reset(heading);
            _wrist.Reset(heading);
            _spotYaw.Reset(SpotYaw());
            _lift.Reset(DropRules.Lift(_point.y - transform.position.y));
        }

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            if (animator == null || !animator.isHuman)
            {
                enabled = false;
                return;
            }

            Collect(animator, _left, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.LeftMiddleProximal);
            Collect(animator, _right, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                HumanBodyBones.RightMiddleProximal);
            _spine.Bone = animator.GetBoneTransform(HumanBodyBones.Spine);
            _head.Bone = animator.GetBoneTransform(HumanBodyBones.Head);
            // The avatar maps no chest bone: it is found by name above the spine.
            if (_spine.Bone != null)
            {
                foreach (Transform bone in _spine.Bone.GetComponentsInChildren<Transform>())
                {
                    if (bone.name == HumanoidBoneNames.Chest)
                    {
                        _chest.Bone = bone;
                        break;
                    }
                }
            }

            _ragdoll = GetComponent<Ragdoll>();
            _reach = GetComponent<HumanoidReachIk>();
        }

        private static void Collect(Animator animator, Arm arm, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand,
            HumanBodyBones finger)
        {
            arm.Upper = animator.GetBoneTransform(upper);
            arm.Lower = animator.GetBoneTransform(lower);
            arm.Hand = animator.GetBoneTransform(hand);
            arm.Finger = animator.GetBoneTransform(finger);
        }

        private void LateUpdate() => Pose(Time.deltaTime);

        private void Pose(float dt)
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            bool blocked = (_ragdoll != null && _ragdoll.IsKnockedDown) || (_reach != null && _reach.IsReaching);
            bool raised = (_aiming || _linger > 0f) && !blocked;
            bool swinging = _swing < HumanoidHandRelease.FlailSeconds;
            _linger -= dt;
            if (!raised && !swinging && _weight <= 0f)
            {
                return;
            }

            _weight = Mathf.Max(0f, _raise.Update(raised ? 1f : 0f, dt, raised ? RaiseSpring : LowerSpring));
            if (!raised && _weight < 0.01f)
            {
                _weight = 0f;
                _raise.Reset(0f);
            }

            if (blocked)
            {
                _linger = 0f;
                _swing = float.PositiveInfinity;
                _weight = 0f;
                _raise.Reset(0f);
                return;
            }

            Vector3 aim = _aim.Update(Heading(), dt, AimSpring).normalized;
            float spot = _spotYaw.Update(SpotYaw(), dt, AimSpring);
            float lift = _lift.Update(DropRules.Lift(_point.y - transform.position.y), dt, AimSpring);
            _swing += dt;
            // The upper body first: the arm then turns from where it leaves the shoulder.
            TurnUpperBody(aim, spot, lift, HumanoidHandRelease.Sway(_swing, SwingHertz, SwingDecaySeconds));

            Arm arm = _side == HandSide.Left ? _left : _right;
            if (!arm.Complete || _weight <= 0f)
            {
                return;
            }

            Vector3 wrist = _wrist.Update(aim, dt, WristSpring).normalized;
            Vector3 hanging = (Vector3.down + (transform.right * (_side == HandSide.Left ? -0.18f : 0.18f))).normalized;
            Vector3 reach = Vector3.Slerp(aim, Vector3.up, LiftAim * lift);
            Turn(arm.Upper, arm.Lower, Vector3.Slerp(hanging, reach, UpperShare + (LiftUpperShare * lift)), _weight);
            Turn(arm.Lower, arm.Hand, Vector3.Slerp(Vector3.down, reach, ForearmShare + (LiftForearmShare * lift)), _weight);
            if (arm.Finger != null)
            {
                Vector3 point = Vector3.Slerp(wrist, Vector3.up, LiftAim * lift);
                Turn(arm.Hand, arm.Finger, Vector3.Slerp(Vector3.down, point, HandShare + (LiftForearmShare * lift)), _weight * HandWeight);
            }
        }

        /// <summary>The spine and chest turn and lean toward the spot, held and swung, and the head looks on toward it.</summary>
        private void TurnUpperBody(Vector3 heading, float spotYaw, float lift, float sway)
        {
            float side = _side == HandSide.Left ? -1f : 1f;
            float held = Mathf.Clamp(spotYaw * TorsoShare, -MaxTorsoTurn, MaxTorsoTurn);
            float radians = spotYaw * Mathf.Deg2Rad;
            float swung = sway * ((Mathf.Sin(radians) * SwingTurn) - (side * Mathf.Max(0f, Mathf.Cos(radians)) * SwingShoulderThrough));
            float turn = (held * _weight) + swung;
            Vector3 leanAxis = Vector3.Cross(Vector3.up, heading);
            // Leaning toward a low spot, back from a high one.
            float lean = ((TorsoLean * _weight) + (SwingLean * sway)) * (1f - (LiftLeanBack * lift));
            _spine.Turn(Quaternion.AngleAxis(turn * SpineShare, Vector3.up) * Quaternion.AngleAxis(lean * SpineShare, leanAxis));
            _chest.Turn(Quaternion.AngleAxis(turn * (1f - SpineShare), Vector3.up)
                * Quaternion.AngleAxis(lean * (1f - SpineShare), leanAxis));
            // The head looks further round, and stays up against half of the lean.
            _head.Turn(Quaternion.AngleAxis(Mathf.Clamp((spotYaw - held) * HeadShare, -MaxHeadTurn, MaxHeadTurn) * _weight, Vector3.up)
                * Quaternion.AngleAxis(-LiftHeadUp * lift * _weight, transform.right)
                * Quaternion.AngleAxis(-lean * 0.5f, leanAxis));
        }

        /// <summary>The spot's bearing from the facing, degrees; behind counts as round to the hand's side.</summary>
        private float SpotYaw()
        {
            Vector3 flat = _point - transform.position;
            flat.y = 0f;
            float yaw = flat.sqrMagnitude > 0.01f ? Vector3.SignedAngle(transform.forward, flat, Vector3.up) : 0f;
            if (Mathf.Abs(yaw) > 135f)
            {
                yaw = _side == HandSide.Left ? -MaxSpotYaw : MaxSpotYaw;
            }

            return Mathf.Clamp(yaw, -MaxSpotYaw, MaxSpotYaw);
        }

        /// <summary>The flat way the arm points for the spot, within what it comfortably does.</summary>
        private Vector3 Heading()
        {
            float side = _side == HandSide.Left ? -1f : 1f;
            float yaw = SpotYaw();
            yaw = side * Mathf.Clamp(yaw * side, -MaxAcross, MaxOut);
            Vector3 heading = Quaternion.AngleAxis(yaw, Vector3.up) * transform.forward;
            heading.y = 0f;
            return heading.normalized;
        }

        /// <summary>Turns <paramref name="bone"/> so the line to <paramref name="child"/> goes toward <paramref name="direction"/> by <paramref name="weight"/>.</summary>
        private static void Turn(Transform bone, Transform child, Vector3 direction, float weight)
        {
            Quaternion turn = Quaternion.FromToRotation(child.position - bone.position, direction);
            bone.rotation = Quaternion.SlerpUnclamped(Quaternion.identity, turn, Mathf.Min(weight, 1.15f)) * bone.rotation;
        }
    }
}
