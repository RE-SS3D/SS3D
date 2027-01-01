#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: opens the page window when the server opens an editor for this player
    /// (<see cref="NetworkedCanvas.EditorOpened"/>). Done or Escape saves every side's edits and closes once the
    /// server takes them; a refusal keeps the window open with the reason and a way to discard. The page going away
    /// or the player walking off closes it without saving. While open it holds <see cref="InputContext.MachineUI"/>, so the
    /// world doesn't take clicks or movement. One window at a time.
    /// </summary>
    [ProcessScoped("paper editor UI host built once per process")]
    public sealed class PaperEditorController : MonoBehaviour
    {
        private const float CloseDistance = 2.5f;

        private static PaperEditorController Instance;

        private PaperEditorView _view;
        private bool _saving;
        private IInputHandle _inputHandle;

        /// <summary>The canvas the page window is open on, if any.</summary>
        public static NetworkedCanvas OpenCanvas => Instance != null && Instance._view != null ? Instance._view.Canvas : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (Instance != null)
            {
                return;
            }

            GameObject host = new(nameof(PaperEditorController));
            SessionScope.KeepAcrossScenes(host, typeof(PaperEditorController));
            Instance = host.AddComponent<PaperEditorController>();
        }

        private void OnEnable()
        {
            NetworkedCanvas.EditorOpened += HandleEditorOpened;
            NetworkedCanvas.CommitAccepted += HandleCommitAccepted;
            NetworkedCanvas.CommitRefused += HandleCommitRefused;
        }

        private void OnDisable()
        {
            NetworkedCanvas.EditorOpened -= HandleEditorOpened;
            NetworkedCanvas.CommitAccepted -= HandleCommitAccepted;
            NetworkedCanvas.CommitRefused -= HandleCommitRefused;
            Close(sendClose: false);
        }

        private void HandleEditorOpened(NetworkedCanvas canvas, CanvasEditorContext context)
        {
            Close(sendClose: _view != null && _view.Canvas != canvas);
            if (!SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Diegetic, out var layer))
            {
                return;
            }

            _view = new PaperEditorView(canvas, context);
            _view.DoneRequested += SaveAndClose;
            _view.CloseRequested += () => Close(sendClose: true);
            canvas.SideChanged += HandleSideChanged;
            _view.Attach(layer);
            if (SubSystems.TryGet(out InputSubSystem input))
            {
                _inputHandle ??= input.PushContext(InputContext.MachineUI);
            }
        }

        /// <summary>Saves every side's edits; the window closes when the server takes them (or at once if there are none).</summary>
        private void SaveAndClose()
        {
            if (_view == null || _saving)
            {
                return;
            }

            IReadOnlyList<CanvasOp>[] drafts = _view.CollectDrafts();
            bool any = false;
            foreach (IReadOnlyList<CanvasOp> draft in drafts)
            {
                any |= draft.Count > 0;
            }

            if (!any)
            {
                Close(sendClose: true);
                return;
            }

            _saving = true;
            _view.ShowSaving();
            _view.Canvas.Commit(drafts);
        }

        private void HandleCommitAccepted(NetworkedCanvas canvas)
        {
            if (_view != null && _view.Canvas == canvas && _saving)
            {
                Close(sendClose: true);
            }
        }

        private void HandleCommitRefused(NetworkedCanvas canvas, string reason)
        {
            if (_view != null && _view.Canvas == canvas && _saving)
            {
                _saving = false;
                _view.ShowRefusal(reason);
            }
        }

        private void HandleSideChanged(int side) => _view?.RefreshCommitted(side);

        private void Update()
        {
            if (_view == null)
            {
                return;
            }

            if (_view.Canvas == null)
            {
                Close(sendClose: false);
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_view.CanEdit)
                {
                    SaveAndClose();
                }
                else
                {
                    Close(sendClose: true);
                }

                return;
            }

            Camera camera = Camera.main;
            if (camera != null && Vector3.Distance(camera.transform.position, _view.Canvas.transform.position) > CloseDistance + 6f)
            {
                Close(sendClose: true);
            }
        }

        private void Close(bool sendClose)
        {
            if (_view == null)
            {
                return;
            }

            if (_view.Canvas != null)
            {
                _view.Canvas.SideChanged -= HandleSideChanged;
                if (sendClose)
                {
                    _view.Canvas.CloseEditor();
                }
            }

            _view.Detach();
            _view = null;
            _saving = false;
            _inputHandle?.Dispose();
            _inputHandle = null;
        }
    }
}
