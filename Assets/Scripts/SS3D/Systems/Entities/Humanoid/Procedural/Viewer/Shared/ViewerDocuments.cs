using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>Everything the viewer edits that has to be saved, whatever mode edits it.</summary>
    internal sealed class ViewerDocuments
    {
        private readonly IViewerDocument[] _all;
        private readonly Action<string, ViewerStatusKind> _say;
        private bool _closed;

        internal ViewerDocuments(Action<string, ViewerStatusKind> say, params IViewerDocument[] all)
        {
            _say = say;
            _all = all;
        }

        /// <summary>How many edits are not saved yet, over every kind.</summary>
        internal int DirtyCount()
        {
            int count = 0;
            foreach (IViewerDocument document in _all)
            {
                count += document.DirtyCount();
            }

            return count;
        }

        /// <summary>What is not saved, in words (<c>item holds: 2, action clips: 1</c>), or null when everything is.</summary>
        internal string Unsaved()
        {
            List<string> unsaved = new();
            foreach (IViewerDocument document in _all)
            {
                int count = document.DirtyCount();
                if (count > 0)
                {
                    unsaved.Add($"{document.Title}: {count}");
                }
            }

            return unsaved.Count > 0 ? string.Join(", ", unsaved) : null;
        }

        /// <summary>Saves every unsaved edit that can be saved; false, with the reasons in the status, when some could not be.</summary>
        internal bool SaveAll() => SaveAll(out _);

        /// <summary>As <see cref="SaveAll()"/>; <paramref name="failed"/> is each edit that could not be saved, and why.</summary>
        internal bool SaveAll(out List<string> failed)
        {
            failed = new List<string>();
            int count = DirtyCount();
            foreach (IViewerDocument document in _all)
            {
                if (document.DirtyCount() > 0)
                {
                    document.SaveAll(failed);
                }
            }

            if (failed.Count > 0)
            {
                _say($"Not saved: {string.Join("; ", failed)}", ViewerStatusKind.Error);
                return false;
            }

            _say(count == 0 ? "Nothing to save." : $"Saved {count} {(count == 1 ? "change" : "changes")}.", count == 0 ? ViewerStatusKind.Info : ViewerStatusKind.Ok);
            return true;
        }

        /// <summary>
        /// The viewer goes: what is not saved is dropped, and the console says what that was. Once: a script reload and a quit close
        /// them before the viewer is destroyed, which closes them otherwise.
        /// </summary>
        internal void Close()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            string unsaved = Unsaved();
            if (unsaved != null)
            {
                UnityEngine.Debug.LogWarning($"[ProceduralAnimationViewer] Not saved, dropped: {unsaved}.");
            }

            foreach (IViewerDocument document in _all)
            {
                document.Close();
            }
        }
    }
}
