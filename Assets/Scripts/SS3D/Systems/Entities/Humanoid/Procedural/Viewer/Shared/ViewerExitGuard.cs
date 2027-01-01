using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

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
        private const int FramesToExit = 2;

        private readonly ViewerDocuments _documents;

        /// <summary>
        /// When the question was last answered: the exit it was about, which comes within a frame or two, does not ask again. A quit
        /// that something else then calls off (an unsaved scene) leaves the viewer running, and the next exit asks as before.
        /// </summary>
        private int _answeredFrame = -FramesToExit - 1;

        internal ViewerExitGuard(ViewerDocuments documents)
        {
            _documents = documents;
            EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
            EditorApplication.wantsToQuit += ConfirmStop;
            EditorApplication.quitting += HandleQuit;
            AssemblyReloadEvents.beforeAssemblyReload += HandleReload;
        }

        public void Dispose()
        {
            EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
            EditorApplication.wantsToQuit -= ConfirmStop;
            EditorApplication.quitting -= HandleQuit;
            AssemblyReloadEvents.beforeAssemblyReload -= HandleReload;
        }

        /// <summary>
        /// A reload takes the documents before the viewer is destroyed, so they close here: a discarded edit of a shared asset would
        /// otherwise stay in the loaded asset, and the project's next save would write it.
        /// </summary>
        internal void HandleReload()
        {
            SaveOrDiscard();
            _documents.Close();
        }

        /// <summary>The Editor saves the project before it destroys the viewer, so a discarded edit is taken back first.</summary>
        internal void HandleQuit()
        {
            _documents.Close();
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

            _answeredFrame = Time.frameCount;
            return true;
        }

        private void SaveOrDiscard()
        {
            if (Asks(out string unsaved) && EditorUtility.DisplayDialog(DialogTitle, $"Not saved: {unsaved}.", "Save", "Discard"))
            {
                SaveWhatCanBe();
            }

            _answeredFrame = Time.frameCount;
        }

        /// <summary>Saves before an exit that cannot be called off: what could not be saved is lost with the panel, so the console says why.</summary>
        internal void SaveWhatCanBe()
        {
            _documents.SaveAll(out List<string> failed);
            foreach (string reason in failed)
            {
                UnityEngine.Debug.LogError($"[ProceduralAnimationViewer] Not saved: {reason}");
            }
        }

        private bool Asks(out string unsaved)
        {
            unsaved = Time.frameCount - _answeredFrame <= FramesToExit || Application.isBatchMode ? null : _documents.Unsaved();
            return unsaved != null;
        }
    }
}
