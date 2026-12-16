using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>What the clip editor showed with a clip state: put back with it on undo and redo.</summary>
    internal struct ViewerClipView
    {
        /// <summary>The playhead, seconds on the clip.</summary>
        public float Time;
        /// <summary>The edited arm.</summary>
        public int Arm;
        public ViewerClipPart Part;
        public int Finger;
        public int Joint;
        /// <summary>The keys picked on the timeline, by id (<see cref="ViewerKeySelection"/>).</summary>
        public int[] Selected;
    }

    /// <summary>A clip state: the clip as JSON (null: none, the take plays) and the view with it.</summary>
    internal readonly struct ViewerClipState
    {
        internal readonly string Clip;
        internal readonly ViewerClipView View;
        internal readonly string Label;

        internal ViewerClipState(string clip, ViewerClipView view, string label = null)
        {
            Clip = clip;
            View = view;
            Label = label;
        }

        internal ViewerClipState Labelled(string label) => new(Clip, View, label);
    }

    /// <summary>
    /// One action's clip edits in the viewer's ACTIONS mode. Every edit, a click or a whole drag, opens with the state before it
    /// (<see cref="Begin"/>) and closes with the clip after it (<see cref="End"/>): a step only when the clip changed, and only then
    /// is redo dropped. <see cref="Cancel"/> gives the state to put back. Edits begun inside an open one join it. Nothing undoes
    /// or redoes while one is open. Keeps the clip as last saved, to tell whether it has changed since.
    /// </summary>
    internal sealed class ViewerClipHistory
    {
        internal const int MaxSteps = 64;

        private readonly List<ViewerClipState> _undo = new();
        private readonly List<ViewerClipState> _redo = new();
        private ViewerClipState _before;
        private int _depth;

        internal ViewerClipHistory(string saved)
        {
            Saved = saved;
        }

        /// <summary>The clip as SAVE last wrote it, or as it was loaded (JSON; null: none).</summary>
        internal string Saved { get; private set; }

        /// <summary>An edit is open (a drag held, a slider slid).</summary>
        internal bool Open => _depth > 0;

        internal bool CanUndo => !Open && _undo.Count > 0;

        internal bool CanRedo => !Open && _redo.Count > 0;

        internal int UndoCount => _undo.Count;

        internal int RedoCount => _redo.Count;

        /// <summary>An edit starts from <paramref name="before"/>, named <paramref name="label"/>; one begun inside an open edit joins it.</summary>
        internal void Begin(ViewerClipState before, string label)
        {
            if (_depth++ == 0)
            {
                _before = before.Labelled(label);
            }
        }

        /// <summary>The edit is done, the clip now <paramref name="clip"/>'s (asked only when the outermost edit closes): true when that made a step.</summary>
        internal bool End(Func<string> clip)
        {
            if (_depth == 0 || --_depth > 0 || clip() == _before.Clip)
            {
                return false;
            }

            Push(_undo, _before);
            _redo.Clear();
            return true;
        }

        /// <summary>The open edit is dropped (all of it, however deep): the state it started from, to put back.</summary>
        internal ViewerClipState Cancel()
        {
            _depth = 0;
            return _before;
        }

        /// <summary>The state before the last step, to put back; <paramref name="now"/> becomes the redo.</summary>
        internal bool TryUndo(ViewerClipState now, out ViewerClipState restore) => Step(_undo, _redo, now, out restore);

        internal bool TryRedo(ViewerClipState now, out ViewerClipState restore) => Step(_redo, _undo, now, out restore);

        internal void MarkSaved(string clip) => Saved = clip;

        internal bool IsSaved(string clip) => clip == Saved;

        private bool Step(List<ViewerClipState> from, List<ViewerClipState> to, ViewerClipState now, out ViewerClipState restore)
        {
            if (Open || from.Count == 0)
            {
                restore = default;
                return false;
            }

            restore = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            // The step keeps its name both ways: undoing "move key" and redoing it.
            Push(to, now.Labelled(restore.Label));
            return true;
        }

        private static void Push(List<ViewerClipState> steps, ViewerClipState state)
        {
            steps.Add(state);
            if (steps.Count > MaxSteps)
            {
                steps.RemoveAt(0);
            }
        }
    }
}
