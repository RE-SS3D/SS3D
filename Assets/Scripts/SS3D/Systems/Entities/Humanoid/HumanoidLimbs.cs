using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A humanoid's four limbs by number, as a drag holds one (<see cref="Dragging.DragRules.ChooseLimb"/>): the left and right
    /// arm, then the left and right leg, each its upper bone, lower bone and end (hand or foot).
    /// </summary>
    internal sealed class HumanoidLimbs
    {
        public const int Count = 4;
        public const int ArmCount = 2;

        private static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
        };

        private readonly Transform[] _bones;

        private HumanoidLimbs(Transform[] bones) => _bones = bones;

        public static bool IsLeg(int limb) => limb >= ArmCount;

        /// <summary>The limbs of <paramref name="animator"/>'s body, or null for anything but a whole humanoid.</summary>
        public static HumanoidLimbs Of(Animator animator)
        {
            if (animator == null || !animator.isHuman)
            {
                return null;
            }

            Transform[] bones = new Transform[Bones.Length];
            for (int i = 0; i < Bones.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(Bones[i]);
                if (bones[i] == null)
                {
                    return null;
                }
            }

            return new HumanoidLimbs(bones);
        }

        public Transform Upper(int limb) => _bones[limb * 3];

        public Transform Lower(int limb) => _bones[(limb * 3) + 1];

        public Transform End(int limb) => _bones[(limb * 3) + 2];
    }
}
