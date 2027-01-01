using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// A gizmo drag as one undo step, from the press to wherever it ends. A mode ends it (<see cref="End"/>) before anything takes the
    /// drag away (another item picked, the gizmos hidden, an undo), while what was dragged is still the one captured: a step left open
    /// would run from one item to the next, and lose the first one's turn.
    /// </summary>
    internal sealed class ViewerDragStep<T> where T : class, IViewerUndoState<T>
    {
        private readonly ViewerUndo<T> _history;
        private readonly Func<T> _capture;

        private T _before;
        private bool _open;

        internal ViewerDragStep(ViewerUndo<T> history, Func<T> capture)
        {
            _history = history;
            _capture = capture;
        }

        /// <summary>The pointer went down, before the gizmo sees it: the state a drag would start from.</summary>
        internal void Press()
        {
            End();
            _before = _capture();
        }

        /// <summary>After the gizmo's tick: a drag is under way, or one has just ended.</summary>
        internal void Track(bool dragging)
        {
            if (dragging)
            {
                _open = _before != null;
            }
            else
            {
                End();
            }
        }

        /// <summary>The drag is over, if there is one: its step is recorded.</summary>
        internal void End()
        {
            if (_open)
            {
                _open = false;
                _history.Push("drag", _before, _capture(), Time.unscaledTime, false);
            }
        }
    }
}
