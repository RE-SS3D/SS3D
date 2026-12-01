using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The little the legs and hips give to a reach (the owner, 2026-11-30: pick things up with the upper body, without the
    /// legs moving much; the item can fly the last bit into the hand). The hips dip a little for a low spot and ease toward
    /// one out of the arm's reach, and the legs bend back onto the feet where they were. No step. Distances are for a body
    /// with 0.76 m legs and scale with the legs.
    /// </summary>
    internal sealed class ReachLunge
    {
        private const float ReferenceLeg = 0.76f;
        private const float MaxDip = 0.08f;
        private const float MaxLean = 0.08f;
        /// <summary>A spot on the floor bends the knees this far.</summary>
        private const float LowDip = 0.05f;
        /// <summary>How far short of straight the arm and legs stop.</summary>
        private const float ArmStretch = 0.95f;
        private const float LegStretch = 0.998f;

        private readonly Transform _hips;
        private readonly Transform[] _left;
        private readonly Transform[] _right;
        private Vector3 _leftFoot;
        private Vector3 _rightFoot;
        private Quaternion _leftRotation;
        private Quaternion _rightRotation;

        public ReachLunge(Animator animator)
        {
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _left = Leg(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            _right = Leg(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        }

        private bool HasLegs => _hips != null && _left != null && _right != null;

        /// <summary>Before the torso bends: where the feet stand this frame.</summary>
        public void RememberFeet()
        {
            if (!HasLegs)
            {
                return;
            }

            _left[2].GetPositionAndRotation(out _leftFoot, out _leftRotation);
            _right[2].GetPositionAndRotation(out _rightFoot, out _rightRotation);
        }

        /// <summary>
        /// After the torso has bent: the hips give toward <paramref name="spot"/> for the arm from <paramref name="shoulder"/>,
        /// by <paramref name="weight"/>, and the legs go back onto the remembered feet. <paramref name="low"/> is how near the
        /// floor the spot is, 0 to 1. <paramref name="give"/> scales how far the hips may go (a hold on a body gives more than
        /// a pickup).
        /// </summary>
        public void Apply(Transform body, Transform shoulder, Transform elbow, Transform wrist, Vector3 spot, float low, float weight,
            float give = 1f)
        {
            if (!HasLegs)
            {
                return;
            }

            weight = Mathf.Clamp01(weight);
            float legLength = Vector3.Distance(_left[0].position, _left[1].position) + Vector3.Distance(_left[1].position, _left[2].position);
            float scale = legLength / ReferenceLeg;
            float arm = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, wrist.position);
            Vector3 need = spot - shoulder.position;
            Vector3 missing = need.magnitude > arm * ArmStretch ? need - (need.normalized * (arm * ArmStretch)) : Vector3.zero;
            float dip = Mathf.Min((low * LowDip * scale * give) + (Mathf.Max(0f, -missing.y) * 0.25f * give), MaxDip * scale * give);
            Vector3 lean = Vector3.ClampMagnitude(new Vector3(missing.x, 0f, missing.z), MaxLean * scale * give);
            _hips.position += (lean + (Vector3.down * dip)) * weight;

            // Lower still if a leg cannot get back to its foot from there.
            _hips.position += Vector3.down * Mathf.Max(Short(_left[0], _leftFoot, legLength), Short(_right[0], _rightFoot, legLength));
            Bend(_left, _leftFoot, _leftRotation, body.forward);
            Bend(_right, _rightFoot, _rightRotation, body.forward);
        }

        /// <summary>How much lower a hip joint must be for its leg to reach <paramref name="foot"/>.</summary>
        private static float Short(Transform thigh, Vector3 foot, float legLength)
        {
            Vector3 offset = thigh.position - foot;
            float reach = legLength * LegStretch;
            float flat = new Vector2(offset.x, offset.z).magnitude;
            return flat < reach ? Mathf.Max(0f, offset.y - Mathf.Sqrt((reach * reach) - (flat * flat))) : 0f;
        }

        private static void Bend(Transform[] leg, Vector3 foot, Quaternion footRotation, Vector3 forward)
        {
            // The knee keeps the way it points (a touch forward, which also gives a straight leg a way to bend).
            Vector3 knee = leg[1].position - leg[0].position;
            HumanoidReachIk.TwoBone(leg[0], leg[1], leg[2], foot, knee + (forward * 0.06f));
            leg[2].rotation = footRotation;
        }

        private static Transform[] Leg(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot)
        {
            Transform[] leg = { animator.GetBoneTransform(upper), animator.GetBoneTransform(lower), animator.GetBoneTransform(foot) };
            return leg[0] != null && leg[1] != null && leg[2] != null ? leg : null;
        }
    }
}
