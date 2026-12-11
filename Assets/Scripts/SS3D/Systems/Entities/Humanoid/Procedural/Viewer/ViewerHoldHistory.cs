using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A copy of what the Item holds mode edits at one moment: one item's grips and style (<see cref="ViewerHoldState"/>) and
    /// the hand pose of one hold style. Two of them around an edit are an undo step.
    /// </summary>
    internal sealed class ViewerHoldSnapshot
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
        internal bool Same(ViewerHoldSnapshot other)
        {
            return Edit == other.Edit && State.Same(other.State) && PoseStyle == other.PoseStyle
                && (Pose == null ? other.Pose == null : other.Pose != null && Pose.Same(other.Pose));
        }
    }

    /// <summary>
    /// Undo and redo for the Item holds mode: every edit (a drag of the gizmo, a nudge, a typed number, a hold style, a hand
    /// pose bone, a revert) is a step with the state before it and after it; undo puts the before back, redo the after. A
    /// step of the same kind that follows another within a moment joins it, so a slider or a held nudge undoes in one go. A
    /// new edit drops what could be redone. Saving writes files and is not a step: undoing past it makes the item unsaved again.
    /// </summary>
    internal sealed class ViewerHoldHistory
    {
        /// <summary>The most steps kept.</summary>
        internal const int Capacity = 200;

        /// <summary>A step of the same label within this long (unscaled seconds) of the last joins it.</summary>
        internal const float JoinSeconds = 0.6f;

        private readonly List<Step> _undo = new();
        private readonly List<Step> _redo = new();

        internal int UndoCount => _undo.Count;

        internal int RedoCount => _redo.Count;

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        /// <summary>What the next undo would undo, or null.</summary>
        internal string UndoLabel => _undo.Count > 0 ? _undo[_undo.Count - 1].Label : null;

        /// <summary>What the next redo would redo, or null.</summary>
        internal string RedoLabel => _redo.Count > 0 ? _redo[_redo.Count - 1].Label : null;

        internal void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }

        /// <summary>Records an edit; <paramref name="now"/> is unscaled time, for joining steps. A step that changed nothing is not kept.</summary>
        internal void Push(string label, ViewerHoldSnapshot before, ViewerHoldSnapshot after, float now, bool join)
        {
            if (before.Same(after))
            {
                return;
            }

            _redo.Clear();
            if (join && _undo.Count > 0)
            {
                Step last = _undo[_undo.Count - 1];
                if (last.Label == label && last.After.Edit == after.Edit && now - last.At <= JoinSeconds)
                {
                    _undo[_undo.Count - 1] = new Step(label, last.Before, after, now);
                    return;
                }
            }

            _undo.Add(new Step(label, before, after, now));
            if (_undo.Count > Capacity)
            {
                _undo.RemoveAt(0);
            }
        }

        /// <summary>
        /// The last step now ends at <paramref name="after"/>: what followed from it (the arm settling on a grip) is part of it.
        /// Nothing when the last step was of another item, or of another kind than <paramref name="labels"/>.
        /// </summary>
        internal void Amend(ViewerHoldSnapshot after, params string[] labels)
        {
            if (_undo.Count == 0)
            {
                return;
            }

            Step last = _undo[_undo.Count - 1];
            if (last.After.Edit == after.Edit && System.Array.IndexOf(labels, last.Label) >= 0)
            {
                _undo[_undo.Count - 1] = new Step(last.Label, last.Before, after, last.At);
            }
        }

        /// <summary>Takes the last step off the undo list (onto the redo list); false when there is none.</summary>
        internal bool TryUndo(out ViewerHoldSnapshot restore, out string label)
        {
            restore = null;
            label = null;
            if (_undo.Count == 0)
            {
                return false;
            }

            Step step = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(step);
            restore = step.Before;
            label = step.Label;
            return true;
        }

        /// <summary>Takes the last undone step back (onto the undo list); false when there is none.</summary>
        internal bool TryRedo(out ViewerHoldSnapshot restore, out string label)
        {
            restore = null;
            label = null;
            if (_redo.Count == 0)
            {
                return false;
            }

            Step step = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(step);
            restore = step.After;
            label = step.Label;
            return true;
        }

        private readonly struct Step
        {
            internal Step(string label, ViewerHoldSnapshot before, ViewerHoldSnapshot after, float at)
            {
                Label = label;
                Before = before;
                After = after;
                At = at;
            }

            internal string Label { get; }

            internal ViewerHoldSnapshot Before { get; }

            internal ViewerHoldSnapshot After { get; }

            internal float At { get; }
        }
    }
}
