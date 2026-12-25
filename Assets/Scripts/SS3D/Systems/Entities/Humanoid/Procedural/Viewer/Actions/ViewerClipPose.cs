using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The edited arm's pose at one moment, as the clip editor reads and writes it (Unity's record mode). A value is read off its
    /// track's key at that moment, or off the clip's curve between keys; a value written keys its track there first when it has no
    /// key, so an edit between keys adds a key on the edited track and leaves the others alone.
    /// </summary>
    internal sealed class ViewerClipPose
    {
        private readonly ActionClip _clip;
        private readonly float _tolerance;
        // The pose on the clip's curves at the moment, made when the pose was: the value of a track with no key there.
        private readonly Vector3 _hand;
        private readonly Vector3 _side;
        private Quaternion[] _rotations;

        internal ViewerClipPose(ActionClip clip, int armIndex, PreparedClip sampled, float time, float tolerance)
        {
            _clip = clip;
            _tolerance = tolerance;
            Arm = clip.Arms[armIndex];
            Time = time;
            Version = clip.Version;
            sampled.Sample(armIndex, time, out _hand, out Vector3 elbow);
            ActionClipElbow.TrySide(elbow, _hand, Arm.Pivot, Arm.Reach, out _side);
            _rotations = (Quaternion[])sampled.Arms[armIndex].Scratch.Clone();
        }

        internal ActionClipArm Arm { get; }

        internal float Time { get; }

        /// <summary>The clip's version the pose was read at: a later edit (by the pose or not) wants a new pose read.</summary>
        internal int Version { get; }

        /// <summary>The wrist (PATH), in the anchor's frame at rest size; set keys PATH here.</summary>
        internal Vector3 Hand
        {
            get => Key(ActionClipChannel.Path, out ActionClipKey key) ? key.Point : _hand;
            set => SetPoint(ActionClipChannel.Path, value);
        }

        /// <summary>
        /// A point the elbow bends toward, off the line to <see cref="Hand"/>; set keys ELBOW here with the side the point is on
        /// (set <see cref="Hand"/> first when both change).
        /// </summary>
        internal Vector3 Elbow
        {
            get => ActionClipElbow.Aim(Key(ActionClipChannel.Elbow, out ActionClipKey key) ? key.Point : _side, Hand, Arm.Pivot, Arm.Reach);
            set
            {
                // A point on the line says no side: the elbow keeps the one it has.
                if (ActionClipElbow.TrySide(value, Hand, Arm.Pivot, Arm.Reach, out Vector3 side))
                {
                    SetPoint(ActionClipChannel.Elbow, side);
                }
            }
        }

        /// <summary>The track's key at the moment, or null.</summary>
        internal ActionClipKey KeyOf(ActionClipTrack track)
        {
            int index = track != null ? track.KeyAt(Time, _tolerance) : -1;
            return index >= 0 ? track.Keys[index] : null;
        }

        /// <summary>The track's key at the moment, made from the pose there when it has none: one more key, on that track only.</summary>
        internal ActionClipKey KeyFor(ActionClipTrack track)
        {
            ActionClipKey key = KeyOf(track);
            if (key != null)
            {
                return key;
            }

            key = ToPose().KeyFor(track, Arm.Pivot, Arm.Reach);
            _clip.InsertKey(track, key);
            return key;
        }

        /// <summary>
        /// Adds <paramref name="bone"/> to the clip when the arm does not turn it yet, as it shows now, so it can be turned. Call before
        /// changing the bone's transform.
        /// </summary>
        internal void Hold(Transform bone) => Hold(bone, bone.localRotation);

        /// <summary>The same, keyed at <paramref name="shows"/> (<see cref="ProceduralHumanoidAnimator.KeyedRotation"/>).</summary>
        internal void Hold(Transform bone, Quaternion shows)
        {
            if (Arm.IndexOf(bone.name) >= 0)
            {
                return;
            }

            Arm.AddBone(bone.name, shows, _clip.Length);
            _clip.EnsureKeyIds();
            _clip.Touch();
            Array.Resize(ref _rotations, Arm.BoneNames.Count);
            _rotations[_rotations.Length - 1] = shows;
        }

        /// <summary>The local turn of the arm's bone named <paramref name="boneName"/>; false when the arm does not turn it.</summary>
        internal bool TryGetRotation(string boneName, out Quaternion rotation)
        {
            int bone = Arm.IndexOf(boneName);
            int index = -1;
            ActionClipTrack track = bone >= 0 ? Arm.TrackOfBone(bone, out index) : null;
            if (track == null)
            {
                rotation = Quaternion.identity;
                return false;
            }

            ActionClipKey key = KeyOf(track);
            rotation = key != null && index < key.Rotations.Length ? key.Rotations[index] : _rotations[bone];
            return true;
        }

        /// <summary>Turns the arm's bone named <paramref name="boneName"/>, keying its track here.</summary>
        internal void SetRotation(string boneName, Quaternion rotation)
        {
            int bone = Arm.IndexOf(boneName);
            int index = -1;
            ActionClipTrack track = bone >= 0 ? Arm.TrackOfBone(bone, out index) : null;
            if (track == null)
            {
                return;
            }

            ActionClipKey key = KeyFor(track);
            if (index < key.Rotations.Length)
            {
                key.Rotations[index] = rotation;
                _clip.Touch();
            }
        }

        /// <summary>The whole arm here, every track's value (a key's where it has one), at the moment, its ease the picked track's.</summary>
        internal ActionClipPose ToPose(ActionClipEase ease = ActionClipEase.Smooth)
        {
            ActionClipPose pose = new() { Time = Time, Hand = Hand, Elbow = Elbow, Rotations = (Quaternion[])_rotations.Clone(), Ease = ease };
            foreach (ActionClipTrack track in Arm.Tracks)
            {
                ActionClipKey key = KeyOf(track);
                for (int i = 0; key != null && !track.HoldsPoint && i < track.Bones.Count && i < key.Rotations.Length; i++)
                {
                    pose.Rotations[track.Bones[i]] = key.Rotations[i];
                }
            }

            return pose;
        }

        /// <summary>
        /// <paramref name="pose"/>'s values onto the tracks keyed here, or onto every track when none is (each key keeps its ease):
        /// a paste or a reset. With <paramref name="whole"/>, onto every one of the arm's tracks (not the torso's or the head's).
        /// </summary>
        internal void Write(ActionClipPose pose, bool whole = false)
        {
            bool any = false;
            foreach (ActionClipTrack track in Arm.Tracks)
            {
                any |= KeyOf(track) != null;
            }

            foreach (ActionClipTrack track in Arm.Tracks)
            {
                if (whole ? track.Channel is ActionClipChannel.Torso or ActionClipChannel.Head : any && KeyOf(track) == null)
                {
                    continue;
                }

                ActionClipKey key = KeyFor(track);
                ActionClipKey value = pose.KeyFor(track, Arm.Pivot, Arm.Reach);
                key.Point = value.Point;
                key.Rotations = value.Rotations;
            }

            _clip.Touch();
        }

        private bool Key(ActionClipChannel channel, out ActionClipKey key)
        {
            key = KeyOf(Arm.Track(channel));
            return key != null;
        }

        private void SetPoint(ActionClipChannel channel, Vector3 point)
        {
            ActionClipTrack track = Arm.Track(channel);
            if (track != null)
            {
                KeyFor(track).Point = point;
                _clip.Touch();
            }
        }
    }
}
