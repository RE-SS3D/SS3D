using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// One arm of an <see cref="ActionClip"/>, right-handed unless <see cref="Left"/>, played mirrored for the other hand. Its keys
    /// are on tracks (<see cref="ActionClipTrack"/>): where the wrist is, in the frame of the bone the arm hangs from (the chest),
    /// the side of the arm the elbow bends to (<see cref="ActionClipElbow"/>), and the local turns of every other bone it holds (the shoulder, the hand, the fingers
    /// and the arm's helper bones, and on the acting arm the spine and chest). The upper arm and forearm are solved onto the wrist
    /// (<see cref="TwoBoneChain"/>). Between keys the wrist swings about <see cref="Pivot"/> (the shoulder joint)
    /// rather than cutting straight across, so an arm's arc needs few keys (<see cref="ActionClipArc"/>).
    /// </summary>
    [Serializable]
    public sealed class ActionClipArm : ISerializationCallbackReceiver
    {
        /// <summary>How many kinds of track there are (<see cref="ActionClipChannel"/>).</summary>
        internal static readonly int ChannelCount = Enum.GetValues(typeof(ActionClipChannel)).Length;

        [SerializeField] private bool _left;
        [SerializeField] private string[] _boneNames = Array.Empty<string>();
        [SerializeField] private List<ActionClipTrack> _tracks = new();
        // Clips saved before tracks kept whole-arm keys here: read into tracks when loaded, then left empty.
        [SerializeField] private List<ActionClipPose> _keys = new();
        [SerializeField] private Vector3 _pivot;
        [SerializeField] private Vector3 _reach = Vector3.forward;
        // ELBOW's keys hold the side it bends to; not set on an arm saved with them as points to bend toward.
        [SerializeField] private bool _elbowSides;

        public ActionClipArm(bool left, string[] boneNames, IEnumerable<ActionClipTrack> tracks, Vector3 pivot, Vector3 reach)
        {
            _left = left;
            _boneNames = boneNames ?? Array.Empty<string>();
            _tracks = new List<ActionClipTrack>(tracks ?? Array.Empty<ActionClipTrack>());
            _pivot = pivot;
            _reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
            _elbowSides = true;
        }

        public bool Left => _left;

        /// <summary>The shoulder joint, in the anchor's frame at rest size: the wrist and elbow swing about it between keys.</summary>
        public Vector3 Pivot => _pivot;

        /// <summary>The arm's usual way out from <see cref="Pivot"/> (a unit vector, the anchor's frame): the swing's reference.</summary>
        public Vector3 Reach => _reach;

        /// <summary>The bones the turn tracks turn: the arm's from the shoulder down but the upper arm and forearm, and the acting arm's spine, chest, neck and head.</summary>
        public IReadOnlyList<string> BoneNames => _boneNames;

        /// <summary>PATH and ELBOW, then a turn track per kind of bone the arm holds.</summary>
        public IReadOnlyList<ActionClipTrack> Tracks => _tracks;

        /// <summary>
        /// Every track has a key and its keys' times rise: the arm can play. (A curve through times that don't rise can't be
        /// built.)
        /// </summary>
        public bool Playable
        {
            get
            {
                if (Track(ActionClipChannel.Path) == null || Track(ActionClipChannel.Elbow) == null)
                {
                    return false;
                }

                foreach (ActionClipTrack track in _tracks)
                {
                    if (track.Keys.Count == 0)
                    {
                        return false;
                    }

                    for (int k = 1; k < track.Keys.Count; k++)
                    {
                        if (!(track.Keys[k].Time > track.Keys[k - 1].Time))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }
        }

        /// <summary>
        /// An arm keyed on every track at each of <paramref name="poses"/>' moments, with that pose's ease: it plays as one curve
        /// through the poses would (each bone has its own curve either way).
        /// </summary>
        public static ActionClipArm FromPoses(bool left, string[] boneNames, IEnumerable<ActionClipPose> poses, Vector3 pivot, Vector3 reach)
        {
            ActionClipArm arm = new(left, boneNames, null, pivot, reach);
            arm._tracks = TracksFrom(boneNames, poses, arm._pivot, arm._reach);
            return arm;
        }

        /// <summary>The track for <paramref name="channel"/>, or null when the arm has none (TORSO on the other hand's arm).</summary>
        public ActionClipTrack Track(ActionClipChannel channel)
        {
            foreach (ActionClipTrack track in _tracks)
            {
                if (track.Channel == channel)
                {
                    return track;
                }
            }

            return null;
        }

        /// <summary>
        /// Adds a bone the arm does not turn yet, at <paramref name="rotation"/> on each of its track's keys (a new track: keys at the
        /// start and at <paramref name="length"/>). The clip's keys need ids and a new version after it.
        /// </summary>
        internal void AddBone(string boneName, Quaternion rotation, float length)
        {
            int bone = _boneNames.Length;
            Array.Resize(ref _boneNames, bone + 1);
            _boneNames[bone] = boneName;
            ActionClipChannel channel = ActionClipTrack.ChannelOf(boneName);
            ActionClipTrack track = Track(channel);
            if (track == null)
            {
                track = new ActionClipTrack(channel, Array.Empty<int>(),
                    new[] { new ActionClipKey { Time = 0f }, new ActionClipKey { Time = length } });
                _tracks.Add(track);
            }

            track.AddBone(bone, rotation);
        }

        /// <summary>The index of <paramref name="boneName"/> in <see cref="BoneNames"/>, or -1.</summary>
        public int IndexOf(string boneName) => Array.IndexOf(_boneNames, boneName);

        /// <summary>The track that turns the arm's bone <paramref name="armBone"/>, and the bone's place in its keys; null when none does.</summary>
        public ActionClipTrack TrackOfBone(int armBone, out int index)
        {
            foreach (ActionClipTrack track in _tracks)
            {
                index = track.IndexOfBone(armBone);
                if (index >= 0)
                {
                    return track;
                }
            }

            index = -1;
            return null;
        }

        /// <summary>The key with id <paramref name="id"/> and its track, or null.</summary>
        public ActionClipKey FindKey(int id, out ActionClipTrack track)
        {
            foreach (ActionClipTrack candidate in _tracks)
            {
                int index = candidate.IndexOfKey(id);
                if (index >= 0)
                {
                    track = candidate;
                    return candidate.Keys[index];
                }
            }

            track = null;
            return null;
        }

        /// <summary>The moments any track has a key, in order, those within <paramref name="tolerance"/> of each other as one.</summary>
        public List<float> KeyTimes(float tolerance)
        {
            List<float> times = new();
            foreach (ActionClipTrack track in _tracks)
            {
                foreach (ActionClipKey key in track.Keys)
                {
                    times.Add(key.Time);
                }
            }

            times.Sort();
            List<float> merged = new(times.Count);
            foreach (float time in times)
            {
                if (merged.Count == 0 || time - merged[merged.Count - 1] >= tolerance)
                {
                    merged.Add(time);
                }
            }

            return merged;
        }

        public ActionClipArm Clone()
        {
            List<ActionClipTrack> tracks = new(_tracks.Count);
            foreach (ActionClipTrack track in _tracks)
            {
                tracks.Add(track.Clone());
            }

            return new ActionClipArm(_left, (string[])_boneNames.Clone(), tracks, _pivot, _reach);
        }

        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
        }

        /// <summary>
        /// A clip saved before tracks: its whole-arm keys become a key on every track at each of their moments. One saved with
        /// the elbow's keys as points: each becomes the side it bent to.
        /// </summary>
        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (_keys != null && _keys.Count > 0)
            {
                if (_tracks == null || _tracks.Count == 0)
                {
                    _tracks = TracksFrom(_boneNames ?? Array.Empty<string>(), _keys, _pivot, _reach);
                    _elbowSides = true;
                }

                _keys.Clear();
            }

            if (!_elbowSides)
            {
                ReadElbowSides();
            }
        }

        private void ReadElbowSides()
        {
            _elbowSides = true;
            ActionClipTrack path = Track(ActionClipChannel.Path);
            ActionClipTrack elbow = Track(ActionClipChannel.Elbow);
            if (path == null || path.Keys.Count == 0 || elbow == null)
            {
                return;
            }

            Vector3 before = Vector3.zero;
            foreach (ActionClipKey key in elbow.Keys)
            {
                // The side as the wrist was then; a key on the line keeps the one before it.
                Vector3 wrist = PreparedClip.PointAt(path, _pivot, _reach, key.Time);
                bool shown = ActionClipElbow.TrySide(key.Point, wrist, _pivot, _reach, out Vector3 side);
                key.Point = shown || before == Vector3.zero ? side : before;
                before = key.Point;
            }
        }

        private static List<ActionClipTrack> TracksFrom(string[] boneNames, IEnumerable<ActionClipPose> poses, Vector3 pivot, Vector3 reach)
        {
            List<int>[] bones = new List<int>[ChannelCount];
            for (int c = 0; c < ChannelCount; c++)
            {
                bones[c] = new List<int>();
            }

            for (int b = 0; b < boneNames.Length; b++)
            {
                bones[(int)ActionClipTrack.ChannelOf(boneNames[b])].Add(b);
            }

            List<ActionClipTrack> tracks = new();
            for (int c = 0; c < ChannelCount; c++)
            {
                ActionClipChannel channel = (ActionClipChannel)c;
                bool point = channel is ActionClipChannel.Path or ActionClipChannel.Elbow;
                if (point || bones[c].Count > 0)
                {
                    tracks.Add(new ActionClipTrack(channel, bones[c].ToArray(), null));
                }
            }

            foreach (ActionClipPose pose in poses)
            {
                foreach (ActionClipTrack track in tracks)
                {
                    track.Keys.Add(pose.KeyFor(track, pivot, reach));
                }
            }

            return tracks;
        }
    }
}
