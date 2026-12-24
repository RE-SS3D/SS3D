using System;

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
    internal readonly struct ViewerClipState : IViewerUndoState<ViewerClipState>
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

        /// <summary>The same clip, whatever the editor showed with it.</summary>
        public bool Same(ViewerClipState other) => Clip == other.Clip;

        /// <summary>Always: each action's clip has a history of its own.</summary>
        public bool SameSubject(ViewerClipState other) => true;
    }

    /// <summary>
    /// One action's clip edits in the viewer's ACTIONS mode. Every edit, a click or a whole drag, opens with the state before it
    /// (<see cref="Begin"/>) and closes with the clip after it (<see cref="End"/>): a step only when the clip changed, and only then
    /// is redo dropped. <see cref="Cancel"/> gives the state to put back. Edits begun inside an open one join it. Nothing undoes
    /// or redoes while one is open. Keeps the clip as last saved, to tell whether it has changed since.
    /// The steps themselves are a <see cref="ViewerUndo{T}"/>, as the other editors' are.
    /// </summary>
    internal sealed class ViewerClipHistory
    {
        internal const int MaxSteps = 64;

        private readonly ViewerUndo<ViewerClipState> _steps = new(MaxSteps);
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

        internal bool CanUndo => !Open && _steps.CanUndo;

        internal bool CanRedo => !Open && _steps.CanRedo;

        internal int UndoCount => _steps.UndoCount;

        internal int RedoCount => _steps.RedoCount;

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
            if (_depth == 0 || --_depth > 0)
            {
                return false;
            }

            ViewerClipState after = new(clip(), _before.View);
            if (_before.Same(after))
            {
                return false;
            }

            _steps.Push(_before.Label, _before, after, 0f, false);
            return true;
        }

        /// <summary>The open edit is dropped (all of it, however deep): the state it started from, to put back.</summary>
        internal ViewerClipState Cancel()
        {
            _depth = 0;
            return _before;
        }

        /// <summary>The state before the last step, to put back; <paramref name="now"/> becomes the redo.</summary>
        internal bool TryUndo(ViewerClipState now, out ViewerClipState restore)
        {
            string label = null;
            restore = default;
            bool stepped = !Open && _steps.TryUndo(now, out restore, out label);
            restore = restore.Labelled(label);
            return stepped;
        }

        /// <summary>The state after the last undone step, as the editor left it; <paramref name="now"/> becomes the undo.</summary>
        internal bool TryRedo(ViewerClipState now, out ViewerClipState restore)
        {
            string label = null;
            restore = default;
            bool stepped = !Open && _steps.TryRedo(now, out restore, out label);
            restore = restore.Labelled(label);
            return stepped;
        }

        internal void MarkSaved(string clip) => Saved = clip;

        internal bool IsSaved(string clip) => clip == Saved;
    }
}
