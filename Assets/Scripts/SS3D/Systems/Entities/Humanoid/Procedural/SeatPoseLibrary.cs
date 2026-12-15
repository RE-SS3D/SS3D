using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The whole-body poses a body takes on an object (catalog U23: a seat), one per pose id (<c>SeatAnchor</c>'s Pose Id: Chair,
    /// OfficeChair…), authored in the procedural viewer's Objects tab. Each is a <see cref="HumanoidKeyPose"/> whose hips are
    /// relative to the seat's spot (its surface under the hips, facing the way the sitter faces) instead of the character root.
    /// A seat whose id has no pose here sits in the procedural pose (<see cref="SeatLayer"/>).
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Animation/Seat Pose Library", fileName = "HumanSeatPoses")]
    public sealed class SeatPoseLibrary : ScriptableObject
    {
        [SerializeField] private List<HumanoidKeyPose> _poses = new();

        public IReadOnlyList<HumanoidKeyPose> Poses => _poses;

        public bool TryGet(string poseId, out HumanoidKeyPose pose)
        {
            pose = null;
            if (string.IsNullOrEmpty(poseId))
            {
                return false;
            }

            foreach (HumanoidKeyPose candidate in _poses)
            {
                if (candidate != null && candidate.Name == poseId)
                {
                    pose = candidate;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Adds <paramref name="pose"/>, or replaces the one with its name.</summary>
        public void SetPose(HumanoidKeyPose pose)
        {
            for (int i = 0; i < _poses.Count; i++)
            {
                if (_poses[i] != null && _poses[i].Name == pose.Name)
                {
                    _poses[i] = pose;
                    return;
                }
            }

            _poses.Add(pose);
        }

        /// <summary>Takes the pose with id <paramref name="poseId"/> out: that seat goes back to the procedural pose.</summary>
        public bool Remove(string poseId) => _poses.RemoveAll(pose => pose != null && pose.Name == poseId) > 0;
    }
}
