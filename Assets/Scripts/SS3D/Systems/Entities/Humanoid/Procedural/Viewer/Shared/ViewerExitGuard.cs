using System;
using UnityEditor;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Asks before unsaved edits are lost: they live in Play mode objects, which go when Play mode ends, the scripts reload or the
    /// Editor quits. The toolbar's stop button and quitting can be called off; Unity's own stop button and a script reload cannot, so
    /// there it is save or discard.
    /// </summary>
    internal sealed class ViewerExitGuard : IDisposable
    {
        private const string DialogTitle = "Procedural Animation Viewer";

        private readonly ViewerDocuments _documents;
        /// <summary>The question was answered: the exit under way does not ask again.</summary>
        private bool _answered;

        internal ViewerExitGuard(ViewerDocuments documents)
        {
            _documents = documents;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            EditorApplication.wantsToQuit += ConfirmStop;
            AssemblyReloadEvents.beforeAssemblyReload += SaveOrDiscard;
        }

        public void Dispose()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.wantsToQuit -= ConfirmStop;
            AssemblyReloadEvents.beforeAssemblyReload -= SaveOrDiscard;
        }

        private void HandlePlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                SaveOrDiscard();
            }
        }

        /// <summary>Whether the viewer may stop: everything is saved, or the answer was to save it or drop it (not to cancel).</summary>
        internal bool ConfirmStop()
        {
            if (!Asks(out string unsaved))
            {
                return true;
            }

            int answer = EditorUtility.DisplayDialogComplex(DialogTitle, $"Not saved: {unsaved}.", "Save", "Cancel", "Discard");
            if (answer == 1 || (answer == 0 && !_documents.SaveAll()))
            {
                return false;
            }

            _answered = true;
            return true;
        }

        private void SaveOrDiscard()
        {
            if (Asks(out string unsaved) && EditorUtility.DisplayDialog(DialogTitle, $"Not saved: {unsaved}.", "Save", "Discard"))
            {
                _documents.SaveAll();
            }

            _answered = true;
        }

        private bool Asks(out string unsaved)
        {
            unsaved = _answered || UnityEngine.Application.isBatchMode ? null : _documents.Unsaved();
            return unsaved != null;
        }
    }
}
