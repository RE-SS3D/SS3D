using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A seat pose while the Objects mode edits it: the local rotation of each bone <see cref="ViewerSeatEdit.Bones"/> names (the
    /// hips apart), and the hips relative to the seat's spot, facing the way the sitter faces, in body-scale metres. Saved as a
    /// <see cref="HumanoidKeyPose"/> named by the seat's pose id (<see cref="SeatPoseLibrary"/>).
    /// </summary>
    internal sealed class ViewerSeatPose
    {
        internal const float SameDegrees = 0.01f;
        internal const float SameMetres = 0.0001f;

        internal ViewerSeatPose(string[] boneNames, Quaternion[] rotations, Vector3 hipsPosition, Quaternion hipsRotation)
        {
            if (boneNames.Length != rotations.Length)
            {
                throw new ArgumentException("Bone names and rotations must be the same length.");
            }

            BoneNames = boneNames;
            Rotations = rotations;
            HipsPosition = hipsPosition;
            HipsRotation = hipsRotation;
        }

        internal string[] BoneNames { get; }

        internal Quaternion[] Rotations { get; }

        internal Vector3 HipsPosition { get; set; }

        internal Quaternion HipsRotation { get; set; }

        /// <summary>The editable bones of <paramref name="pose"/>; a bone it lacks takes <paramref name="fallback"/>'s rotation.</summary>
        internal static ViewerSeatPose From(HumanoidKeyPose pose, ViewerSeatPose fallback)
        {
            string[] names = (string[])fallback.BoneNames.Clone();
            Quaternion[] rotations = (Quaternion[])fallback.Rotations.Clone();
            for (int i = 0; i < pose.BoneCount; i++)
            {
                int index = Array.IndexOf(names, pose.GetBoneName(i));
                if (index >= 0)
                {
                    rotations[index] = pose.GetLocalRotation(i);
                }
            }

            return new ViewerSeatPose(names, rotations, pose.HipsPosition, pose.HipsRotation);
        }

        internal int IndexOf(string boneName) => Array.IndexOf(BoneNames, boneName);

        internal ViewerSeatPose Clone() => new((string[])BoneNames.Clone(), (Quaternion[])Rotations.Clone(), HipsPosition, HipsRotation);

        internal HumanoidKeyPose ToKeyPose(string poseId) =>
            new(poseId, HipsPosition, HipsRotation, (string[])BoneNames.Clone(), (Quaternion[])Rotations.Clone());

        /// <summary>The same pose, within a hundredth of a degree and a tenth of a millimetre.</summary>
        internal bool Same(ViewerSeatPose other)
        {
            if (other == null || other.Rotations.Length != Rotations.Length || (other.HipsPosition - HipsPosition).sqrMagnitude > SameMetres * SameMetres
                || Quaternion.Angle(other.HipsRotation, HipsRotation) > SameDegrees)
            {
                return false;
            }

            for (int i = 0; i < Rotations.Length; i++)
            {
                if (other.BoneNames[i] != BoneNames[i] || Quaternion.Angle(other.Rotations[i], Rotations[i]) > SameDegrees)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>A copy of one pose id's seat pose at one moment: two of them around an edit are an undo step (<see cref="ViewerUndo{T}"/>).</summary>
    internal sealed class ViewerSeatSnapshot : IViewerUndoState<ViewerSeatSnapshot>
    {
        private readonly ViewerSeatPose _pose;

        internal ViewerSeatSnapshot(string poseId, ViewerSeatPose pose)
        {
            PoseId = poseId;
            _pose = pose.Clone();
        }

        internal string PoseId { get; }

        /// <summary>The pose as it was, to put back: a copy of its own, so editing it does not change the step.</summary>
        internal ViewerSeatPose CopyPose() => _pose.Clone();

        public bool Same(ViewerSeatSnapshot other) => SameSubject(other) && _pose.Same(other._pose);

        public bool SameSubject(ViewerSeatSnapshot other) => PoseId == other.PoseId;
    }
}
