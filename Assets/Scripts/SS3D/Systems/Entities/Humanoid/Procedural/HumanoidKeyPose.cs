using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// One authored static pose for the SS3D humanoid rig: local bone rotations by bone name, plus the hips
    /// position and rotation relative to the character root (the floor point under the body, facing +Z).
    /// Baked from source takes by <c>HumanoidKeyPoseBaker</c>, or captured from the Animator-driven Human in the
    /// procedural viewer (<see cref="Capture"/>); read by <see cref="ProceduralRig.ApplyPose"/>.
    /// </summary>
    [Serializable]
    public sealed class HumanoidKeyPose
    {
        [SerializeField] private string _name;
        [SerializeField] private Vector3 _hipsPosition;
        [SerializeField] private Quaternion _hipsRotation = Quaternion.identity;
        [SerializeField] private string[] _boneNames = Array.Empty<string>();
        [SerializeField] private Quaternion[] _localRotations = Array.Empty<Quaternion>();

        public HumanoidKeyPose(string name, Vector3 hipsPosition, Quaternion hipsRotation, string[] boneNames, Quaternion[] localRotations)
        {
            if (boneNames == null || localRotations == null || boneNames.Length != localRotations.Length)
            {
                throw new ArgumentException("Bone names and rotations must be the same length.");
            }

            _name = name;
            _hipsPosition = hipsPosition;
            _hipsRotation = hipsRotation;
            _boneNames = boneNames;
            _localRotations = localRotations;
        }

        public string Name => _name;

        /// <summary>Hips position in character-root space, metres.</summary>
        public Vector3 HipsPosition => _hipsPosition;

        /// <summary>Hips rotation in character-root space.</summary>
        public Quaternion HipsRotation => _hipsRotation;

        public int BoneCount => _boneNames.Length;

        public string GetBoneName(int index) => _boneNames[index];

        public Quaternion GetLocalRotation(int index) => _localRotations[index];

        public IReadOnlyList<string> BoneNames => _boneNames;

        /// <summary>
        /// The pose a body holds right now: every bone under <paramref name="hips"/> (not what hangs from the item
        /// displays, such as a held item's copy) by its local rotation, and the hips relative to <paramref name="root"/>
        /// without the root's scale.
        /// </summary>
        public static HumanoidKeyPose Capture(string name, Transform root, Transform hips)
        {
            List<string> names = new();
            List<Quaternion> rotations = new();
            AddBones(hips, names, rotations);
            Quaternion inverseRoot = Quaternion.Inverse(root.rotation);
            return new HumanoidKeyPose(name, inverseRoot * (hips.position - root.position), inverseRoot * hips.rotation, names.ToArray(), rotations.ToArray());
        }

        /// <summary>
        /// The mean of several captures of the same bones (a walk cycle's samples, say): every rotation and the hips
        /// position averaged.
        /// </summary>
        public static HumanoidKeyPose Average(string name, IReadOnlyList<HumanoidKeyPose> samples)
        {
            if (samples == null || samples.Count == 0)
            {
                throw new ArgumentException("No samples to average.");
            }

            HumanoidKeyPose first = samples[0];
            Vector3 hips = Vector3.zero;
            Vector4 hipsRotation = Vector4.zero;
            Vector4[] sums = new Vector4[first.BoneCount];
            foreach (HumanoidKeyPose sample in samples)
            {
                if (sample.BoneCount != first.BoneCount)
                {
                    throw new ArgumentException("Samples must hold the same bones.");
                }

                hips += sample.HipsPosition;
                hipsRotation += Aligned(sample.HipsRotation, first.HipsRotation);
                for (int i = 0; i < sums.Length; i++)
                {
                    sums[i] += Aligned(sample.GetLocalRotation(i), first.GetLocalRotation(i));
                }
            }

            Quaternion[] rotations = new Quaternion[sums.Length];
            for (int i = 0; i < sums.Length; i++)
            {
                rotations[i] = ToRotation(sums[i]);
            }

            string[] names = new string[first.BoneCount];
            Array.Copy(first._boneNames, names, names.Length);
            return new HumanoidKeyPose(name, hips / samples.Count, ToRotation(hipsRotation), names, rotations);
        }

        /// <summary>
        /// A pose between two captures of the same bones (a crossfade's moment): every rotation slerped and the hips' pose
        /// interpolated by <paramref name="t"/>.
        /// </summary>
        public static HumanoidKeyPose Blend(string name, HumanoidKeyPose from, HumanoidKeyPose to, float t)
        {
            if (from == null || to == null || from.BoneCount != to.BoneCount)
            {
                throw new ArgumentException("Blended poses must hold the same bones.");
            }

            Quaternion[] rotations = new Quaternion[from.BoneCount];
            for (int i = 0; i < rotations.Length; i++)
            {
                rotations[i] = Quaternion.Slerp(from._localRotations[i], to._localRotations[i], t);
            }

            string[] names = new string[from.BoneCount];
            Array.Copy(from._boneNames, names, names.Length);
            return new HumanoidKeyPose(name, Vector3.Lerp(from._hipsPosition, to._hipsPosition, t),
                Quaternion.Slerp(from._hipsRotation, to._hipsRotation, t), names, rotations);
        }

        private static void AddBones(Transform bone, List<string> names, List<Quaternion> rotations)
        {
            names.Add(bone.name);
            rotations.Add(bone.localRotation);
            if (bone.name == HumanoidBoneNames.HoldLeft || bone.name == HumanoidBoneNames.HoldRight)
            {
                return;
            }

            foreach (Transform child in bone)
            {
                AddBones(child, names, rotations);
            }
        }

        /// <summary>The rotation as a 4-vector on the same side of the 4-sphere as <paramref name="reference"/> (q and -q are one rotation).</summary>
        private static Vector4 Aligned(Quaternion rotation, Quaternion reference)
        {
            Vector4 v = new(rotation.x, rotation.y, rotation.z, rotation.w);
            return Quaternion.Dot(rotation, reference) < 0f ? -v : v;
        }

        private static Quaternion ToRotation(Vector4 sum)
        {
            Vector4 n = sum.normalized;
            return new Quaternion(n.x, n.y, n.z, n.w);
        }
    }
}
