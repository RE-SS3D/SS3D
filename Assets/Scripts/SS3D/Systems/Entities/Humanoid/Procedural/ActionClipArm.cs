using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// One arm of an <see cref="ActionClip"/>, right-handed unless <see cref="Left"/>, played mirrored for the other hand. Its keys
    /// are on tracks (<see cref="ActionClipTrack"/>): where the wrist is and which way the elbow points, both in the frame of the
    /// bone the arm hangs from (the chest), and the local turns of every other bone it holds (the shoulder, the hand, the fingers
    /// and the arm's helper bones, and on the acting arm the spine and chest). The upper arm and forearm are solved onto the wrist
    /// (<see cref="TwoBoneChain"/>). Between keys the wrist and the elbow swing about <see cref="Pivot"/> (the shoulder joint)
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

        public ActionClipArm(bool left, string[] boneNames, IEnumerable<ActionClipTrack> tracks, Vector3 pivot, Vector3 reach)
        {
            _left = left;
            _boneNames = boneNames ?? Array.Empty<string>();
            _tracks = new List<ActionClipTrack>(tracks ?? Array.Empty<ActionClipTrack>());
            _pivot = pivot;
            _reach = reach.sqrMagnitude > 1e-8f ? reach.normalized : Vector3.forward;
        }

        public bool Left => _left;

        /// <summary>The shoulder joint, in the anchor's frame at rest size: the wrist and elbow swing about it between keys.</summary>
        public Vector3 Pivot => _pivot;

        /// <summary>The arm's usual way out from <see cref="Pivot"/> (a unit vector, the anchor's frame): the swing's reference.</summary>
        public Vector3 Reach => _reach;

        /// <summary>The bones the turn tracks turn: the arm's from the shoulder down but the upper arm and forearm, and the acting arm's spine and chest.</summary>
        public IReadOnlyList<string> BoneNames => _boneNames;

        /// <summary>PATH and ELBOW, then a turn track per kind of bone the arm holds.</summary>
        public IReadOnlyList<ActionClipTrack> Tracks => _tracks;

        /// <summary>Every track has a key: the arm can play.</summary>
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
            return new ActionClipArm(left, boneNames, TracksFrom(boneNames, poses), pivot, reach);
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

        /// <summary>A clip saved before tracks: its whole-arm keys become a key on every track at each of their moments.</summary>
        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (_keys == null || _keys.Count == 0)
            {
                return;
            }

            if (_tracks == null || _tracks.Count == 0)
            {
                _tracks = TracksFrom(_boneNames ?? Array.Empty<string>(), _keys);
            }

            _keys.Clear();
        }

        private static List<ActionClipTrack> TracksFrom(string[] boneNames, IEnumerable<ActionClipPose> poses)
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
                    track.Keys.Add(pose.KeyFor(track));
                }
            }

            return tracks;
        }
    }
}
