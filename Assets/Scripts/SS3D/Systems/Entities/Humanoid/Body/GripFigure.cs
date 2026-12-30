using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The bones of one body that the grip turns on top of the animation. Where nothing posed a bone again since the
    /// last time (a body posed less often), <see cref="Begin"/> puts the animation's pose back, so turns never build up.
    /// </summary>
    internal sealed class GripFigure
    {
        private Transform[] _bones;
        private Pose[] _animated;
        private Pose[] _written;
        private bool _hasWritten;

        public Transform Root { get; private set; }
        public Transform Hips { get; private set; }
        public Transform Spine { get; private set; }
        public Transform Head { get; private set; }

        /// <summary>The highest trunk bone, between the shoulders.</summary>
        public Transform Chest { get; private set; }
        public HumanoidLimbs Limbs { get; private set; }

        /// <summary>The figure for <paramref name="animator"/>, or null for anything but a whole humanoid.</summary>
        public static GripFigure Of(Animator animator)
        {
            HumanoidLimbs limbs = HumanoidLimbs.Of(animator);
            if (limbs == null)
            {
                return null;
            }

            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (hips == null || spine == null || head == null)
            {
                return null;
            }

            Transform[] bones = new Transform[3 + (HumanoidLimbs.Count * 3)];
            bones[0] = hips;
            bones[1] = spine;
            bones[2] = head;
            for (int limb = 0; limb < HumanoidLimbs.Count; limb++)
            {
                bones[3 + (limb * 3)] = limbs.Upper(limb);
                bones[4 + (limb * 3)] = limbs.Lower(limb);
                bones[5 + (limb * 3)] = limbs.End(limb);
            }

            return new GripFigure
            {
                Root = animator.transform,
                Hips = hips,
                Spine = spine,
                Head = head,
                Chest = HoldPose.ChestOf(animator),
                Limbs = limbs,
                _bones = bones,
                _animated = new Pose[bones.Length],
                _written = new Pose[bones.Length],
            };
        }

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
        }
    }
}
