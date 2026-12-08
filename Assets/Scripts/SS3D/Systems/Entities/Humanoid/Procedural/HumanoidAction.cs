using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Which bones an action takes over while it plays.</summary>
    public enum ActionBodyPart
    {
        /// <summary>The spine, chest, shoulders, arms and hands, as the Animator's Upper Body layer: the legs keep walking.</summary>
        UpperBody,
        /// <summary>Every bone: the gait stops for the action.</summary>
        WholeBody,
        /// <summary>Every bone, played round and round until the body leaves it.</summary>
        Loop,
    }

    /// <summary>A named moment in an action (contact, release), in seconds of the action at natural speed.</summary>
    [Serializable]
    public struct ActionMark
    {
        public string Name;
        public float Time;

        public ActionMark(string name, float time)
        {
            Name = name;
            Time = time;
        }
    }

    /// <summary>One key of an action: every bone's local rotation and the hips' root-space pose at a moment.</summary>
    [Serializable]
    public sealed class ActionKey
    {
        public float Time;
        public Vector3 HipsPosition;
        public Quaternion HipsRotation = Quaternion.identity;
        public Quaternion[] Rotations = Array.Empty<Quaternion>();
    }

    /// <summary>
    /// A one-shot or looping motion captured from the Animator-driven Human's clip: timed key poses (the clip's timing marks
    /// are always keys; the rest are picked so the hands and the held item's far end stay within a tolerance of the clip),
    /// played along a smooth curve by <see cref="ActionCurve"/>. Captured right-handed, standing and aiming straight ahead;
    /// the procedural animator mirrors it for the left hand. Captured in the procedural viewer (re-capture there rather
    /// than editing the asset). Phase 3 of Documents/architecture/2026-11_procedural-humanoid-animation.md.
    /// </summary>
    [Serializable]
    public sealed class HumanoidAction
    {
        /// <summary>A swing's contact: the moment the server resolves the hit (the end of the windup).</summary>
        public const string StrikeMark = "Strike";

        /// <summary>A throw's release: the moment the item leaves the hand (the server launches it then).</summary>
        public const string ReleaseMark = "Release";

        /// <summary>An interaction's contact: the hand reaches the item, surface or handle (the server runs the interaction then).</summary>
        public const string ContactMark = "Contact";

        /// <summary>A walk or run cycle's left foot at its furthest behind the hips, about where it leaves the floor.</summary>
        public const string LeftLiftMark = "LeftLift";

        /// <summary>A walk or run cycle's left foot at its furthest ahead of the hips, about where it lands.</summary>
        public const string LeftLandMark = "LeftLand";

        [SerializeField] private string _name;
        [SerializeField] private float _length;
        [SerializeField] private ActionBodyPart _part;
        [Tooltip("Seconds the action takes to blend in from whatever the body was doing (the Animator's entry transition).")]
        [SerializeField] private float _blendInSeconds = 0.1f;
        [Tooltip("Action time (natural speed) at which it starts blending back to the stance (the Animator's exit time).")]
        [SerializeField] private float _blendOutStart;
        [Tooltip("Seconds the blend back to the stance takes.")]
        [SerializeField] private float _blendOutSeconds = 0.15f;
        [SerializeField] private string[] _boneNames = Array.Empty<string>();
        [SerializeField] private List<ActionMark> _marks = new();
        [SerializeField] private List<ActionKey> _keys = new();
        [Tooltip("How far the root has travelled since the start, in the root's starting frame, sampled evenly over the action (a fall's root motion). Empty: the action stays where it is.")]
        [SerializeField] private Vector3[] _rootPath = Array.Empty<Vector3>();

        [NonSerialized] private HumanoidKeyPose[] _keyPoses;

        public HumanoidAction(string name, float length, ActionBodyPart part, float blendInSeconds, float blendOutStart, float blendOutSeconds,
            string[] boneNames, IEnumerable<ActionMark> marks, IEnumerable<ActionKey> keys)
        {
            _name = name;
            _length = length;
            _part = part;
            _blendInSeconds = blendInSeconds;
            _blendOutStart = blendOutStart;
            _blendOutSeconds = blendOutSeconds;
            _boneNames = boneNames ?? Array.Empty<string>();
            _marks = new List<ActionMark>(marks ?? Array.Empty<ActionMark>());
            _keys = new List<ActionKey>(keys ?? Array.Empty<ActionKey>());
            foreach (ActionKey key in _keys)
            {
                if (key.Rotations == null || key.Rotations.Length != _boneNames.Length)
                {
                    throw new ArgumentException($"Action '{name}': every key needs one rotation per bone.");
                }
            }
        }

        /// <summary>The action's name: the Animator state it was captured from.</summary>
        public string Name => _name;

        /// <summary>Length at natural speed, seconds.</summary>
        public float Length => _length;

        public ActionBodyPart Part => _part;

        public float BlendInSeconds => _blendInSeconds;

        public float BlendOutStart => _blendOutStart;

        public float BlendOutSeconds => _blendOutSeconds;

        public IReadOnlyList<string> BoneNames => _boneNames;

        public IReadOnlyList<ActionMark> Marks => _marks;

        public IReadOnlyList<ActionKey> Keys => _keys;

        /// <summary>The action moves the root (a fall's travel, from the clip's root motion).</summary>
        public bool HasRootPath => _rootPath != null && _rootPath.Length > 1;

        /// <summary>The root's travel samples, evenly spread from the start to <see cref="Length"/>.</summary>
        public IReadOnlyList<Vector3> RootPath => _rootPath ?? Array.Empty<Vector3>();

        /// <summary>Gives the action a root path: the root's travel since the start, in its starting frame, sampled evenly from 0 to the length.</summary>
        public void SetRootPath(IReadOnlyList<Vector3> path)
        {
            _rootPath = path == null ? Array.Empty<Vector3>() : new List<Vector3>(path).ToArray();
        }

        /// <summary>
        /// How far the root has travelled <paramref name="time"/> seconds in, in its starting frame (zero without a root path,
        /// the whole travel past the end): linear between the samples.
        /// </summary>
        public Vector3 RootTravelAt(float time)
        {
            return RootTravelAt(_rootPath, _length, time);
        }

        /// <summary><see cref="RootTravelAt(float)"/> over any evenly spread path from 0 to <paramref name="length"/>.</summary>
        public static Vector3 RootTravelAt(IReadOnlyList<Vector3> path, float length, float time)
        {
            if (path == null || path.Count == 0)
            {
                return Vector3.zero;
            }

            if (path.Count == 1 || length <= 0f || time <= 0f)
            {
                return path[0];
            }

            float at = Mathf.Clamp01(time / length) * (path.Count - 1);
            int index = Mathf.Min(Mathf.FloorToInt(at), path.Count - 2);
            return Vector3.Lerp(path[index], path[index + 1], at - index);
        }

        /// <summary>The time of the mark named <paramref name="markName"/>, when the action has it.</summary>
        public bool TryGetMark(string markName, out float time)
        {
            foreach (ActionMark mark in _marks)
            {
                if (mark.Name == markName)
                {
                    time = mark.Time;
                    return true;
                }
            }

            time = 0f;
            return false;
        }

        /// <summary>Each key as a key pose (made once and kept), for the rig and <see cref="ActionCurve"/>.</summary>
        public IReadOnlyList<HumanoidKeyPose> KeyPoses
        {
            get
            {
                if (_keyPoses == null || _keyPoses.Length != _keys.Count)
                {
                    _keyPoses = new HumanoidKeyPose[_keys.Count];
                    for (int i = 0; i < _keys.Count; i++)
                    {
                        ActionKey key = _keys[i];
                        _keyPoses[i] = new HumanoidKeyPose($"{_name}@{key.Time:F3}", key.HipsPosition, key.HipsRotation, _boneNames, key.Rotations);
                    }
                }

                return _keyPoses;
            }
        }

        /// <summary>The key times, in order.</summary>
        public float[] KeyTimes()
        {
            float[] times = new float[_keys.Count];
            for (int i = 0; i < times.Length; i++)
            {
                times[i] = _keys[i].Time;
            }

            return times;
        }

        /// <summary>An action from timed key poses that all hold the same bones (a capture's chosen samples).</summary>
        public static HumanoidAction FromPoses(string name, float length, ActionBodyPart part, float blendInSeconds, float blendOutStart,
            float blendOutSeconds, IEnumerable<ActionMark> marks, IReadOnlyList<float> times, IReadOnlyList<HumanoidKeyPose> poses)
        {
            if (times == null || poses == null || times.Count != poses.Count || poses.Count == 0)
            {
                throw new ArgumentException("An action needs at least one key, with a time for each.");
            }

            string[] boneNames = new string[poses[0].BoneCount];
            for (int b = 0; b < boneNames.Length; b++)
            {
                boneNames[b] = poses[0].GetBoneName(b);
            }

            List<ActionKey> keys = new();
            for (int k = 0; k < poses.Count; k++)
            {
                HumanoidKeyPose pose = poses[k];
                if (pose.BoneCount != boneNames.Length)
                {
                    throw new ArgumentException("Every key must hold the same bones.");
                }

                Quaternion[] rotations = new Quaternion[boneNames.Length];
                for (int b = 0; b < rotations.Length; b++)
                {
                    rotations[b] = pose.GetLocalRotation(b);
                }

                keys.Add(new ActionKey { Time = times[k], HipsPosition = pose.HipsPosition, HipsRotation = pose.HipsRotation, Rotations = rotations });
            }

            return new HumanoidAction(name, length, part, blendInSeconds, blendOutStart, blendOutSeconds, boneNames, marks, keys);
        }
    }
}
