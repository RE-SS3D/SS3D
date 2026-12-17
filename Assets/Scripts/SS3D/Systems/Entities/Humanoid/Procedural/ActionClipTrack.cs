using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>What a track of an arm's keys holds. Each track is keyed on its own: the wrist's path can be edited, keyed and unkeyed without the fingers.</summary>
    public enum ActionClipChannel
    {
        /// <summary>The wrist: where the hand goes.</summary>
        Path,
        /// <summary>The side of the arm the elbow bends to (<see cref="ActionClipElbow"/>).</summary>
        Elbow,
        /// <summary>The hand's turn at the wrist, and the forearm's twist.</summary>
        Hand,
        /// <summary>Every finger joint's turn.</summary>
        Fingers,
        /// <summary>The shoulder girdle's turn.</summary>
        Shoulder,
        /// <summary>The spine's and chest's turns (on the acting arm only).</summary>
        Torso,
        /// <summary>The neck's and head's turns (on the acting arm only).</summary>
        Head,
    }

    /// <summary>One key of an <see cref="ActionClipTrack"/>: its moment, how it eases on to the next, and its point or its bones' turns.</summary>
    [Serializable]
    public sealed class ActionClipKey
    {
        /// <summary>The key's own number in its clip, kept as keys are added, moved and removed (0: not given one yet).</summary>
        public int Id;

        public float Time;

        /// <summary>PATH's wrist, in the anchor's frame at the body's rest size (metres), or the side ELBOW's elbow bends to (<see cref="ActionClipElbow"/>); unused on the turn tracks.</summary>
        public Vector3 Point;

        /// <summary>A turn track's: one local rotation per bone of <see cref="ActionClipTrack.Bones"/>; empty on PATH and ELBOW.</summary>
        public Quaternion[] Rotations = Array.Empty<Quaternion>();

        /// <summary>How the track moves on from this key to its next.</summary>
        public ActionClipEase Ease;

        /// <summary>The timing curve's handles (x1, y1, x2, y2) when <see cref="Ease"/> is CUSTOM (<see cref="ActionClipEasing"/>).</summary>
        public Vector4 Handles;

        public ActionClipKey Clone()
        {
            return new ActionClipKey
            {
                Id = Id, Time = Time, Point = Point, Rotations = (Quaternion[])Rotations.Clone(), Ease = Ease, Handles = Handles,
            };
        }
    }

    /// <summary>
    /// The whole arm at one moment: the wrist, the elbow point and every bone's turn (in <see cref="ActionClipArm.BoneNames"/>
    /// order). A take is read into poses, COPY holds one, and clips saved before tracks kept their keys as poses.
    /// </summary>
    [Serializable]
    public sealed class ActionClipPose
    {
        public float Time;

        /// <summary>The wrist, in the anchor's frame at the body's rest size (metres).</summary>
        public Vector3 Hand;

        /// <summary>A point the elbow bends toward, in the anchor's frame at the body's rest size.</summary>
        public Vector3 Elbow;

        /// <summary>One local rotation per bone of the arm.</summary>
        public Quaternion[] Rotations = Array.Empty<Quaternion>();

        public ActionClipEase Ease;

        public ActionClipPose Clone()
        {
            return new ActionClipPose { Time = Time, Hand = Hand, Elbow = Elbow, Rotations = (Quaternion[])Rotations.Clone(), Ease = Ease };
        }

        /// <summary>
        /// This pose's value for <paramref name="track"/>, as a key at the pose's time and ease; ELBOW's is the side its point is
        /// on, of the line from <paramref name="pivot"/> to the wrist (<see cref="ActionClipElbow"/>).
        /// </summary>
        public ActionClipKey KeyFor(ActionClipTrack track, Vector3 pivot, Vector3 reach)
        {
            ActionClipKey key = new() { Time = Time, Ease = Ease };
            switch (track.Channel)
            {
                case ActionClipChannel.Path:
                    key.Point = Hand;
                    break;
                case ActionClipChannel.Elbow:
                    ActionClipElbow.TrySide(Elbow, Hand, pivot, reach, out Vector3 side);
                    key.Point = side;
                    break;
                default:
                    key.Rotations = new Quaternion[track.Bones.Count];
                    for (int i = 0; i < key.Rotations.Length; i++)
                    {
                        int bone = track.Bones[i];
                        key.Rotations[i] = bone < Rotations.Length ? Rotations[bone] : Quaternion.identity;
                    }

                    break;
            }

            return key;
        }
    }

    /// <summary>
    /// One arm's keys for one <see cref="ActionClipChannel"/>, in time order, a key at least: PATH's and ELBOW's keys hold a point,
    /// the turn tracks' keys their bones' turns. Edit the keys through <see cref="ActionClip"/>, which keeps the order, the ids and
    /// the version.
    /// </summary>
    [Serializable]
    public sealed class ActionClipTrack
    {
        [SerializeField] private ActionClipChannel _channel;
        [SerializeField] private int[] _bones = Array.Empty<int>();
        [SerializeField] private List<ActionClipKey> _keys = new();

        public ActionClipTrack(ActionClipChannel channel, int[] bones, IEnumerable<ActionClipKey> keys)
        {
            _channel = channel;
            _bones = bones ?? Array.Empty<int>();
            _keys = new List<ActionClipKey>(keys ?? Array.Empty<ActionClipKey>());
        }

        public ActionClipChannel Channel => _channel;

        /// <summary>A turn track's bones, as indices into its arm's <see cref="ActionClipArm.BoneNames"/>; empty on PATH and ELBOW.</summary>
        public IReadOnlyList<int> Bones => _bones;

        /// <summary>The track's keys hold a point (PATH, ELBOW), not turns.</summary>
        public bool HoldsPoint => _channel is ActionClipChannel.Path or ActionClipChannel.Elbow;

        public List<ActionClipKey> Keys => _keys;

        /// <summary>The place in a key's <see cref="ActionClipKey.Rotations"/> of the arm's bone <paramref name="armBone"/>, or -1.</summary>
        public int IndexOfBone(int armBone) => Array.IndexOf(_bones, armBone);

        /// <summary>Turns one more of the arm's bones, at <paramref name="rotation"/> on every key.</summary>
        internal void AddBone(int armBone, Quaternion rotation)
        {
            Array.Resize(ref _bones, _bones.Length + 1);
            _bones[_bones.Length - 1] = armBone;
            foreach (ActionClipKey key in _keys)
            {
                Array.Resize(ref key.Rotations, _bones.Length);
                key.Rotations[_bones.Length - 1] = rotation;
            }
        }

        /// <summary>The index of the key with id <paramref name="id"/>, or -1.</summary>
        public int IndexOfKey(int id)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                if (_keys[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The key at <paramref name="time"/> (within <paramref name="tolerance"/>), or -1.</summary>
        public int KeyAt(float time, float tolerance)
        {
            for (int i = 0; i < _keys.Count; i++)
            {
                if (Mathf.Abs(_keys[i].Time - time) < tolerance)
                {
                    return i;
                }
            }

            return -1;
        }

        public ActionClipTrack Clone()
        {
            List<ActionClipKey> keys = new(_keys.Count);
            foreach (ActionClipKey key in _keys)
            {
                keys.Add(key.Clone());
            }

            return new ActionClipTrack(_channel, (int[])_bones.Clone(), keys);
        }

        /// <summary>
        /// The track a bone's turn is keyed on, by its name: the spine and chest TORSO, the neck and head HEAD, a shoulder
        /// SHOULDER, a finger joint FINGERS, and the hand and the arm's helper bones (the forearm's twist) HAND.
        /// </summary>
        public static ActionClipChannel ChannelOf(string boneName)
        {
            return boneName switch
            {
                HumanoidBoneNames.Spine or HumanoidBoneNames.Chest => ActionClipChannel.Torso,
                HumanoidBoneNames.Neck or HumanoidBoneNames.Head => ActionClipChannel.Head,
                HumanoidBoneNames.ShoulderLeft or HumanoidBoneNames.ShoulderRight => ActionClipChannel.Shoulder,
                _ when HumanoidBoneNames.IsFingerJoint(boneName) => ActionClipChannel.Fingers,
                _ => ActionClipChannel.Hand,
            };
        }
    }
}
