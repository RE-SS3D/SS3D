using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Direction of travel relative to the body's facing, for a stance's walking poses: clockwise, 45° apart.</summary>
    public enum MoveDirection
    {
        Forward = 0,
        ForwardRight = 1,
        Right = 2,
        BackRight = 3,
        Back = 4,
        BackLeft = 5,
        Left = 6,
        ForwardLeft = 7,
    }

    /// <summary>
    /// The key poses the procedural animator builds on (stances, and later floor and hand poses). Data only: the
    /// baker fills the source takes' poses (edit the source and re-bake rather than the asset), and the procedural
    /// viewer captures the armed combat stances from the Animator-driven Human (re-capture there). A stance's walking and
    /// running poses are named after it with a <see cref="MovingSuffixes"/> or <see cref="RunningSuffixes"/> suffix, one
    /// per direction of travel.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Entities/Humanoid Key Pose Library", fileName = "HumanoidKeyPoseLibrary")]
    public sealed class HumanoidKeyPoseLibrary : ScriptableObject
    {
        /// <summary>Stance names baked from <c>HumanStancesDef.fbx</c>.</summary>
        public const string IdlePose = "Idle";

        /// <summary>Suffix of a stance's forward walking pose: its whole body averaged over a walk cycle.</summary>
        public const string MovingSuffix = ".Moving";

        /// <summary>Walking pose suffixes by <see cref="MoveDirection"/>, clockwise from forward.</summary>
        public static readonly string[] MovingSuffixes =
        {
            MovingSuffix, ".MovingForwardRight", ".MovingRight", ".MovingBackRight",
            ".MovingBack", ".MovingBackLeft", ".MovingLeft", ".MovingForwardLeft",
        };

        /// <summary>Running pose suffixes by <see cref="MoveDirection"/>, clockwise from forward.</summary>
        public static readonly string[] RunningSuffixes =
        {
            ".Running", ".RunningForwardRight", ".RunningRight", ".RunningBackRight",
            ".RunningBack", ".RunningBackLeft", ".RunningLeft", ".RunningForwardLeft",
        };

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

        /// <summary>The stance's forward walking pose (<see cref="MovingSuffix"/>), when it has one.</summary>
        public bool TryGetMoving(HumanoidKeyPose pose, out HumanoidKeyPose moving) => TryGetMoving(pose, MoveDirection.Forward, false, out moving);

        /// <summary>The stance's walking (or running) pose for one direction of travel, when it has one.</summary>
        public bool TryGetMoving(HumanoidKeyPose pose, MoveDirection direction, bool running, out HumanoidKeyPose moving)
        {
            moving = null;
            return pose != null && TryGet(pose.Name + (running ? RunningSuffixes : MovingSuffixes)[(int)direction], out moving);
        }

        /// <summary>Replaces the pose of the same name, or adds it; the others stay.</summary>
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
    }
}
