using SS3D.Systems.Shuttles;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Writes an <see cref="ActionPlayer"/>'s actions to the bones: an upper-body action over the stance, a whole-body action or a held
    /// loop over everything. Keeps the poses they blend in from: what the upper body was last given, and the whole body as shown.
    /// </summary>
    internal sealed class ActionPoseWriter
    {
        // The upper body: what the playing action blends in from, and what it was given this frame.
        private Quaternion[] _snapshot;
        private Quaternion[] _output;
        // The arms as the body showed them, the hold on the item too, before a still take (a drink's) began: it starts from
        // there and returns there. From the bare stance, the hold letting go would drag the hand down through it.
        private Quaternion[] _shown;
        private bool _fromShown;
        // How far the torso is turned over for a left hand's still take: over the blend in, and kept into one that follows.
        private float _torsoMirrored;
        // The last frame's final pose, which a whole-body action blends in from.
        private Quaternion[] _wholeSnapshot;
        // World space: a body that turns to its target as the action starts (the facing hold snaps the root) turns over
        // the blend rather than in one frame.
        private Vector3 _wholeSnapshotHipsPosition;
        private Quaternion _wholeSnapshotHipsRotation = Quaternion.identity;

        /// <summary>The spine's and chest's local turns the upper-body action wrote this frame.</summary>
        public Quaternion SpineLocal { get; private set; } = Quaternion.identity;

        public Quaternion ChestLocal { get; private set; } = Quaternion.identity;

        /// <summary>Makes room for the body's bones; the upper body's last pose is what its bones hold.</summary>
        public void Ensure(ProceduralFrame frame)
        {
            frame.Bones.Ensure(frame.Rig);
            if (_snapshot != null)
            {
                return;
            }

            Transform[] upper = frame.Bones.Upper;
            _snapshot = new Quaternion[upper.Length];
            _output = new Quaternion[upper.Length];
            _shown = new Quaternion[upper.Length];
            for (int b = 0; b < upper.Length; b++)
            {
                _output[b] = upper[b].localRotation;
            }

            _wholeSnapshot = new Quaternion[frame.Bones.Whole.Length];
        }

        /// <summary>
        /// <paramref name="action"/> starts, over a body of which actions held <paramref name="ownership"/>: keeps the pose it blends
        /// in from.
        /// </summary>
        public void Start(ProceduralFrame frame, PreparedAction action, float ownership)
        {
            BodyBones bones = frame.Bones;
            if (action.WholeBody)
            {
                // A whole-body action blends in from the whole pose the body last showed.
                System.Array.Copy(bones.FinalPose, _wholeSnapshot, bones.FinalPose.Length);
                _wholeSnapshotHipsPosition = bones.FinalHipsWorldPosition;
                _wholeSnapshotHipsRotation = bones.FinalHipsWorldRotation;
            }
            else
            {
                System.Array.Copy(_output, _snapshot, _output.Length);
            }

            // Starting over another action's arms keeps what that one started from, if it was a still take too.
            bool still = !action.WholeBody && action.Source.BoneNames.Count == 0 && bones.HasFinalPose;
            if (still && ownership <= 0f)
            {
                KeepShown(frame);
                _fromShown = true;
            }
            else
            {
                _fromShown &= still;
            }
        }

        /// <summary>The moving grid under the body took the pose a whole-body action blends in from along.</summary>
        public void Carry(in GridShift shift)
        {
            _wholeSnapshotHipsPosition = shift.Point(_wholeSnapshotHipsPosition);
            _wholeSnapshotHipsRotation = shift.Rotation(_wholeSnapshotHipsRotation);
        }

        /// <summary>No upper-body action plays: the next one blends in from the stance.</summary>
        public void KeepStance(ProceduralFrame frame)
        {
            Transform[] upper = frame.Bones.Upper;
            for (int b = 0; b < upper.Length; b++)
            {
                _output[b] = upper[b].localRotation;
            }

            _torsoMirrored = 0f;
        }

        /// <summary>
        /// Writes <paramref name="action"/> over the stance on the upper body, blending in from the snapshot and out to the stance, with
        /// the arms of its <paramref name="clip"/> (or null) over the take's. Keeps what it wrote, the snapshot for the next action.
        /// </summary>
        public void WriteUpper(ProceduralFrame frame, PreparedAction action, PreparedClip clip, ActionPlayback playback, float poseTime,
            HumanoidKeyPose standing)
        {
            Transform[] upper = frame.Bones.Upper;
            clip?.KeepStance();
            Quaternion[] pose = action.Scratch;
            action.Curve.Evaluate(poseTime, pose, out _, out _);
            int[] channels = playback.ArmOnly ? action.ArmChannels : action.Channels;
            for (int b = 0; b < upper.Length; b++)
            {
                Transform bone = upper[b];
                Quaternion stance = bone.localRotation;
                Quaternion rotation = channels[b] >= 0 ? pose[channels[b]] : stance;
                if (playback.SnapshotWeight > 0f)
                {
                    rotation = Quaternion.Slerp(rotation, _snapshot[b], playback.SnapshotWeight);
                }

                float reach = playback.Weight * playback.Amplitude;
                if (reach < 1f)
                {
                    rotation = Quaternion.Slerp(stance, rotation, reach);
                }

                bone.localRotation = rotation;
                _output[b] = rotation;
            }

            if (clip != null)
            {
                // A still take (a drink's) leaves the forearms to the stance, which walks and is not its own mirror.
                if (action.Source.BoneNames.Count == 0)
                {
                    clip.SetForearms(frame.Rig, standing);
                }

                BlendClip(frame, clip, playback, poseTime);

                // The body stands turned a few degrees and a mirrored clip does not turn that over, so a left hand's drink
                // ended beside the mouth: the torso under it goes to the mirror of the right hand's.
                bool mirrors = action.Source.BoneNames.Count == 0 && action.Mirrored;
                _torsoMirrored = mirrors ? Mathf.Max(playback.Weight * (1f - playback.SnapshotWeight), Mathf.Min(_torsoMirrored, playback.Weight)) : 0f;
                if (mirrors)
                {
                    MirrorTorso(frame.Rig, clip, _torsoMirrored);
                }
            }

            SpineLocal = frame.Rig.Spine.localRotation;
            ChestLocal = frame.Rig.Chest.localRotation;
        }

        /// <summary>
        /// Writes a whole-body action or loop at <paramref name="time"/> over everything the body did this frame, by
        /// <paramref name="weight"/>: every bone below the hips by its local rotation and the hips by their root-space pose, with the
        /// arms of its <paramref name="clip"/> (or null) over the take's.
        /// </summary>
        public void WriteWhole(ProceduralFrame frame, PreparedAction action, PreparedClip clip, float time, float snapshotWeight, float weight)
        {
            action.Curve.Evaluate(time, action.Scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
            hipsPosition *= frame.Rig.BodyScale;
            float floor = frame.Blends.FloorY - frame.Root.position.y;
            clip?.KeepStance();
            BlendWholeBody(frame, action, hipsPosition + (Vector3.up * floor), hipsRotation, snapshotWeight, weight);
            if (clip != null)
            {
                BlendWholeClip(frame, clip, time, snapshotWeight, weight);
            }
        }

        // The posture goes over the spine and chest after the action, so what they showed already has it.
        private static bool IsArm(ProceduralRig rig, Transform bone) => bone != rig.Spine && bone != rig.Chest;

        private void KeepShown(ProceduralFrame frame)
        {
            Transform[] upper = frame.Bones.Upper;
            for (int b = 0; b < upper.Length; b++)
            {
                int whole = System.Array.IndexOf(frame.Bones.Whole, upper[b]);
                if (whole >= 0 && IsArm(frame.Rig, upper[b]))
                {
                    _snapshot[b] = frame.Bones.FinalPose[whole];
                }

                _shown[b] = _snapshot[b];
            }
        }

        /// <summary>
        /// The chest reflected in the root's frame (the spine under it stays), the neck and head on their parents. A spine
        /// <paramref name="clip"/> turns itself (a hug's lean) is mirrored already.
        /// </summary>
        private static void MirrorTorso(ProceduralRig rig, PreparedClip clip, float weight)
        {
            Transform chest = rig.Chest;
            Transform spine = rig.Spine;
            Quaternion toRoot = Quaternion.Inverse(rig.Root.rotation);
            Quaternion under = clip.Turns(spine) ? spine.parent.rotation * rig.MirrorLocalRotation(spine, spine.localRotation) : chest.parent.rotation;
            Quaternion right = toRoot * under * rig.MirrorLocalRotation(chest, chest.localRotation);
            Quaternion mirrored = rig.Root.rotation * rig.MirrorRootRotation(chest, right);
            chest.rotation = Quaternion.Slerp(chest.rotation, mirrored, weight);
            rig.Neck.localRotation = Quaternion.Slerp(rig.Neck.localRotation, rig.MirrorLocalRotation(rig.Neck, rig.Neck.localRotation), weight);
            rig.Head.localRotation = Quaternion.Slerp(rig.Head.localRotation, rig.MirrorLocalRotation(rig.Head, rig.Head.localRotation), weight);
        }

        /// <summary>
        /// Writes the clip's arms over the take's (the chest where the take or the stance put it), blended in from the snapshot and
        /// out to the stance as the take's bones are.
        /// </summary>
        private void BlendClip(ProceduralFrame frame, PreparedClip clip, ActionPlayback playback, float poseTime)
        {
            clip.Pose(frame.Rig, poseTime);
            foreach (PreparedClip.Arm arm in clip.Arms)
            {
                for (int i = 0; i < arm.Moved.Length; i++)
                {
                    Transform bone = arm.Moved[i];
                    int b = arm.UpperIndex[i];
                    Quaternion rotation = bone.localRotation;
                    if (playback.SnapshotWeight > 0f && b >= 0)
                    {
                        rotation = Quaternion.Slerp(rotation, _snapshot[b], playback.SnapshotWeight);
                    }

                    float reach = playback.Weight * playback.Amplitude;
                    if (reach < 1f)
                    {
                        Quaternion back = _fromShown && b >= 0 && IsArm(frame.Rig, bone) ? _shown[b] : arm.Stance[i];
                        rotation = Quaternion.Slerp(back, rotation, reach);
                    }

                    bone.localRotation = rotation;
                    if (b >= 0)
                    {
                        _output[b] = rotation;
                    }
                }
            }
        }

        /// <summary>An edited clip's arms over a whole-body pose, by the same shares as the pose: from the snapshot, at its weight.</summary>
        private void BlendWholeClip(ProceduralFrame frame, PreparedClip clip, float time, float snapshotWeight, float weight)
        {
            clip.Pose(frame.Rig, time);
            Transform[] whole = frame.Bones.Whole;
            foreach (PreparedClip.Arm arm in clip.Arms)
            {
                for (int i = 0; i < arm.Moved.Length; i++)
                {
                    Transform bone = arm.Moved[i];
                    Quaternion rotation = bone.localRotation;
                    int b = snapshotWeight > 0f ? System.Array.IndexOf(whole, bone) : -1;
                    if (b >= 0)
                    {
                        rotation = Quaternion.Slerp(rotation, _wholeSnapshot[b], snapshotWeight);
                    }

                    if (weight < 1f)
                    {
                        rotation = Quaternion.Slerp(arm.Stance[i], rotation, weight);
                    }

                    bone.localRotation = rotation;
                }
            }
        }

        /// <summary>One whole-body pose (in the action's scratch, its hips in root space) over the body's, with the snapshot's share.</summary>
        private void BlendWholeBody(ProceduralFrame frame, PreparedAction action, Vector3 hipsPosition, Quaternion hipsRotation,
            float snapshotWeight, float weight)
        {
            ProceduralRig rig = frame.Rig;
            Transform[] whole = frame.Bones.Whole;
            Quaternion[] pose = action.Scratch;
            int[] channels = action.WholeChannels;
            for (int b = 0; b < whole.Length; b++)
            {
                Transform bone = whole[b];
                Quaternion current = bone.localRotation;
                Quaternion rotation = channels[b] >= 0 ? pose[channels[b]] : current;
                if (snapshotWeight > 0f)
                {
                    rotation = Quaternion.Slerp(rotation, _wholeSnapshot[b], snapshotWeight);
                }

                bone.localRotation = weight < 1f ? Quaternion.Slerp(current, rotation, weight) : rotation;
            }

            if (snapshotWeight > 0f)
            {
                hipsPosition = Vector3.Lerp(hipsPosition, rig.ToRootSpace(_wholeSnapshotHipsPosition), snapshotWeight);
                hipsRotation = Quaternion.Slerp(hipsRotation, rig.ToRootSpace(_wholeSnapshotHipsRotation), snapshotWeight);
            }

            if (weight < 1f)
            {
                hipsPosition = Vector3.Lerp(rig.ToRootSpace(rig.Hips.position), hipsPosition, weight);
                hipsRotation = Quaternion.Slerp(rig.ToRootSpace(rig.Hips.rotation), hipsRotation, weight);
            }

            Transform root = frame.Root;
            rig.Hips.SetPositionAndRotation(root.position + (root.rotation * hipsPosition), root.rotation * hipsRotation);
        }
    }
}
