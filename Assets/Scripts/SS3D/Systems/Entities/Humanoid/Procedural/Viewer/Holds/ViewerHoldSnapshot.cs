using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A copy of what the Item holds mode edits at one moment: one item's grips and style (<see cref="ViewerHoldState"/>) and
    /// the hand pose of one hold style. Two of them around an edit are an undo step.
    /// </summary>
    internal sealed class ViewerHoldSnapshot : IViewerUndoState<ViewerHoldSnapshot>
    {
        internal ViewerHoldSnapshot(ViewerHoldEdit edit, ViewerHoldState state, HoldStyle poseStyle, HoldGuide.Pose pose)
        {
            Edit = edit;
            State = state;
            PoseStyle = poseStyle;
            Pose = pose;
        }

        /// <summary>The item the state belongs to.</summary>
        internal ViewerHoldEdit Edit { get; }

        internal ViewerHoldState State { get; }

        /// <summary>The hold style whose hand pose was copied.</summary>
        internal HoldStyle PoseStyle { get; }

        /// <summary>The copied hand pose, or null when the style has none.</summary>
        internal HoldGuide.Pose Pose { get; }

        /// <summary>The two copies are the same edit state: nothing changed between them.</summary>
        public bool Same(ViewerHoldSnapshot other)
        {
            return Edit == other.Edit && State.Same(other.State) && PoseStyle == other.PoseStyle
                && (Pose == null ? other.Pose == null : other.Pose != null && Pose.Same(other.Pose));
        }

        /// <summary>Copies of the same item.</summary>
        public bool SameSubject(ViewerHoldSnapshot other) => Edit == other.Edit;
    }
}
