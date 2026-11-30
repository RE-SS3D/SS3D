using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: opens the page window when the server opens an editor for this player
    /// (<see cref="NetworkedCanvas.EditorOpened"/>), sends its Confirms, and closes it on Close, Escape, the page
    /// going away or the player walking off. While open it holds <see cref="InputContext.MachineUI"/>, so the
    /// world doesn't take clicks or movement. One window at a time.
    /// </summary>
    public sealed class PaperEditorController : MonoBehaviour
    {
        private const float CloseDistance = 2.5f;

        private static PaperEditorController _instance;

        private PaperEditorView _view;
        private int _pendingSide = -1;
        private IInputHandle _inputHandle;

        /// <summary>The canvas the page window is open on, if any.</summary>
        public static NetworkedCanvas OpenCanvas => _instance != null && _instance._view != null ? _instance._view.Canvas : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_instance != null)
            {
                return;
            }

            GameObject host = new(nameof(PaperEditorController));
            DontDestroyOnLoad(host);
            _instance = host.AddComponent<PaperEditorController>();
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
            if (!SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Modal, out var layer))
            {
                return;
            }

            _view = new PaperEditorView(canvas, context);
            _view.ConfirmRequested += HandleConfirm;
            _view.CloseRequested += () => Close(sendClose: true);
            canvas.SideChanged += HandleSideChanged;
            _view.Attach(layer);
            if (SubSystems.TryGet(out InputSubSystem input))
            {
                _inputHandle ??= input.PushContext(InputContext.MachineUI);
            }
        }

        private void HandleConfirm(int side, IReadOnlyList<CanvasOp> draft)
        {
            if (_view == null)
            {
                return;
            }

            _pendingSide = side;
            _view.Canvas.Commit(side, draft);
        }

        private void HandleCommitAccepted(NetworkedCanvas canvas)
        {
            if (_view != null && _view.Canvas == canvas)
            {
                _view.ClearDrafts(_pendingSide);
                _pendingSide = -1;
            }
        }

        private void HandleCommitRefused(NetworkedCanvas canvas, string reason)
        {
            if (_view != null && _view.Canvas == canvas)
            {
                _view.ShowRefusal(reason);
                _pendingSide = -1;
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
                Close(sendClose: true);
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
            _pendingSide = -1;
            _inputHandle?.Dispose();
            _inputHandle = null;
        }
    }
}
