using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The key poses the procedural animator builds on (stances, and later floor and hand poses). Data only; the
    /// baker fills it from source takes, so edit the source and re-bake rather than editing the asset.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Entities/Humanoid Key Pose Library", fileName = "HumanoidKeyPoseLibrary")]
    public sealed class HumanoidKeyPoseLibrary : ScriptableObject
    {
        /// <summary>Stance names baked from <c>HumanStancesDef.fbx</c>.</summary>
        public const string IdlePose = "Idle";

        [SerializeField] private List<HumanoidKeyPose> _poses = new();

        public IReadOnlyList<HumanoidKeyPose> Poses => _poses;

        public bool TryGet(string poseName, out HumanoidKeyPose pose)
        {
            for (int i = 0; i < _poses.Count; i++)
            {
                if (_poses[i] != null && _poses[i].Name == poseName)
                {
                    pose = _poses[i];
                    return true;
                }
            }

            pose = null;
            return false;
        }

        /// <summary>Replaces every pose. Baker only.</summary>
        public void SetPoses(IEnumerable<HumanoidKeyPose> poses)
        {
            _poses = new List<HumanoidKeyPose>(poses);
        }
    }
}
