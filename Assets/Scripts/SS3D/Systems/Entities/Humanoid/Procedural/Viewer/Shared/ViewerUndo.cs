using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>A copy of what an editor edits, taken before or after an edit (<see cref="ViewerUndo{T}"/>). It must not change once taken.</summary>
    internal interface IViewerUndoState<in T>
    {
        /// <summary>Nothing changed between the two copies.</summary>
        bool Same(T other);

        /// <summary>The two are copies of the same thing (one item, one seat pose): only then can their steps join.</summary>
        bool SameSubject(T other);
    }

    /// <summary>
    /// Undo and redo for the viewer's editors (item holds, seat poses, action clips): every edit is a step with the state before it
    /// and after it; undo gives the before to put back, redo the after. A step of the same kind that follows another within a moment
    /// joins it, so a slider or a held nudge undoes in one go, and steps held (<see cref="Hold"/>) are one whatever their kind. A new
    /// edit drops what could be redone. Saving is not a step: undoing past it makes the thing unsaved again.
    /// </summary>
    internal sealed class ViewerUndo<T> where T : IViewerUndoState<T>
    {
        /// <summary>The most steps kept, unless the editor says otherwise.</summary>
        internal const int DefaultCapacity = 200;

        /// <summary>A step of the same label within this long (unscaled seconds) of the last joins it.</summary>
        internal const float JoinSeconds = 0.6f;

        private readonly List<Step> _undo = new();
        private readonly List<Step> _redo = new();
        private readonly int _capacity;
        // Steps held as one (a number's scrub): the undo list's length when the hold began; -1, none.
        private int _held = -1;

        internal ViewerUndo(int capacity = DefaultCapacity)
        {
            _capacity = capacity;
        }

        internal int UndoCount => _undo.Count;

        internal int RedoCount => _redo.Count;

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        /// <summary>What the next undo would undo, or null.</summary>
        internal string UndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;

        /// <summary>What the next redo would redo, or null.</summary>
        internal string RedoLabel => _redo.Count > 0 ? _redo[^1].Label : null;

        /// <summary>Every step from now until <see cref="Release"/> is one (a number's scrub), whatever its kind or pace.</summary>
        internal void Hold() => _held = _undo.Count;

        /// <summary>The held steps are done: one step, dropped when it ends where it began (a scrub put back with Esc).</summary>
        internal void Release()
        {
            if (_held >= 0 && _undo.Count > _held && _undo[^1].Before.Same(_undo[^1].After))
            {
                _undo.RemoveAt(_undo.Count - 1);
            }

            _held = -1;
        }

        /// <summary>
        /// Esc on a held scrub: takes its step off and gives the state it began from, to be put back whole (what followed from the
        /// number included, which setting it back would not undo); the default when it has made no step yet, so there is nothing to
        /// put back. False when no steps are held.
        /// </summary>
        internal bool TryCancelHold(out T before)
        {
            before = default;
            if (_held >= 0 && _undo.Count > _held)
            {
                before = _undo[^1].Before;
                _undo.RemoveAt(_undo.Count - 1);
            }

            return _held >= 0;
        }

        /// <summary>
        /// Records an edit; <paramref name="now"/> is unscaled time, for joining steps (<paramref name="join"/>). A step that
        /// changed nothing is not kept.
        /// </summary>
        internal void Push(string label, T before, T after, float now, bool join)
        {
            if (before.Same(after))
            {
                return;
            }

            _redo.Clear();
            if (_held >= 0 && _undo.Count > _held)
            {
                _undo[^1] = new Step(_undo[^1].Label, _undo[^1].Before, after, now);
                return;
            }

            if (join && _held < 0 && _undo.Count > 0)
            {
                Step last = _undo[^1];
                if (last.Label == label && last.After.SameSubject(after) && now - last.At <= JoinSeconds)
                {
                    _undo[^1] = new Step(label, last.Before, after, now);
                    return;
                }
            }

            _undo.Add(new Step(label, before, after, now));
            if (_undo.Count > _capacity)
            {
                _undo.RemoveAt(0);
                _held = _held > 0 ? _held - 1 : _held;
            }
        }

        /// <summary>
        /// The last step now ends at <paramref name="after"/>: what followed from it (the arm settling on a grip) is part of it.
        /// Nothing when the last step was of another subject, or of another kind than <paramref name="labels"/>.
        /// </summary>
        internal void Amend(T after, params string[] labels)
        {
            if (_undo.Count == 0)
            {
                return;
            }

            Step last = _undo[^1];
            if (last.After.SameSubject(after) && Array.IndexOf(labels, last.Label) >= 0)
            {
                _undo[^1] = new Step(last.Label, last.Before, after, last.At);
            }
        }

        /// <summary>Takes the last step off the undo list (onto the redo list); false when there is none.</summary>
        internal bool TryUndo(out T restore, out string label)
        {
            if (!TryMove(_undo, _redo, out Step step))
            {
                restore = default;
                label = null;
                return false;
            }

            restore = step.Before;
            label = step.Label;
            return true;
        }

        /// <summary>Takes the last undone step back (onto the undo list); false when there is none.</summary>
        internal bool TryRedo(out T restore, out string label)
        {
            if (!TryMove(_redo, _undo, out Step step))
            {
                restore = default;
                label = null;
                return false;
            }

            restore = step.After;
            label = step.Label;
            return true;
        }

        /// <summary>As <see cref="TryUndo(out T, out string)"/>, but redo then comes back to <paramref name="now"/>: the edit as it is left, with what the editor shows with it.</summary>
        internal bool TryUndo(T now, out T restore, out string label)
        {
            if (!TryUndo(out restore, out label))
            {
                return false;
            }

            Step step = _redo[^1];
            _redo[^1] = new Step(step.Label, step.Before, now, step.At);
            return true;
        }

        /// <summary>As <see cref="TryRedo(out T, out string)"/>, but undo then comes back to <paramref name="now"/>.</summary>
        internal bool TryRedo(T now, out T restore, out string label)
        {
            if (!TryRedo(out restore, out label))
            {
                return false;
            }

            Step step = _undo[^1];
            _undo[^1] = new Step(step.Label, now, step.After, step.At);
            return true;
        }

        private static bool TryMove(List<Step> from, List<Step> to, out Step step)
        {
            if (from.Count == 0)
            {
                step = default;
                return false;
            }

            step = from[^1];
            from.RemoveAt(from.Count - 1);
            to.Add(step);
            return true;
        }

        private readonly struct Step
        {
            internal Step(string label, T before, T after, float at)
            {
                Label = label;
                Before = before;
                After = after;
                At = at;
            }

            internal string Label { get; }

            internal T Before { get; }

            internal T After { get; }

            internal float At { get; }
        }
    }
}
