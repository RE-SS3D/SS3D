using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// One authored static pose for the SS3D humanoid rig: local bone rotations by bone name, plus the hips
    /// position and rotation relative to the character root (the floor point under the body, facing +Z).
    /// Baked from source takes by <c>HumanoidKeyPoseBaker</c>; read by <see cref="ProceduralRig.ApplyPose"/>.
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
    }
}
