using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The SS3D humanoid skeleton bound by bone name: the bones the procedural animator drives, their rest pose,
    /// and the leg and arm hinge chains. Create it while the bones hold the model's rest pose (before any
    /// Animator has evaluated), so the hinge axes come from the T-pose.
    /// </summary>
    public sealed class ProceduralRig
    {
        private readonly Transform[] _bones;
        private readonly Quaternion[] _restLocalRotations;
        private readonly Vector3[] _restLocalPositions;
        private readonly Dictionary<string, int> _boneIndex = new();
        private readonly Dictionary<HumanoidKeyPose, int[]> _poseMaps = new();

        private ProceduralRig(Transform root, Transform armature)
        {
            Root = root;
            Armature = armature;
            Transform[] all = armature.GetComponentsInChildren<Transform>(true);
            _bones = all;
            _restLocalRotations = new Quaternion[all.Length];
            _restLocalPositions = new Vector3[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                _restLocalRotations[i] = all[i].localRotation;
                _restLocalPositions[i] = all[i].localPosition;
                _boneIndex.TryAdd(all[i].name, i);
            }

            Hips = Bone(HumanoidBoneNames.Hips);
            Spine = Bone(HumanoidBoneNames.Spine);
            Chest = Bone(HumanoidBoneNames.Chest);
            Neck = Bone(HumanoidBoneNames.Neck);
            Head = Bone(HumanoidBoneNames.Head);
            ToesLeft = Bone(HumanoidBoneNames.ToesLeft);
            ToesRight = Bone(HumanoidBoneNames.ToesRight);
            ShoulderLeft = Bone(HumanoidBoneNames.ShoulderLeft);
            ShoulderRight = Bone(HumanoidBoneNames.ShoulderRight);

            Vector3 forward = root.forward;
            LegLeft = new TwoBoneChain(
                Bone(HumanoidBoneNames.ThighLeft), Bone(HumanoidBoneNames.LowerLegLeft), Bone(HumanoidBoneNames.FootLeft), forward);
            LegRight = new TwoBoneChain(
                Bone(HumanoidBoneNames.ThighRight), Bone(HumanoidBoneNames.LowerLegRight), Bone(HumanoidBoneNames.FootRight), forward);
            ArmLeft = new TwoBoneChain(
                Bone(HumanoidBoneNames.UpperArmLeft), Bone(HumanoidBoneNames.ForearmLeft), Bone(HumanoidBoneNames.HandLeft), -forward);
            ArmRight = new TwoBoneChain(
                Bone(HumanoidBoneNames.UpperArmRight), Bone(HumanoidBoneNames.ForearmRight), Bone(HumanoidBoneNames.HandRight), -forward);
            FingersLeft = FindFingers(true);
            FingersRight = FindFingers(false);
        }

        /// <summary>The character root: the floor point under the body, facing the body's forward.</summary>
        public Transform Root { get; }
        public Transform Armature { get; }
        public Transform Hips { get; }
        public Transform Spine { get; }
        public Transform Chest { get; }
        public Transform Neck { get; }
        public Transform Head { get; }
        public Transform ToesLeft { get; }
        public Transform ToesRight { get; }
        public Transform ShoulderLeft { get; }
        public Transform ShoulderRight { get; }
        public TwoBoneChain LegLeft { get; }
        public TwoBoneChain LegRight { get; }
        public TwoBoneChain ArmLeft { get; }
        public TwoBoneChain ArmRight { get; }

        /// <summary>
        /// The curling fingers' joints, knuckle out (<see cref="HumanoidBoneNames.CurlingFingers"/>). Optional: a finger
        /// with a joint missing is left out.
        /// </summary>
        public IReadOnlyList<Transform[]> FingersLeft { get; }
        public IReadOnlyList<Transform[]> FingersRight { get; }

        /// <summary>Binds the rig under <paramref name="root"/>; false (with a reason) when a required bone is missing.</summary>
        public static bool TryCreate(Transform root, out ProceduralRig rig, out string error)
        {
            rig = null;
            Transform armature = FindDeep(root, HumanoidBoneNames.Armature);
            if (armature == null)
            {
                error = $"No '{HumanoidBoneNames.Armature}' under {root.name}.";
                return false;
            }

            string[] required =
            {
                HumanoidBoneNames.Hips, HumanoidBoneNames.Spine, HumanoidBoneNames.Chest, HumanoidBoneNames.Neck,
                HumanoidBoneNames.Head, HumanoidBoneNames.ThighLeft, HumanoidBoneNames.LowerLegLeft,
                HumanoidBoneNames.FootLeft, HumanoidBoneNames.ToesLeft, HumanoidBoneNames.ThighRight,
                HumanoidBoneNames.LowerLegRight, HumanoidBoneNames.FootRight, HumanoidBoneNames.ToesRight,
                HumanoidBoneNames.ShoulderLeft, HumanoidBoneNames.UpperArmLeft, HumanoidBoneNames.ForearmLeft,
                HumanoidBoneNames.HandLeft, HumanoidBoneNames.ShoulderRight, HumanoidBoneNames.UpperArmRight,
                HumanoidBoneNames.ForearmRight, HumanoidBoneNames.HandRight,
            };
            foreach (string boneName in required)
            {
                if (FindDeep(armature, boneName) == null)
                {
                    error = $"Missing bone '{boneName}' under {armature.name}.";
                    return false;
                }
            }

            rig = new ProceduralRig(root, armature);
            error = null;
            return true;
        }

        /// <summary>Puts every bone back to its rest local pose.</summary>
        public void ResetToRest()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _restLocalRotations[i];
                _bones[i].localPosition = _restLocalPositions[i];
            }
        }

        /// <summary>
        /// Writes <paramref name="pose"/>: local rotations on every bone it names (other bones keep their rest
        /// rotation), and the hips placed at the pose's root-space position and rotation.
        /// </summary>
        public void ApplyPose(HumanoidKeyPose pose)
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                _bones[i].localRotation = _restLocalRotations[i];
                _bones[i].localPosition = _restLocalPositions[i];
            }

            int[] map = GetPoseMap(pose);
            for (int i = 0; i < map.Length; i++)
            {
                int bone = map[i];
                if (bone >= 0 && _bones[bone] != Hips)
                {
                    _bones[bone].localRotation = pose.GetLocalRotation(i);
                }
            }

            Hips.SetPositionAndRotation(
                Root.TransformPoint(pose.HipsPosition),
                Root.rotation * pose.HipsRotation);
        }

        /// <summary>A world-space point expressed in root space (yaw frame on the floor, no scale).</summary>
        public Vector3 ToRootSpace(Vector3 worldPoint) => Quaternion.Inverse(Root.rotation) * (worldPoint - Root.position);

        public Quaternion ToRootSpace(Quaternion worldRotation) => Quaternion.Inverse(Root.rotation) * worldRotation;

        private int[] GetPoseMap(HumanoidKeyPose pose)
        {
            if (_poseMaps.TryGetValue(pose, out int[] map))
            {
                return map;
            }

            map = new int[pose.BoneCount];
            for (int i = 0; i < map.Length; i++)
            {
                map[i] = _boneIndex.TryGetValue(pose.GetBoneName(i), out int index) ? index : -1;
            }

            _poseMaps[pose] = map;
            return map;
        }

        private List<Transform[]> FindFingers(bool left)
        {
            List<Transform[]> fingers = new();
            foreach (string finger in HumanoidBoneNames.CurlingFingers)
            {
                Transform[] joints = new Transform[HumanoidBoneNames.FingerJoints];
                bool complete = true;
                for (int i = 0; i < joints.Length && complete; i++)
                {
                    joints[i] = Bone(HumanoidBoneNames.FingerJoint(finger, i + 1, left));
                    complete = joints[i] != null;
                }

                if (complete)
                {
                    fingers.Add(joints);
                }
            }

            return fingers;
        }

        private Transform Bone(string boneName)
        {
            return _boneIndex.TryGetValue(boneName, out int index) ? _bones[index] : null;
        }

        private static Transform FindDeep(Transform parent, string childName)
        {
            if (parent.name == childName)
            {
                return parent;
            }

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
