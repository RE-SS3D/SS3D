using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A body pointing at a spot with the selected hand (the owner, 2026-12-05: "MMB on anything makes the finger of the
    /// selected hand point to it"). The upper body turns a little toward the spot and the head looks round to it; the arm
    /// comes out nearly straight along the line from the shoulder to the spot, within what an arm comfortably does
    /// (<see cref="PointRules.ArmDirection"/>); and an empty hand makes the pointing hand: the index finger straight, the
    /// others curled, the thumb tucked. A hand with something in it keeps its grip and the arm carries it along. It eases
    /// in and out without overshoot, follows a new spot loosely, and lowers by itself after <see cref="PointRules.HoldSeconds"/>.
    /// <para>
    /// Presentation only, on every client: the owner starts its own at once and tells the others through
    /// <see cref="Hands"/>. It runs after the animation (the Animator, the procedural body at 10, the reach at 20, a
    /// dragging hand at 22, a drop's aim at 25) and gives way to those (<see cref="IsBlocked"/>). Every bone it turns goes
    /// through a <see cref="BoneSet"/>, so a bone nothing poses again (a ragdoll's) never builds up. <see cref="Hands"/> adds it.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(26)]
    public sealed class HumanoidPointGesture : MonoBehaviour
    {
        /// <summary>The arm and the upper body follow a new spot loosely.</summary>
        private static readonly SpringShape AimSpring = new(3f, 1f, 0f);

        /// <summary>The forearm and the hand follow the upper arm's line this far: nearly straight, the elbow a touch soft.</summary>
        private const float ForearmShare = 0.92f;
        private const float HandShare = 0.9f;

        /// <summary>How far the index finger goes toward the avatar's open hand.</summary>
        private const float IndexStraight = 0.95f;

        /// <summary>The spine takes this share of the upper body's turn, the chest the rest.</summary>
        private const float SpineShare = 0.45f;

        /// <summary>Another gesture holding the arm this much (0 to 1) means it is not free to point.</summary>
        private const float BlockedWeight = 0.05f;

        /// <summary>Where the eyes are above the feet, for how far up or down the head tips.</summary>
        private const float EyeHeight = 1.5f;

        /// <summary>A gesture the owner never stopped (a lost message) ends this long after its time is up, seconds.</summary>
        private const float ExpireGraceSeconds = 0.5f;

        private static readonly HumanBodyBones[][] LeftFingerBones =
        {
            new[] { HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal },
            new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
        };

        private static readonly HumanBodyBones[][] RightFingerBones =
        {
            new[] { HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal },
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        /// <summary>
        /// The bones one part of the gesture turns on top of the animation. Where nothing posed a bone again since the last
        /// time (a body posed less often than it is drawn), <see cref="Begin"/> puts the animation's pose back first, so the
        /// turns never build up; <see cref="Release"/> does the same once when the gesture lets go.
        /// </summary>
        private sealed class BoneSet
        {
            private readonly Transform[] _bones;
            private readonly Pose[] _animated;
            private readonly Pose[] _written;
            private bool _hasWritten;

            public BoneSet(List<Transform> bones)
            {
                _bones = bones.ToArray();
                _animated = new Pose[_bones.Length];
                _written = new Pose[_bones.Length];
            }

            /// <summary>The set was written since it was last put back.</summary>
            public bool Dirty { get; private set; }

            public void Begin()
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    if (_hasWritten && position == _written[i].position && rotation == _written[i].rotation)
                    {
                        _bones[i].SetLocalPositionAndRotation(_animated[i].position, _animated[i].rotation);
                    }
                    else
                    {
                        _animated[i] = new Pose(position, rotation);
                    }
                }
            }

            public void End()
            {
                for (int i = 0; i < _bones.Length; i++)
                {
                    _bones[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                    _written[i] = new Pose(position, rotation);
                }

                _hasWritten = true;
                Dirty = true;
            }

            public void Release()
            {
                if (!Dirty)
                {
                    return;
                }

                Begin();
                _hasWritten = false;
                Dirty = false;
            }
        }

        private sealed class Arm
        {
            public Transform Upper;
            public Transform Lower;
            public Transform Hand;
            /// <summary>The thumb to the little finger, each three joints from the knuckle out; a joint the avatar lacks is null.</summary>
            public readonly Transform[][] Fingers = new Transform[PointRules.Fingers][];
            /// <summary>The avatar's own (open hand) local rotation of each finger joint.</summary>
            public readonly Quaternion[][] Rest = new Quaternion[PointRules.Fingers][];
            public BoneSet Bones;

            public Transform Knuckle => Fingers[PointRules.Middle][0];
            public Transform IndexKnuckle => Fingers[PointRules.Index][0];

            /// <summary>
            /// The knuckle across the hand from the index: the little finger's, or the ring finger's when the avatar maps no
            /// little finger (the station's humanoids have a thumb, index, middle and ring).
            /// </summary>
            public Transform OuterKnuckle
            {
                get
                {
                    Transform little = Fingers[PointRules.Little][0];
                    return little != null ? little : Fingers[PointRules.Ring][0];
                }
            }

            public bool Complete => Upper != null && Lower != null && Hand != null;
            public bool CanShapeFingers => Knuckle != null && IndexKnuckle != null && OuterKnuckle != null;
        }

        private readonly Arm _left = new();
        private readonly Arm _right = new();
        private BoneSet _torso;
        private Transform _spine;
        private Transform _chest;
        private Transform _head;
        private Ragdoll _ragdoll;
        private HumanoidReachIk _reach;
        private HumanoidDropPoint _drop;
        private HumanoidDragHold _drag;
        private Hands _hands;
        private HandSide _side;
        private Vector3 _point;
        private bool _active;
        private bool _bound;
        private float _elapsed;
        private float _weight;
        private SecondOrderFloat _raise;
        /// <summary>The spot from the body, loosely followed: bearing (degrees), and flat distance (x) and height (y).</summary>
        private SecondOrderFloat _bearing;
        private SecondOrderVector _reachOut;
        private bool _restartAim;

        /// <summary>
        /// Raised once the arm is turned toward the spot, before its bones are kept: what turns the hand further (the held
        /// item's own wrist turn in a point) goes here, so the gesture puts it back with the rest. <see cref="Side"/> and
        /// <see cref="Weight"/> are the arm's.
        /// </summary>
        public event System.Action ArmTurned;

        /// <summary>How far into the pose the body is, 0 to 1.</summary>
        public float Weight => _weight;

        /// <summary>The body is pointing, or lowering from it.</summary>
        public bool IsPointing => _active || _weight > 0f;

        /// <summary>The arm that points (or pointed last).</summary>
        public HandSide Side => _side;

        /// <summary>
        /// The body cannot point now: it is down, or something else has the arm (a reach, a drop's aim, a drag). Pointing that
        /// is blocked draws nothing, and the owner's <c>PointAim</c> ends it.
        /// </summary>
        public bool IsBlocked =>
            (_ragdoll != null && (_ragdoll.IsKnockedDown || _ragdoll.IsDowned))
            || (_reach != null && _reach.IsReaching)
            || (_drop != null && _drop.Weight > BlockedWeight)
            || (_drag != null && _drag.Weight > BlockedWeight);

        /// <summary>
        /// Points that side's hand at <paramref name="point"/> (world), for <see cref="PointRules.HoldSeconds"/> from now: a
        /// new point while pointing follows it, and starts the time again.
        /// </summary>
        public void Aim(HandSide side, Vector3 point)
        {
            bool fresh = (!_active && _weight <= 0.01f) || side != _side;
            _side = side;
            _point = point;
            _active = true;
            _elapsed = 0f;
            if (fresh)
            {
                _raise.Reset(0f);
                _weight = 0f;
                _restartAim = true;
                ReleaseAll();
            }
        }

        /// <summary>The arm comes down.</summary>
        public void Stop() => _active = false;

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>();
            }

            if (animator == null || !animator.isHuman || animator.avatar == null)
            {
                enabled = false;
                return;
            }

            Dictionary<string, Quaternion> rest = new();
            foreach (SkeletonBone bone in animator.avatar.humanDescription.skeleton)
            {
                rest[bone.name] = bone.rotation;
            }

            Collect(animator, true, rest, _left);
            Collect(animator, false, rest, _right);

            _spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            // The avatar maps no chest bone: it is found by name above the spine.
            if (_spine != null)
            {
                foreach (Transform bone in _spine.GetComponentsInChildren<Transform>())
                {
                    if (bone.name == HumanoidBoneNames.Chest)
                    {
                        _chest = bone;
                        break;
                    }
                }
            }

            List<Transform> torso = new();
            AddBone(torso, _spine);
            AddBone(torso, _chest);
            AddBone(torso, _head);
            _torso = new BoneSet(torso);

            _ragdoll = GetComponent<Ragdoll>();
            _reach = GetComponent<HumanoidReachIk>();
            _drop = GetComponent<HumanoidDropPoint>();
            _drag = GetComponent<HumanoidDragHold>();
            _hands = GetComponent<Hands>();
            _bound = true;
        }

        private static void Collect(Animator animator, bool left, Dictionary<string, Quaternion> rest, Arm arm)
        {
            List<Transform> bones = new();
            arm.Upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
            arm.Lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
            arm.Hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            AddBone(bones, arm.Upper);
            AddBone(bones, arm.Lower);
            AddBone(bones, arm.Hand);

            HumanBodyBones[][] table = left ? LeftFingerBones : RightFingerBones;
            for (int finger = 0; finger < PointRules.Fingers; finger++)
            {
                arm.Fingers[finger] = new Transform[PointRules.Joints];
                arm.Rest[finger] = new Quaternion[PointRules.Joints];
                for (int joint = 0; joint < PointRules.Joints; joint++)
                {
                    Transform bone = animator.GetBoneTransform(table[finger][joint]);
                    arm.Fingers[finger][joint] = bone;
                    if (bone == null)
                    {
                        continue;
                    }

                    arm.Rest[finger][joint] = rest.TryGetValue(bone.name, out Quaternion restRotation) ? restRotation : bone.localRotation;
                    bones.Add(bone);
                }
            }

            arm.Bones = new BoneSet(bones);
        }

        private static void AddBone(List<Transform> bones, Transform bone)
        {
            if (bone != null)
            {
                bones.Add(bone);
            }
        }

        private void ReleaseAll()
        {
            if (!_bound)
            {
                return;
            }

            _left.Bones.Release();
            _right.Bones.Release();
            _torso.Release();
        }

        private void LateUpdate()
        {
            using Unity.Profiling.ProfilerMarker.AutoScope profiled = ProceduralProfiling.Overlays.Auto();
            if (!_bound)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (_active)
            {
                _elapsed += dt;
                if (_elapsed >= PointRules.HoldSeconds + ExpireGraceSeconds)
                {
                    _active = false;
                }
            }

            bool raised = _active && !IsBlocked;
            // Critically damped, so it settles without a bounce; slower for a spot behind.
            float bearing = PointRules.Bearing(transform.forward, _point - transform.position, PointRules.SideSign(_side));
            SpringShape swing = new(PointRules.SwingHz(bearing), 1f, 0f);
            _weight = Mathf.Clamp01(_raise.Update(raised ? 1f : 0f, dt, swing));
            if (!raised && _weight < 0.01f)
            {
                _weight = 0f;
                _raise.Reset(0f);
                ReleaseAll();
                return;
            }

            PoseArm(bearing, dt);
        }

        private void PoseArm(float bearingTo, float dt)
        {
            Arm arm = _side == HandSide.Left ? _left : _right;
            if (!arm.Complete)
            {
                return;
            }

            float side = PointRules.SideSign(_side);
            _torso.Begin();
            arm.Bones.Begin();

            // The spot is followed round the body, not straight to it: a straight line behind the back passes through the
            // body, where the bearing jumps from one side to the other.
            Vector3 to = _point - transform.position;
            Vector3 reach = new(new Vector2(to.x, to.z).magnitude, to.y, 0f);
            if (_restartAim)
            {
                _restartAim = false;
                _bearing.Reset(bearingTo);
                _reachOut.Reset(reach);
            }

            float bearing = _bearing.Update(bearingTo, dt, AimSpring);
            reach = _reachOut.Update(reach, dt, AimSpring);
            Vector3 flat = Quaternion.AngleAxis(bearing, Vector3.up) * transform.forward * reach.x;
            Vector3 point = transform.position + flat + (Vector3.up * reach.y);
            float fullTwist = PointRules.TorsoTwist(bearing);
            TurnUpperBody(point, flat, bearing, fullTwist);

            // The arm leaves the shoulder after the upper body has turned: the line is from where the shoulder is now.
            Vector3 chestForward = Quaternion.AngleAxis(fullTwist * _weight, Vector3.up) * transform.forward;
            Vector3 direction = PointRules.ArmDirection(point - arm.Upper.position, chestForward, side);
            Turn(arm.Upper, arm.Lower, direction, _weight);
            Turn(arm.Lower, arm.Hand, direction, _weight * ForearmShare);
            if (arm.Knuckle != null)
            {
                Turn(arm.Hand, arm.Knuckle, direction, _weight * HandShare);
            }

            if (arm.CanShapeFingers && !HoldsItem(_side))
            {
                ShapeFingers(arm, side);
            }

            ArmTurned?.Invoke();
            _torso.End();
            arm.Bones.End();
            // The other arm is not ours any more (a new point with the other hand).
            (_side == HandSide.Left ? _right : _left).Bones.Release();
        }

        /// <summary>
        /// The spine and chest turn toward the spot by <paramref name="fullTwist"/> (at full weight), and the head looks
        /// round to it and tips up or down to it.
        /// </summary>
        private void TurnUpperBody(Vector3 point, Vector3 flat, float bearing, float fullTwist)
        {
            float twist = fullTwist * _weight;
            if (_spine != null)
            {
                _spine.rotation = Quaternion.AngleAxis(twist * SpineShare, Vector3.up) * _spine.rotation;
            }

            if (_chest != null)
            {
                _chest.rotation = Quaternion.AngleAxis(twist * (1f - SpineShare), Vector3.up) * _chest.rotation;
            }

            if (_head == null)
            {
                return;
            }

            float elevation = Mathf.Atan2(point.y - (transform.position.y + EyeHeight), Mathf.Max(0.1f, flat.magnitude)) * Mathf.Rad2Deg;
            float turn = PointRules.HeadTurn(bearing, fullTwist) * _weight;
            float tip = PointRules.HeadPitch(elevation) * _weight;
            _head.rotation = Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.AngleAxis(tip, transform.right) * _head.rotation;
        }

        /// <summary>
        /// The pointing hand: the index finger straightens to the avatar's open hand, the middle, ring and little fingers curl
        /// toward the palm (about the line of the finger crossed with the palm's normal, so it does not depend on how bent
        /// the animation left them), and the thumb tucks in along them (<see cref="TuckThumb"/>).
        /// </summary>
        private void ShapeFingers(Arm arm, float side)
        {
            Vector3 across = arm.IndexKnuckle.position - arm.OuterKnuckle.position;
            Vector3 along = (arm.Knuckle.position - arm.Hand.position).normalized;
            // The palm's normal, as ProceduralRig measures it: the way a curling finger closes.
            Vector3 palm = Vector3.Cross(along, across).normalized * side;
            if (palm.sqrMagnitude < 0.5f)
            {
                return;
            }

            for (int finger = 0; finger < PointRules.Fingers; finger++)
            {
                Transform[] joints = arm.Fingers[finger];
                if (finger == PointRules.Thumb)
                {
                    TuckThumb(joints, along, palm);
                    continue;
                }

                if (finger == PointRules.Index)
                {
                    for (int joint = 0; joint < PointRules.Joints; joint++)
                    {
                        if (joints[joint] != null)
                        {
                            joints[joint].localRotation = Quaternion.Slerp(joints[joint].localRotation, arm.Rest[finger][joint], IndexStraight * _weight);
                        }
                    }

                    continue;
                }

                if (joints[0] == null || joints[2] == null)
                {
                    continue;
                }

                Vector3 direction = (joints[2].position - joints[0].position).normalized;
                Vector3 axis = Vector3.Cross(direction, palm);
                if (axis.sqrMagnitude < 1e-6f)
                {
                    continue;
                }

                axis.Normalize();
                for (int joint = 0; joint < PointRules.Joints; joint++)
                {
                    if (joints[joint] != null)
                    {
                        joints[joint].rotation = Quaternion.AngleAxis(PointRules.Curl(finger, joint) * _weight, axis) * joints[joint].rotation;
                    }
                }
            }
        }

        /// <summary>
        /// The thumb swings in to lie along the curled fingers (<see cref="PointRules.ThumbTuck"/>, a little toward the palm)
        /// and its outer joints flex a touch, instead of sticking out sideways like a gun's hammer.
        /// </summary>
        private void TuckThumb(Transform[] joints, Vector3 along, Vector3 palm)
        {
            if (joints[0] == null || joints[2] == null)
            {
                return;
            }

            Vector3 thumb = (joints[2].position - joints[0].position).normalized;
            Vector3 want = Vector3.Lerp(along, palm, PointRules.ThumbIntoPalm).normalized;
            Quaternion swing = Quaternion.FromToRotation(thumb, want);
            joints[0].rotation = Quaternion.Slerp(Quaternion.identity, swing, PointRules.ThumbTuck * _weight) * joints[0].rotation;

            Vector3 axis = Vector3.Cross((joints[2].position - joints[0].position).normalized, palm);
            if (axis.sqrMagnitude < 1e-6f)
            {
                return;
            }

            axis.Normalize();
            for (int joint = 1; joint < PointRules.Joints; joint++)
            {
                if (joints[joint] != null)
                {
                    joints[joint].rotation = Quaternion.AngleAxis(PointRules.Curl(PointRules.Thumb, joint) * _weight, axis) * joints[joint].rotation;
                }
            }
        }

        /// <summary>Whether that side's hand holds something, which keeps its grip.</summary>
        /// <summary>
        /// Says whether a hand holds something, for a body with no <see cref="Hands"/> (the Procedural Animation Viewer's):
        /// a hand that does keeps its grip while the arm points.
        /// </summary>
        public System.Func<HandSide, bool> HoldsItemOverride { get; set; }

        private bool HoldsItem(HandSide side)
        {
            if (HoldsItemOverride != null)
            {
                return HoldsItemOverride(side);
            }

            if (_hands == null || _hands.PlayerHands == null)
            {
                return false;
            }

            for (int i = 0; i < _hands.PlayerHands.Count; i++)
            {
                Hand hand = _hands.PlayerHands[i];
                if (hand != null && hand.Side == side)
                {
                    return hand.ItemInHand != null;
                }
            }

            return false;
        }

        /// <summary>Turns <paramref name="bone"/> so the line to <paramref name="child"/> goes toward <paramref name="direction"/> by <paramref name="weight"/>.</summary>
        private static void Turn(Transform bone, Transform child, Vector3 direction, float weight)
        {
            Vector3 line = child.position - bone.position;
            if (line.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Quaternion turn = Quaternion.FromToRotation(line, direction);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, Mathf.Clamp01(weight)) * bone.rotation;
        }
    }
}
