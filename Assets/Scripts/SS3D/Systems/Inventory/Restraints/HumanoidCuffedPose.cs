using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Inventory.Restraints
{
    /// <summary>
    /// A cuffed body's look, on every client: both hands held together at the small of the back with a ring on each wrist, and
    /// the arms jerking while it works at them. Runs after everything else that poses arms (the last is 30), from the
    /// replicated <see cref="BodyRestraint"/>. A ragdoll's bones are the physics': only the rings stay on it.
    /// </summary>
    [AddComponentMenu("")]
    [DefaultExecutionOrder(31)]
    public sealed class HumanoidCuffedPose : MonoBehaviour
    {
        /// <summary>Into the pose and out of it, without overshoot.</summary>
        private static readonly SpringShape Ease = new(2.5f, 1f, 0f);

        private const float ShakeHz = 3.5f;

        private readonly Arm _left = new() { Side = -1f };
        private readonly Arm _right = new() { Side = 1f };

        private BodyRestraint _restraint;
        private Ragdoll _ragdoll;
        private Transform _hips;
        /// <summary>From the hips bone's axes to the body's own (up along the trunk, forward out of the belly).</summary>
        private Quaternion _trunkFromHips;
        private SecondOrderFloat _raise;
        private float _weight;
        private bool _bound;
        private Mesh _leftMesh;
        private Mesh _rightMesh;
        private Material _material;

        /// <summary>How far into the pose the body is, 0 to 1.</summary>
        public float Weight => _weight;

        public void SetLook(Mesh left, Mesh right, Material material) => (_leftMesh, _rightMesh, _material) = (left, right, material);

        /// <summary>
        /// Where a wrist goes, from the hips in the trunk's axes: behind the back and a little above the hips, the two a
        /// chain's length apart. <paramref name="shake"/> (-1 to 1) is the jerk of someone working at their cuffs.
        /// </summary>
        public static Vector3 WristOffset(float side, float armLength, float shake) =>
            new Vector3(side * 0.13f, 0.06f + (0.035f * shake), -0.27f - (0.02f * shake * side)) * armLength;

        private void Start()
        {
            Animator animator = GetComponent<Animator>();
            _restraint = GetComponent<BodyRestraint>();
            _ragdoll = GetComponent<Ragdoll>();
            if (animator == null || !animator.isHuman || _restraint == null)
            {
                enabled = false;
                return;
            }

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _left.Bind(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -transform.forward);
            _right.Bind(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, -transform.forward);
            _bound = _hips != null && _left.Chain != null && _right.Chain != null;
            enabled = _bound;
            if (_bound)
            {
                _trunkFromHips = Quaternion.Inverse(RestRotation(animator, _hips)) * transform.rotation;
                _raise.Reset(0f);
            }
        }

        /// <summary>The bone's world rotation in the avatar's rest pose with the body standing here, whatever it does now.</summary>
        private Quaternion RestRotation(Animator animator, Transform bone)
        {
            Dictionary<string, Quaternion> rest = new();
            foreach (SkeletonBone entry in animator.avatar.humanDescription.skeleton)
            {
                rest[entry.name] = entry.rotation;
            }

            Quaternion rotation = Quaternion.identity;
            for (Transform at = bone; at != null && at != transform; at = at.parent)
            {
                rotation = (rest.TryGetValue(at.name, out Quaternion local) ? local : at.localRotation) * rotation;
            }

            return transform.rotation * rotation;
        }

        private void LateUpdate()
        {
            bool cuffed = _restraint.IsCuffed;
            if (!cuffed && _weight <= 0f)
            {
                return;
            }

            _left.ShowRing(cuffed, _leftMesh, _material);
            _right.ShowRing(cuffed, _rightMesh, _material);
            if (_ragdoll != null && _ragdoll.IsKnockedDown)
            {
                // Up from it with the hands already there, not swinging round again.
                _weight = cuffed ? 1f : 0f;
                _raise.Reset(_weight);
                _left.Bones.Release();
                _right.Bones.Release();
                return;
            }

            _weight = Mathf.Clamp01(_raise.Update(cuffed ? 1f : 0f, Time.deltaTime, Ease));
            if (!cuffed && _weight < 0.01f)
            {
                _weight = 0f;
                _raise.Reset(0f);
                _left.Bones.Release();
                _right.Bones.Release();
                return;
            }

            float shake = _restraint.IsStruggling ? Mathf.Sin(Time.time * ShakeHz * 2f * Mathf.PI) : 0f;
            Quaternion trunk = _hips.rotation * _trunkFromHips;
            _left.Pose(_hips.position, trunk, shake, _weight);
            _right.Pose(_hips.position, trunk, shake, _weight);
        }

        private sealed class Arm
        {
            public float Side;
            public TwoBoneChain Chain;
            public BoneSet Bones;
            private GameObject _ring;

            public void Bind(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand, Vector3 bend)
            {
                Transform upperBone = animator.GetBoneTransform(upper);
                Transform lowerBone = animator.GetBoneTransform(lower);
                Transform handBone = animator.GetBoneTransform(hand);
                if (upperBone == null || lowerBone == null || handBone == null)
                {
                    return;
                }

                Chain = new TwoBoneChain(upperBone, lowerBone, handBone, bend);
                Bones = new BoneSet(new List<Transform> { upperBone, lowerBone, handBone });
            }

            public void Pose(Vector3 hips, Quaternion trunk, float shake, float weight)
            {
                Bones.Begin();
                Vector3 wrist = hips + (trunk * WristOffset(Side, Chain.Length, shake));
                // The elbows go back and out, as they must for hands behind the back.
                Chain.Solve(wrist, trunk * new Vector3(Side, 0f, -1f));
                Bones.Blend(weight);
                Bones.End();
                if (_ring != null)
                {
                    // Round the wrist, its stub of chain toward the other one: the two meshes are mirrored, so one rule does both.
                    Vector3 along = Chain.End.position - Chain.Lower.position;
                    _ring.transform.rotation = Quaternion.LookRotation(along, Vector3.Cross(along, trunk * Vector3.left));
                }
            }

            /// <summary>Made once and then switched: the procedural rig keeps what it found under the bones when it was built.</summary>
            public void ShowRing(bool shown, Mesh mesh, Material material)
            {
                if (_ring == null)
                {
                    if (!shown || mesh == null)
                    {
                        return;
                    }

                    _ring = new GameObject("Handcuff");
                    _ring.transform.SetParent(Chain.End, false);
                    _ring.AddComponent<MeshFilter>().sharedMesh = mesh;
                    MeshRenderer renderer = _ring.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                if (_ring.activeSelf != shown)
                {
                    _ring.SetActive(shown);
                }
            }
        }
    }
}
