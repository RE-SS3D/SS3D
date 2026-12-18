using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The actions one body has made ready to play (actions, held loops and floor poses alike): each made once and kept.
    /// </summary>
    internal sealed class PreparedActions
    {
        private readonly Dictionary<(HumanoidAction, bool), PreparedAction> _preparedActions = new();
        private readonly Dictionary<(ActionClip, bool), PreparedClip> _preparedClips = new();

        /// <summary>Forgets them all (after the library's actions were captured or replaced).</summary>
        public void Clear()
        {
            _preparedActions.Clear();
            _preparedClips.Clear();
        }

        /// <summary>A clip (mirrored for the left hand) ready on this body, made again after it was edited; null when it cannot play.</summary>
        public PreparedClip PrepareClip(ProceduralFrame frame, ActionClip clip, bool mirrored)
        {
            if (clip == null)
            {
                return null;
            }

            if (_preparedClips.TryGetValue((clip, mirrored), out PreparedClip prepared) && prepared != null && prepared.Version == clip.Version)
            {
                return prepared;
            }

            frame.Bones.Ensure(frame.Rig);
            prepared = PreparedClip.Prepare(frame.Rig, frame.Bones.Upper, clip, mirrored);
            _preparedClips[(clip, mirrored)] = prepared;
            return prepared;
        }

        /// <summary>An action's curve (mirrored for the left hand) and where each of its bones is on the body, made once and kept.</summary>
        public PreparedAction Prepare(ProceduralFrame frame, HumanoidAction source, bool mirrored)
        {
            if (_preparedActions.TryGetValue((source, mirrored), out PreparedAction prepared))
            {
                return prepared;
            }

            frame.Bones.Ensure(frame.Rig);
            IReadOnlyList<HumanoidKeyPose> poses = source.KeyPoses;
            // A take that moves nothing (a drink's) stays that: mirroring goes through the rig, which would fill it with every
            // bone's bind pose.
            if (mirrored && source.BoneNames.Count > 0)
            {
                // Writes the rig; this frame's pose is applied afterwards.
                HumanoidKeyPose[] flipped = new HumanoidKeyPose[poses.Count];
                for (int i = 0; i < flipped.Length; i++)
                {
                    flipped[i] = frame.Rig.Mirror(poses[i], poses[i].Name + " (left hand)");
                }

                poses = flipped;
            }

            ActionCurve curve = new(source.KeyTimes(), poses, source.Part == ActionBodyPart.Loop);
            Dictionary<string, int> channelOf = new();
            for (int c = 0; c < curve.BoneCount; c++)
            {
                channelOf.TryAdd(curve.BoneNames[c], c);
            }

            // The action's timing mark: a swing's strike, a throw's release, an interaction's contact.
            bool hasMark = source.TryGetMark(HumanoidAction.StrikeMark, out float mark)
                || source.TryGetMark(HumanoidAction.ReleaseMark, out mark)
                || source.TryGetMark(HumanoidAction.ContactMark, out mark);
            int[] channels = Channels(frame.Bones.Upper, channelOf);
            TwoBoneChain arm = mirrored ? frame.Rig.ArmLeft : frame.Rig.ArmRight;
            Transform shoulder = mirrored ? frame.Rig.ShoulderLeft : frame.Rig.ShoulderRight;
            prepared = new PreparedAction
            {
                Source = source,
                Curve = curve,
                Channels = channels,
                ArmChannels = ArmOnly(frame.Bones.Upper, channels, shoulder != null ? shoulder : arm.Upper),
                WholeChannels = Channels(frame.Bones.Whole, channelOf),
                RigMap = frame.Rig.BoneMap(curve.BoneNames),
                WholeBody = source.Part != ActionBodyPart.UpperBody,
                Scratch = new Quaternion[curve.BoneCount],
                Mirrored = mirrored,
                HasMark = hasMark,
                Mark = hasMark ? mark : 0f,
            };
            _preparedActions[(source, mirrored)] = prepared;
            return prepared;
        }

        /// <summary>The action library's action of this name, prepared unmirrored; false when it has none with keys.</summary>
        public bool TryPrepare(ProceduralFrame frame, string actionName, out PreparedAction prepared)
        {
            prepared = null;
            if (frame.ActionLibrary == null || !frame.ActionLibrary.TryGet(actionName, out HumanoidAction source) || source.Keys.Count == 0)
            {
                return false;
            }

            prepared = Prepare(frame, source, false);
            return true;
        }

        /// <summary>The channels of the bones from <paramref name="armRoot"/> down (its own included); -1 for every other bone.</summary>
        internal static int[] ArmOnly(Transform[] bones, int[] channels, Transform armRoot)
        {
            int[] arm = new int[channels.Length];
            for (int b = 0; b < arm.Length; b++)
            {
                arm[b] = armRoot != null && bones[b].IsChildOf(armRoot) ? channels[b] : -1;
            }

            return arm;
        }

        /// <summary>Each bone's channel in an action's curve (-1: the action does not hold it).</summary>
        private static int[] Channels(Transform[] bones, Dictionary<string, int> channelOf)
        {
            int[] channels = new int[bones.Length];
            for (int b = 0; b < channels.Length; b++)
            {
                channels[b] = channelOf.TryGetValue(bones[b].name, out int channel) ? channel : -1;
            }

            return channels;
        }
    }
}
