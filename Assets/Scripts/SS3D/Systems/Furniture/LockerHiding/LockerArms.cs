using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>
    /// The arms of someone standing in an open locker, on every client: drawn in, hands before the belly, as they are wider than it
    /// is. <see cref="LockerOccupants"/> asks each frame they stand there. A hand that holds something keeps its own pose, and both
    /// give way to a reach, a throw or a point, which run after the animation as this does.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(24)] // after the reach (20) and the dragging hand (22), before a point (26)
    public sealed class LockerArms : MonoBehaviour
    {
        private const float Seconds = 0.2f;

        /// <summary>Where a wrist goes from the middle of the shoulders: out to its side, up and forward, in lengths of the arm.</summary>
        private static readonly Vector3 Wrist = new(0.12f, -0.62f, 0.38f);

        /// <summary>The elbows go back rather than out.</summary>
        private static readonly Vector3 Elbow = new(0.15f, 0f, -1f);

        private readonly Arm _left = new(HandSide.Left);
        private readonly Arm _right = new(HandSide.Right);
        private Ragdoll _ragdoll;
        private HumanoidPointGesture _gestures;
        private Hands _hands;
        private int _askedOn = -1;

        /// <summary>How far in the arms are, 0 to 1 (scenarios).</summary>
        public float Weight => Mathf.Max(_left.Weight, _right.Weight);

        /// <summary>This frame <paramref name="body"/> stands in a locker.</summary>
        public static void DrawIn(GameObject body)
        {
            if (!body.TryGetComponent(out LockerArms arms))
            {
                if (!body.TryGetComponent(out Animator animator) || !animator.isHuman)
                {
                    return;
                }

                arms = body.AddComponent<LockerArms>();
                arms._left.Bind(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
                arms._right.Bind(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            }

            arms._askedOn = Time.frameCount;
            arms.enabled = arms._left.IsBound && arms._right.IsBound;
        }

        private void Awake()
        {
            _ragdoll = GetComponent<Ragdoll>();
            _gestures = GetComponent<HumanoidPointGesture>();
            _hands = GetComponent<Hands>();
        }

        private void LateUpdate()
        {
            bool stands = _askedOn == Time.frameCount;
            if (_ragdoll != null && _ragdoll.IsKnockedDown)
            {
                LetGo();
                return;
            }

            bool free = stands && (_gestures == null || !_gestures.IsBlocked);
            Vector3 right = _right.Shoulder - _left.Shoulder;
            right.y = 0f;
            Quaternion facing = right.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)) : transform.rotation;
            Vector3 middle = (_left.Shoulder + _right.Shoulder) * 0.5f;
            float step = Time.deltaTime / Seconds;
            _left.Pose(middle, facing, free && !Holds(HandSide.Left), step);
            _right.Pose(middle, facing, free && !Holds(HandSide.Right), step);
            enabled = stands || Weight > 0f;
        }

        private void OnDisable() => LetGo();

        private void LetGo()
        {
            _left.LetGo();
            _right.LetGo();
        }

        private bool Holds(HandSide side)
        {
            if (_hands == null || _hands.PlayerHands == null)
            {
                return false;
            }

            foreach (Hand hand in _hands.PlayerHands)
            {
                if (hand != null && hand.Side == side)
                {
                    return hand.ItemInHand != null;
                }
            }

            return false;
        }

        private sealed class Arm
        {
            private readonly float _sign;
            private TwoBoneChain _chain;
            private BoneSet _bones;

            public Arm(HandSide side) => _sign = PointRules.SideSign(side);

            public float Weight { get; private set; }

            public bool IsBound => _chain != null;

            public Vector3 Shoulder => _chain.Upper.position;

            public void Bind(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
            {
                Transform upperBone = animator.GetBoneTransform(upper);
                Transform lowerBone = animator.GetBoneTransform(lower);
                Transform handBone = animator.GetBoneTransform(hand);
                if (upperBone != null && lowerBone != null && handBone != null)
                {
                    _chain = new TwoBoneChain(upperBone, lowerBone, handBone, -animator.transform.forward);
                    _bones = new BoneSet(new List<Transform> { upperBone, lowerBone });
                }
            }

            public void Pose(Vector3 middle, Quaternion facing, bool drawnIn, float step)
            {
                Weight = Mathf.MoveTowards(Weight, drawnIn ? 1f : 0f, step);
                if (Weight <= 0f)
                {
                    _bones.Release();
                    return;
                }

                _bones.Begin();
                _chain.Solve(middle + (facing * Mirrored(Wrist) * _chain.Length), facing * Mirrored(Elbow));
                _bones.Blend(Mathf.SmoothStep(0f, 1f, Weight));
                _bones.End();
            }

            public void LetGo()
            {
                Weight = 0f;
                _bones?.Release();
            }

            private Vector3 Mirrored(Vector3 way) => new(way.x * _sign, way.y, way.z);
        }
    }
}
