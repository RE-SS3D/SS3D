using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Comms;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Screens;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Catalog;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// Client host of the admin inspector (Documents/architecture/2026-12_admin-inspector.md, Phase 2) on the shell's Hud
    /// layer. While the local player is an Administrator it arms Ctrl+Shift+click (<see cref="InspectClickInput"/>): with the
    /// chord held the world's left click is held back, and a click opens the panel by the mouse on the topmost thing, with
    /// the Here chips for what else is there. It holds the thing's outline, keeps a back history for links and chips, and
    /// passes edits, undos and tabs to <see cref="AdminInspectorSubSystem"/>, which re-checks all of them. Escape leaves a
    /// field first, then closes the panel instead of opening the menu.
    /// </summary>
    [ProcessScoped("UI host built once per process")]
    public sealed class AdminInspectorUiSubSystem : SubSystem
    {
        private const string LeftButtonPath = "<Mouse>/leftButton";

        private readonly InspectHistory _history = new();
        private List<HereChip> _here = new();
        private AdminInspectorAssetCatalog _catalog;
        private bool _catalogFailed;
        private AdminInspectorView _view;
        private AdminInspectorSubSystem _inspector;
        private InputSubSystem _input;
        private SelectionSubSystem _selection;
        /// <summary>The inspected tile's red square (Decision 9), drawn as the map editor draws a refused cell.</summary>
        private MapEditorSelectionOverlay _tileOutline;
        private IInputHandle _clickHeld;
        private IInputHandle _menuKeyHeld;
        private InspectTarget _target;
        private InspectTarget _previous;
        private InspectTab _tab;
        private bool _awaiting;
        private bool _open;

        /// <summary>The panel, once built; for automation.</summary>
        public AdminInspectorView View => _view;

        /// <summary>The panel is open (on a target, or on one that has gone).</summary>
        public bool IsOpen => _open;

        /// <summary>What the panel shows or asked for.</summary>
        public InspectTarget Target => _target;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            if (SubSystems.TryGet(out AdminInspectorUiSubSystem _))
            {
                return;
            }

            GameObject host = new(nameof(AdminInspectorUiSubSystem));
            SessionScope.KeepAcrossScenes(host, typeof(AdminInspectorUiSubSystem));
            host.AddComponent<AdminInspectorUiSubSystem>();
        }

        protected override void OnDestroyed()
        {
            CloseLocal();
            _tileOutline?.Dispose();
            _tileOutline = null;
            BindInspector(null);
            InspectClickInput.Armed = false;
            HoldClick(false);
            _view?.Detach();
            base.OnDestroyed();
        }

        /// <summary>Opens the panel on <paramref name="target"/> as a click would, without the Here chips; for automation.</summary>
        public void Open(InspectTarget target, Vector2 screenPosition)
        {
            if (!EnsureView() || BindInspector(FindInspector()) == null)
            {
                return;
            }

            _here = new List<HereChip>();
            _history.Clear();
            Show(target, screenPosition, true, false);
        }

        public void Close()
        {
            if (_open && _inspector != null)
            {
                _inspector.Close();
            }

            CloseLocal();
        }

        private void Update()
        {
            if (_input == null)
            {
                SubSystems.TryGet(out _input);
            }

            AdminInspectorSubSystem inspector = BindInspector(FindInspector());
            bool admin = inspector != null && LocalChatRole.IsAdmin();
            InspectClickInput.Armed = admin && _input != null && !InputInterface.IsCapturingText
                && !_input.IsContextPushed(InputContext.MapEditor) && !_input.IsContextPushed(InputContext.Menu);
            HoldClick(InspectClickInput.IsClaimed());

            if (_open && !admin)
            {
                // Lost the role, or the hub went: the server has ended the session already.
                CloseLocal();
                return;
            }

            Mouse mouse = Mouse.current;
            if (InspectClickInput.IsClaimed() && mouse != null && mouse.leftButton.wasPressedThisFrame
                && !InputInterface.IsPointerOverInterface())
            {
                OpenAtMouse(mouse.position.ReadValue());
            }

            if (!_open || _view == null)
            {
                return;
            }

            _view.Tick();
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame && !_view.FieldFocused
                && _view.EscapeBlurFrame != Time.frameCount)
            {
                Close();
            }
        }

        private void OpenAtMouse(Vector2 screenPosition)
        {
            if (!EnsureView())
            {
                return;
            }

            if (_selection == null)
            {
                SubSystems.TryGet(out _selection);
            }

            Camera camera = PlayerCamera();
            Selectable top = _selection != null ? _selection.GetCurrentSelectable() : null;
            if (camera == null)
            {
                return;
            }

            _here = InspectHere.Build(top, camera.ScreenPointToRay(screenPosition));
            if (_here.Count == 0)
            {
                return;
            }

            _history.Clear();
            Show(_here[0].Target, screenPosition, true, false);
        }

        private void Show(InspectTarget target, Vector2 screenPosition, bool atMouse, bool remember)
        {
            if (_inspector == null)
            {
                return;
            }

            if (remember && _open)
            {
                _history.Push(_target);
            }

            _previous = _open ? _target : default;
            _target = target;
            _tab = InspectTab.Overview;
            _awaiting = true;
            _open = true;
            (string name, string icon) = Describe(target);
            if (atMouse)
            {
                _view.OpenAt(screenPosition, name, icon);
            }
            else
            {
                _view.Retarget(name, icon);
            }

            _view.SetHere(_here, target);
            _view.SetCanGoBack(_history.CanGoBack);
            HoldMenuKey(true);
            Outline(target);
            _inspector.Open(target);
        }

        private void CloseLocal()
        {
            _open = false;
            _awaiting = false;
            _target = default;
            _history.Clear();
            _here = new List<HereChip>();
            _view?.Hide();
            HoldMenuKey(false);
            Outline(default);
        }

        // ---- Network events ----

        private void HandleSnapshot()
        {
            if (!_open || _inspector == null || !_inspector.HasCurrent)
            {
                return;
            }

            InspectSnapshot snapshot = _inspector.Current;
            bool ours = snapshot.Target.Equals(_target) || (_awaiting && !snapshot.Target.Equals(_previous));
            if (!ours || snapshot.Tab != _tab)
            {
                // A late answer for what the panel showed before, or for the tab it left.
                return;
            }

            if (!snapshot.Target.Equals(_target))
            {
                // The server climbed to the thing's root.
                _target = snapshot.Target;
                Outline(_target);
                _view.SetHere(_here, _target);
            }

            _awaiting = false;
            _view.Render(snapshot);
        }

        private void HandleRefused(InspectRefusal reason, string detail)
        {
            if (!_open)
            {
                return;
            }

            if (reason == InspectRefusal.NotAdmin)
            {
                CloseLocal();
                return;
            }

            if (reason == InspectRefusal.NoSuchTarget && _awaiting)
            {
                _awaiting = false;
                _view.ShowGone(detail);
                Outline(default);
                return;
            }

            // Put back whatever the refused edit changed on the panel: redraw from the last snapshot the server sent.
            _view.ShowLine(detail, true);
            _view.ForgetBuilt();
            HandleRedraw();
        }

        private void HandleClosed(string reason)
        {
            if (!_open)
            {
                return;
            }

            _awaiting = false;
            _view.ShowGone(reason);
            Outline(default);
        }

        // ---- View events ----

        private void HandleBack()
        {
            if (_history.TryPop(out InspectTarget target))
            {
                Show(target, default, false, false);
            }
        }

        private void HandleTab(InspectTab tab)
        {
            _tab = tab;
            if (_inspector != null)
            {
                _inspector.SetTab(tab);
            }
        }

        private void HandleTarget(InspectTarget target)
        {
            if (!target.Equals(_target) && _inspector != null)
            {
                Show(target, default, false, true);
            }
        }

        private void HandleEdit(string key, InspectValue value)
        {
            if (_open && _inspector != null)
            {
                _inspector.Edit(key, value);
            }
        }

        private void HandleUndo(int entryId)
        {
            if (_open && _inspector != null)
            {
                _inspector.Undo(entryId);
            }
        }

        private void HandleRedraw()
        {
            if (_open && _inspector != null && _inspector.HasCurrent && _inspector.Current.Target.Equals(_target)
                && _inspector.Current.Tab == _tab)
            {
                _view.Render(_inspector.Current);
            }
        }

        // ---- Binding ----

        private static AdminInspectorSubSystem FindInspector() =>
            SubSystems.TryGet(out AdminInspectorSubSystem inspector) && inspector != null && inspector.IsClientInitialized ? inspector : null;

        /// <summary>Subscribes to <paramref name="inspector"/> (the hub can be respawned); returns the bound one.</summary>
        private AdminInspectorSubSystem BindInspector(AdminInspectorSubSystem inspector)
        {
            if (_inspector == inspector)
            {
                return _inspector;
            }

            if (_inspector != null)
            {
                _inspector.SnapshotReceived -= HandleSnapshot;
                _inspector.RequestRefused -= HandleRefused;
                _inspector.SessionClosed -= HandleClosed;
            }

            _inspector = inspector;
            if (_inspector != null)
            {
                _inspector.SnapshotReceived += HandleSnapshot;
                _inspector.RequestRefused += HandleRefused;
                _inspector.SessionClosed += HandleClosed;
            }

            return _inspector;
        }

        private static Camera PlayerCamera()
        {
            Actor playerCamera = SubSystems.TryGet(out CameraSubSystem cameras) ? cameras.PlayerCamera : null;
            Camera camera = playerCamera != null ? playerCamera.GetComponent<Camera>() : null;
            return camera != null ? camera : Camera.main;
        }

        /// <summary>A name and icon for the header until the snapshot comes, from what the client has spawned.</summary>
        private (string Name, string Icon) Describe(InspectTarget target)
        {
            foreach (HereChip chip in _here)
            {
                if (chip.Target.Equals(target))
                {
                    return (chip.Name, chip.Icon);
                }
            }

            if (target.Kind == InspectTargetKind.Tile)
            {
                return (TileInspectorKind.NameOf(target.Tile), "hatch");
            }

            NetworkObject found = ClientObject(target);
            return found != null ? (InspectHere.NameOf(found.gameObject), "cube") : ("…", "cube");
        }

        private static NetworkObject ClientObject(InspectTarget target)
        {
            if (target.Kind != InspectTargetKind.Object || InstanceFinder.ClientManager == null)
            {
                return null;
            }

            return InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(target.ObjectId, out NetworkObject found) ? found : null;
        }

        /// <summary>Holds the red outline on what the panel shows (Decision 9), a red square on a tile; default lets go.</summary>
        private void Outline(InspectTarget target)
        {
            NetworkObject found = ClientObject(target);
            InteractionOutlineView.SetInspected(found != null ? found.GetComponentInChildren<Selectable>() : null);
            if (target.Kind == InspectTargetKind.Tile)
            {
                _tileOutline ??= new MapEditorSelectionOverlay();
                _tileOutline.ShowPreview(new Vector2Int[] { target.Tile.Grid }, MapEditorSelectionOverlay.PreviewStyle.Inspected);
            }
            else
            {
                _tileOutline?.ClearPreview();
            }
        }

        /// <summary>While the chord is claimed, the world's left click (interact, swap minds…) is held back.</summary>
        private void HoldClick(bool hold)
        {
            if (hold && _clickHeld == null && _input != null)
            {
                _clickHeld = _input.SuppressBinding(LeftButtonPath);
            }
            else if (!hold && _clickHeld != null)
            {
                _clickHeld.Dispose();
                _clickHeld = null;
            }
        }

        // Escape closes the open panel; without this the same press would also open the Escape menu.
        private void HoldMenuKey(bool hold)
        {
            if (hold && _menuKeyHeld == null && _input != null)
            {
                _menuKeyHeld = _input.SuppressAction(_input.Inputs.Other.ToggleMenu);
            }
            else if (!hold && _menuKeyHeld != null)
            {
                _menuKeyHeld.Dispose();
                _menuKeyHeld = null;
            }
        }

        private bool EnsureView()
        {
            if (_view != null && _view.IsAttached)
            {
                return true;
            }

            if (_catalogFailed)
            {
                return false;
            }

            if (_catalog == null && !UiCatalogRuntimeLoader.TryLoad(AdminInspectorAssetPaths.ResourcesCatalogName,
                    AdminInspectorAssetPaths.RebuildMenuPath, this, out _catalog))
            {
                _catalogFailed = true;
                return false;
            }

            if (!SubSystems.TryGet(out UiShellSubSystem shell) || !shell.TryGetLayer(UiLayer.Hud, out VisualElement layer))
            {
                return false;
            }

            // Pointer over the panel counts as UI, so a click on it never reaches the world.
            InputInterface.RegisterDocument(shell.Document);
            _view = new AdminInspectorView();
            _view.Attach(layer, _catalog);
            _view.CloseRequested += Close;
            _view.BackRequested += HandleBack;
            _view.TabRequested += HandleTab;
            _view.TargetRequested += HandleTarget;
            _view.EditRequested += HandleEdit;
            _view.UndoRequested += HandleUndo;
            _view.FilterChanged += HandleRedraw;
            return true;
        }
    }
}
