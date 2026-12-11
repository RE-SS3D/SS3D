using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>One part of a hand pose the Item holds mode can turn: the grip point, or one arm or finger bone.</summary>
    internal sealed class HandPart
    {
        internal HandPart(string bone, string label, string group, int joint = 0)
        {
            Bone = bone;
            Label = label;
            Group = group;
            Joint = joint;
        }

        /// <summary>The right-side bone's name (<c>c_index2_r</c>); null for the grip point.</summary>
        internal string Bone { get; }

        internal string Label { get; }

        /// <summary>The part's group: Grip, Arm, or a finger's name.</summary>
        internal string Group { get; }

        /// <summary>A finger's joint, 1 (the knuckle) to 3 (the tip); 0 for the rest.</summary>
        internal int Joint { get; }

        internal bool IsGrip => Bone == null;

        internal bool IsFinger => Joint > 0;

        /// <summary>The wrist: the hand bone.</summary>
        internal bool IsWrist => Bone == HoldGuide.WristBone;

        /// <summary>The upper arm, the forearm or the wrist: bones every hold but carrying turns on top of the body's own rather than sets.</summary>
        internal bool IsArm => Group == "Arm";
    }

    /// <summary>
    /// The hand poses the Item holds mode edits: Eiko's hold guide (<c>HoldGuidePoses.json</c>) as a live copy, one pose
    /// per hold style, shared by every item held in that style. The viewer's arms read these poses every frame, so an edit
    /// shows at once; saving writes the guide file back (<see cref="HoldGuide.ToJson"/>), which the game reads the next
    /// time it starts. Each pose is the right arm's; the left takes it mirrored.
    /// </summary>
    internal sealed class ViewerHandPose
    {
        /// <summary>The fingers the pose can bend, in the order the panel lists them.</summary>
        internal static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

        internal static readonly string[] FingerLabels = { "Thumb", "Index", "Middle", "Ring", "Pinky" };

        private static readonly HandPart[] AllParts = BuildParts();

        private readonly Dictionary<HoldStyle, HoldGuide.Pose> _saved = new();
        private string _sourceJson;
        private string _assetPath;

        /// <summary>The live poses by hold style, as the viewer's arms apply them.</summary>
        internal Dictionary<HoldStyle, HoldGuide.Pose> Poses { get; private set; } = new();

        /// <summary>Counts every edit, so a view can tell something changed.</summary>
        internal int Version { get; private set; }

        /// <summary>The grip point, the arm and every finger joint, in the order the panel lists them.</summary>
        internal static IReadOnlyList<HandPart> Parts => AllParts;

        /// <summary>
        /// The part whose bone <paramref name="part"/> hangs from: a finger's knuckle from the wrist, each finger joint from the one
        /// before, the wrist from the forearm and the forearm from the upper arm. Null for the grip point and the upper arm (what
        /// they hang from is not a part).
        /// </summary>
        internal static HandPart ParentOf(HandPart part)
        {
            int index = System.Array.IndexOf(AllParts, part);
            if (index < 2)
            {
                return null;
            }

            return part.IsFinger && part.Joint == 1 ? AllParts[3] : AllParts[index - 1];
        }

        /// <summary>Reads the poses from the guide file's text; <paramref name="assetPath"/> is where saving writes (the Editor's asset path).</summary>
        internal void Load(string json, string assetPath)
        {
            _sourceJson = json;
            _assetPath = assetPath;
            Poses = HoldGuide.Parse(json);
            _saved.Clear();
            foreach (KeyValuePair<HoldStyle, HoldGuide.Pose> pair in Poses)
            {
                _saved[pair.Key] = pair.Value.Clone();
            }

            Version++;
        }

        /// <summary>The pose a hold style puts the arm in, or null when the guide has none (the arm is left to the animation).</summary>
        internal HoldGuide.Pose PoseOf(HoldStyle style) => Poses.TryGetValue(style, out HoldGuide.Pose pose) ? pose : null;

        /// <summary>The pose as last saved (or loaded), the old one the Compare view shows beside the live one; null when the guide has none.</summary>
        internal HoldGuide.Pose SavedPoseOf(HoldStyle style) => Saved(style);

        /// <summary>A copy of the pose a hold style has now, for undo to put back; null when the guide has none.</summary>
        internal HoldGuide.Pose Snapshot(HoldStyle style) => Poses.TryGetValue(style, out HoldGuide.Pose pose) ? pose.Clone() : null;

        /// <summary>Puts a <see cref="Snapshot"/> back.</summary>
        internal void Restore(HoldStyle style, HoldGuide.Pose pose)
        {
            if (pose != null)
            {
                Poses[style] = pose.Clone();
                Version++;
            }
        }

        /// <summary>The pose has edits that are not saved.</summary>
        internal bool IsDirty(HoldStyle style) => Poses.TryGetValue(style, out HoldGuide.Pose pose) && !pose.Same(Saved(style));

        /// <summary>Some pose has edits that are not saved.</summary>
        internal bool AnyDirty
        {
            get
            {
                foreach (HoldStyle style in Poses.Keys)
                {
                    if (IsDirty(style))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Turns one bone of a pose: <paramref name="rotation"/> is the right side's local rotation.</summary>
        internal void SetBone(HoldStyle style, string bone, Quaternion rotation)
        {
            if (Poses.TryGetValue(style, out HoldGuide.Pose pose))
            {
                pose.SetRotation(bone, rotation);
                Version++;
            }
        }

        /// <summary>Moves a pose's grip point (the hold socket's place under the right hand bone).</summary>
        internal void SetGripPosition(HoldStyle style, Vector3 position)
        {
            if (Poses.TryGetValue(style, out HoldGuide.Pose pose))
            {
                pose.GripPosition = position;
                Version++;
            }
        }

        /// <summary>One bone back to what the saved pose has (a bone the saved pose lacks goes back to the animation's: it stays posed until the next load).</summary>
        internal void RevertBone(HoldStyle style, string bone)
        {
            HoldGuide.Pose saved = Saved(style);
            int index = saved?.IndexOf(bone) ?? -1;
            if (index >= 0)
            {
                SetBone(style, bone, saved.Rotations[index]);
            }
        }

        /// <summary>The grip point back to where the saved pose has it.</summary>
        internal void RevertGrip(HoldStyle style)
        {
            HoldGuide.Pose saved = Saved(style);
            if (saved != null)
            {
                SetGripPosition(style, saved.GripPosition);
            }
        }

        /// <summary>Drops every edit of a pose.</summary>
        internal void Revert(HoldStyle style)
        {
            HoldGuide.Pose saved = Saved(style);
            if (saved != null)
            {
                Poses[style] = saved.Clone();
                Version++;
            }
        }

        /// <summary>Writes the guide file with every edited pose in it (Editor only). The poses become the saved ones.</summary>
        internal bool Save(out string error)
        {
            error = null;
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(_assetPath))
            {
                error = "the hold guide has no file in the project";
                return false;
            }

            Dictionary<HoldStyle, HoldGuide.Pose> edited = new();
            foreach (KeyValuePair<HoldStyle, HoldGuide.Pose> pair in Poses)
            {
                if (IsDirty(pair.Key))
                {
                    edited[pair.Key] = pair.Value;
                }
            }

            if (edited.Count == 0)
            {
                return true;
            }

            string json = HoldGuide.ToJson(_sourceJson, edited);
            string full = System.IO.Path.GetFullPath(_assetPath);
            try
            {
                System.IO.File.WriteAllText(full, json, new System.Text.UTF8Encoding(false));
            }
            catch (System.Exception exception)
            {
                error = exception.Message;
                return false;
            }

            UnityEditor.AssetDatabase.ImportAsset(_assetPath);
            _sourceJson = json;
            foreach (KeyValuePair<HoldStyle, HoldGuide.Pose> pair in edited)
            {
                _saved[pair.Key] = pair.Value.Clone();
            }

            Version++;
            return true;
#else
            error = "saving needs the Editor";
            return false;
#endif
        }

        private HoldGuide.Pose Saved(HoldStyle style) => _saved.TryGetValue(style, out HoldGuide.Pose pose) ? pose : null;

        private static HandPart[] BuildParts()
        {
            List<HandPart> parts = new()
            {
                new HandPart(null, "Grip point", "Grip"),
                new HandPart("upper_arm_r", "Upper arm", "Arm"),
                new HandPart("forearm_r", "Forearm", "Arm"),
                new HandPart("hand_r", "Wrist", "Arm"),
            };
            for (int f = 0; f < Fingers.Length; f++)
            {
                for (int joint = 1; joint <= HumanoidBoneNames.FingerJoints; joint++)
                {
                    parts.Add(new HandPart(HumanoidBoneNames.FingerJoint(Fingers[f], joint, false), $"{FingerLabels[f]} {joint}", FingerLabels[f], joint));
                }
            }

            return parts.ToArray();
        }
    }
}
