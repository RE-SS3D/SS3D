using System;
using System.Collections.Generic;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The clip editor's edits: each action's clip is a working copy (<see cref="ViewerClipDocument"/>) that the body plays, and
    /// every change to one goes through <see cref="Change"/>, or <see cref="Begin"/> and <see cref="End"/> for a drag, and is one
    /// undo step when it changed the clip, the editor's view (<see cref="ViewerClipEditor.View"/>) kept with it. SAVE writes the
    /// changed clips into the action library, REVERT goes back to the saved one, and the viewer closing drops what was never saved.
    /// </summary>
    internal sealed class ViewerClipEdits : IViewerDocument
    {
        private readonly ViewerClipEditor _editor;
        private readonly Dictionary<string, ViewerClipDocument> _documents = new();

        private HumanoidActionLibrary _library;
        // The document whose edit is open, and the open edit's token (0: none), so a drag can tell its edit was cancelled.
        private ViewerClipDocument _openDocument;
        private int _openToken;
        private int _tokens;

        internal ViewerClipEdits(ViewerClipEditor editor)
        {
            _editor = editor;
        }

        /// <summary>The selected action's working clip and its history, made the first time the action is shown; null without a library.</summary>
        internal ViewerClipDocument Document => DocumentOf(_editor.Stage.Selected.ClipName);

        /// <summary>The clip named <paramref name="name"/> becomes <paramref name="clip"/>, shown or not: one undo step of its own.</summary>
        internal void Give(string name, ActionClip clip, string label)
        {
            ViewerClipDocument document = DocumentOf(name);
            if (document == null || Open)
            {
                return;
            }

            document.History.Begin(Capture(document), label);
            document.Use(clip);
            document.History.End(document.Json);
            document.Refresh();
        }

        /// <summary>The clip named <paramref name="name"/> goes, from the action library too (at once) when it was saved there.</summary>
        internal void Remove(string name)
        {
            ViewerClipDocument document = DocumentOf(name);
            if (document == null || Open)
            {
                return;
            }

            bool saved = _library.TryGetSavedClip(name, out _);
            document.Use(null);
            document.Save();
            if (saved)
            {
                _editor.Bench.Viewer.ClipCapture.SaveActionLibrary();
            }
        }

        private ViewerClipDocument DocumentOf(string name)
        {
            ProceduralHumanoidAnimator body = _editor.Body;
            HumanoidActionLibrary library = body != null ? body.ActionLibrary : null;
            if (library == null)
            {
                return null;
            }

            if (library != _library)
            {
                // Another library (or one left previewing by a viewer that did not close cleanly): start again from the saved clips.
                library.EndPreviews();
                _documents.Clear();
                _library = library;
                _openDocument = null;
                _openToken = 0;
            }

            if (!_documents.TryGetValue(name, out ViewerClipDocument document))
            {
                document = new ViewerClipDocument(library, name);
                _documents[name] = document;
                if (document.Tidied > 0)
                {
                    _editor.Bench.Say($"{name}: {document.Tidied} keys put on whole frames. SAVE keeps it.", ViewerStatusKind.Info);
                }
            }

            return document;
        }

        /// <summary>The selected action's clip differs from the saved one.</summary>
        internal bool Dirty => Document != null && Document.Dirty;

        /// <summary>Some action's clip differs from its saved one (SAVE writes them all).</summary>
        internal bool AnyDirty => DirtyCount() > 0;

        public string Title => "action clips";

        /// <summary>How many actions' clips differ from their saved ones.</summary>
        public int DirtyCount()
        {
            int count = 0;
            foreach (ViewerClipDocument document in _documents.Values)
            {
                count += document.Dirty ? 1 : 0;
            }

            return count;
        }

        private List<string> Unsaved()
        {
            List<string> names = new();
            foreach (ViewerClipDocument document in _documents.Values)
            {
                if (document.Dirty)
                {
                    names.Add(document.Name);
                }
            }

            return names;
        }

        internal bool CanUndo => Document != null && Document.History.CanUndo;

        internal bool CanRedo => Document != null && Document.History.CanRedo;

        /// <summary>An edit is open (a drag held, a slider slid): undo, the clip's keys and its buttons wait until it closes.</summary>
        internal bool Open => _openDocument != null && _openDocument.History.Open;

        /// <summary>
        /// An edit opens (a drag taken, a slider pressed): the clip and the view as they are now become its undo step if it changes
        /// the clip by <see cref="End"/>. Returns the edit's token (0 with no clip to edit); one begun inside an open edit joins it
        /// and gets that edit's token.
        /// </summary>
        internal int Begin(string label)
        {
            if (Open)
            {
                _openDocument.History.Begin(default, label);
                return _openToken;
            }

            ViewerClipDocument document = Document;
            if (document == null)
            {
                return 0;
            }

            document.History.Begin(Capture(document), label);
            _openDocument = document;
            _openToken = ++_tokens;
            return _openToken;
        }

        /// <summary>The edit with <paramref name="token"/> is still open: a drag that sees false was cancelled and stops.</summary>
        internal bool Owns(int token) => token != 0 && token == _openToken && Open;

        /// <summary>The open edit is done: one undo step when the clip changed, none when it did not.</summary>
        internal void End()
        {
            ViewerClipDocument document = _openDocument;
            if (document == null || !document.History.Open)
            {
                return;
            }

            // Only as the whole edit closes (not inside a scrub): keys its timing change left between frames go back onto them.
            document.History.End(() =>
            {
                document.Working?.SnapKeys(ViewerActionStage.FrameSeconds);
                return document.Json();
            });
            if (!document.History.Open)
            {
                _openDocument = null;
                _openToken = 0;
                document.Refresh();
            }
        }

        /// <summary>The open edit is dropped: the clip and the view as it found them.</summary>
        internal void Cancel()
        {
            ViewerClipDocument document = _openDocument;
            if (document == null || !document.History.Open)
            {
                return;
            }

            ViewerClipState before = document.History.Cancel();
            _openDocument = null;
            _openToken = 0;
            Restore(document, before);
        }

        /// <summary><paramref name="edit"/> as one edit: one undo step when it changed the clip.</summary>
        internal void Change(string label, Action edit)
        {
            Begin(label);
            try
            {
                edit();
            }
            finally
            {
                End();
            }
        }

        internal void Undo() => Step(true);

        internal void Redo() => Step(false);

        /// <summary>SAVE and Ctrl+S: every action's changed clip, and what was saved in the panel's status.</summary>
        internal void Save()
        {
            List<string> unsaved = Unsaved();
            if (unsaved.Count == 0)
            {
                _editor.Bench.Say("Nothing to save.", ViewerStatusKind.Info);
                return;
            }

            // An edit still open (a drag held) is not a clip to save yet.
            if (!Open)
            {
                SaveClips();
                _editor.Bench.Say($"Saved {string.Join(", ", unsaved)}.", ViewerStatusKind.Ok);
            }
        }

        public void SaveAll(List<string> failed) => SaveClips();

        /// <summary>Writes every action's changed clip into the action library and saves it; an edit still open is finished first.</summary>
        private void SaveClips()
        {
            while (Open)
            {
                End();
            }

            foreach (ViewerClipDocument document in _documents.Values)
            {
                if (document.Dirty)
                {
                    document.Save();
                }
            }

            _editor.Bench.Viewer.ClipCapture.SaveActionLibrary();
        }

        /// <summary>The selected action's clip back as last saved: one undo step.</summary>
        internal void Revert()
        {
            ViewerClipDocument document = Document;
            if (document == null || !document.Dirty || Open)
            {
                return;
            }

            Change("revert", () => document.Load(document.History.Saved));
            _editor.Selection.Clear();
            _editor.Stage.Reload();
            _editor.Bench.Say("Back to the saved clip (Ctrl+Z brings the edits back).", ViewerStatusKind.Info);
        }

        /// <summary>The viewer closes: the library, which outlives Play mode, plays its saved clips again.</summary>
        public void Close()
        {
            if (_library != null)
            {
                _library.EndPreviews();
            }

            _documents.Clear();
            _library = null;
            _openDocument = null;
            _openToken = 0;
        }

        private void Step(bool undo)
        {
            ViewerClipDocument document = Document;
            if (document == null || Open)
            {
                return;
            }

            ViewerClipState now = Capture(document);
            bool stepped = undo ? document.History.TryUndo(now, out ViewerClipState restore) : document.History.TryRedo(now, out restore);
            if (!stepped)
            {
                _editor.Bench.Say(undo ? "Nothing to undo." : "Nothing to redo.", ViewerStatusKind.Info);
                return;
            }

            Restore(document, restore);
            _editor.Bench.Say($"{(undo ? "Undid" : "Redid")} {restore.Label ?? "a clip edit"}.", ViewerStatusKind.Info);
        }

        private ViewerClipState Capture(ViewerClipDocument document) => new(document.Json(), _editor.View);

        /// <summary>Puts <paramref name="state"/> back: the clip, and the view when the action is still the one shown.</summary>
        private void Restore(ViewerClipDocument document, ViewerClipState state)
        {
            _editor.DropDrags();
            document.Load(state.Clip);
            document.Refresh();
            if (document == Document)
            {
                _editor.Show(state.View);
            }
        }
    }
}
