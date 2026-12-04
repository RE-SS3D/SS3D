using Coimbra.Services.Events;
using Cysharp.Threading.Tasks;
using Coimbra.Services.PlayerLoopEvents;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Logging;
using SS3D.Rendering.URP;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.Systems.Screens;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.MapEditor.Persistence;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UserPermissionsChangedEvent = SS3D.Permissions.Events.UserPermissionsChangedEvent;
using RoundStateUpdated = SS3D.Systems.Rounds.Events.RoundStateUpdated;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Full-screen in-game map editor replacing the legacy TileMap Creator UI.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class MapEditorSubSystem : NetworkSubSystem, IMapEditorHost
    {
        [SerializeField] private UIDocument _document;
        [SerializeField] private StyleSheet _styleSheet;
        [SerializeField] private MapEditorCatalogSo _catalogAsset;
        [SerializeField] private MapEditorIconsSo _icons;
        [SerializeField] private ConstructionHologramManager _hologramManager;

        private readonly MapEditorViewModel _viewModel = new();
        private MapEditorSelectTool _selectTool;
        private MapEditorGameplayHud _gameplayHud;
        private readonly MapEditorCatalog _catalog = new();
        private readonly MapEditorSession _session = new();
        private readonly MapEditorCommandService _commandService = new();
        private readonly MapEditorRateLimiter _rateLimiter = new();
        private readonly MapEditorLighting _lighting = new();
        private readonly MapEditorAreaOverlay _areaOverlay = new();

        private MapEditorView _view;
        private IMapEditorPersistence _persistence;
        private InputSubSystem _inputSystem;
        private Controls.TileCreatorActions _controls;
        private ExamineSubSystem _examine;
        private TileSubSystem _tileSystem;
        private CameraFollow _cameraFollow;
        private Camera _playerCamera;
        private IInputHandle _mapEditorHandle;
        private VisualElement _overlayRoot;
        private bool _active;
        /// <summary>Toggle pressed; waiting for the server to grant or refuse the open.</summary>
        private bool _awaitingOpenGrant;
        private bool _lastTabRestored;
        /// <summary>OnStart finished; OnDestroyed may run first when a scene unloads mid-load.</summary>
        private bool _started;
        /// <summary>Unscaled time at which the pending Map Check runs after an edit; negative when none is pending.</summary>
        private float _validationDueTime = -1f;
        /// <summary>Quiet period after an edit before re-validating, so drags and bursts of edits trigger one check.</summary>
        private const float ValidationDebounceSeconds = 0.4f;
        private bool _mouseOverUI;
        private bool _documentRegistered;
        private float _toastTimer;
        private Vector3? _moveSource;
        private string _moveAssetName;
        private Direction _moveDirection;
        private bool _moveIsItem;
        /// <summary>Last map name successfully saved or loaded this session — target for Ctrl+S.</summary>
        private string _lastQuickSaveName;

        /// <summary>Fired after the editor opens (Main HUD listens to suppress chrome).</summary>
        public event Action EditorOpened;

        /// <summary>Fired after the editor closes.</summary>
        public event Action EditorClosed;

        public bool IsActive => _active;
        public bool HasUnsavedChanges => _commandService.HasUnsavedChanges;
        public long EditRevision => _commandService.Revision;
        public string EditingTemplateName { get; private set; }
        private PersistenceSubSystem _templatePersistence;

        private void TemplateSaved(string name)
        {
            EditingTemplateName = name;
            _commandService.MarkSaved();
        }

        private void TemplateLoaded(string name)
        {
            EditingTemplateName = name;
            _commandService.ClearHistory();
            _inspectedRooms.Clear();
        }

        /// <summary>
        /// Live pointer-over-UI via <see cref="InputInterface"/> (registered UITK + uGUI).
        /// Cached <see cref="_mouseOverUI"/> is only for the CSS hover class.
        /// </summary>
        public bool MouseOverUI => _active && InputInterface.IsPointerOverInterface();

        public bool IsOrbiting => _session.IsOrbiting;

        /// <summary>A right click that didn't drag (a drag pans the camera): deletes on the open sub-tab, lets go of a selection.</summary>
        public bool RightClicked => _session.RightClicked;

        /// <summary>The right press cancelled something: its release must not delete or let go as well.</summary>
        public void ConsumeRightPress() => _session.ConsumeRightPress();

        /// <summary>True for the Delete tool, which erases whatever the open sub-tab's delete scope covers.</summary>
        public bool IsDeleting => _viewModel.CurrentTool == MapEditorTool.Delete;
        public MapEditorTool CurrentTool => _viewModel.CurrentTool;

        /// <summary>Settings › Auto Subfloor: place commands ask the server to lay a subfloor where one is missing.</summary>
        public bool AutoSubfloor => _viewModel.AutoSubfloor;

        /// <summary>Upper › Floor Paint is open: <see cref="MapEditorFloorPainter"/> takes the input, not the ghosts.</summary>
        public bool IsFloorPaintCategory => _viewModel.IsFloorPaintCategory;

        private MapEditorFloorPainter _floorPainterInstance;
        private MapEditorFloorPainter FloorPainter => _floorPainterInstance ??= new MapEditorFloorPainter(this);

        /// <summary>Upper › Wall Panels is open: <see cref="MapEditorWallPanelPainter"/> takes the input, not the ghosts.</summary>
        public bool IsWallPanelCategory => _viewModel.IsWallPanelCategory;

        private MapEditorWallPanelPainter _wallPanelPainterInstance;
        private MapEditorWallPanelPainter WallPanelPainter => _wallPanelPainterInstance ??= new MapEditorWallPanelPainter(this);

        /// <summary>Dropper on Wall Panels: hold the picked face's kind and go back to panelling.</summary>
        public void PickWallPanel(Construction.WallPanelKind kind)
        {
            // Dual-grid walls draw every metal shade as one steel panel; the palette there only offers Metal and Wood.
            bool experimentalWalls = SubSystems.TryGet(out TileSubSystem tiles) && tiles.HasMapTag(ExperimentalWallRules.MapTag);
            if (kind != Construction.WallPanelKind.None && !MapEditorWallPanelCatalog.AllowedOn(kind, experimentalWalls))
                kind = Construction.WallPanelKind.Metal;

            if (kind == Construction.WallPanelKind.None
                || !_catalog.TryGetEntry(MapEditorWallPanelCatalog.Encode(kind), out MapEditorCatalogEntry entry))
            {
                ShowLocalToast("That face has no panelling");
                return;
            }

            SelectAsset(entry, null);
            OnToolSelected(MapEditorTool.Edit);
        }

        /// <summary>Dropper on Floor Paint: hold the picked square's colour and go back to painting.</summary>
        public void PickFloorPaintColor(int paletteIndex)
        {
            if (!FloorVisuals.FloorPaint.IsPaint(paletteIndex)
                || !_catalog.TryGetEntry(MapEditorFloorPaintCatalog.Encode(paletteIndex), out MapEditorCatalogEntry entry))
            {
                ShowLocalToast("That square isn't painted");
                return;
            }

            SelectAsset(entry, null);
            OnToolSelected(MapEditorTool.Edit);
        }
        public bool IsRoomCategory => _viewModel.IsRoomCategory;
        public MapEditorMode CurrentMode => _viewModel.CurrentMode;
        public MapEditorSubcategory CurrentSubcategory => _viewModel.CurrentSubcategory;

        /// <summary>The library slot picked, which stays picked under the Delete tool; null when none.</summary>
        public string SelectedAssetName => _viewModel.SelectedEntry?.AssetName;

        /// <summary>Client-local toast (placement blocked, delete miss, etc.).</summary>
        public void ShowLocalToast(string message)
        {
            if (string.IsNullOrEmpty(message))
                return;

            _viewModel.ShowToast(message);
            _toastTimer = 1.6f;
        }

        public void SetPlacementHint(string hint)
        {
            if (_viewModel.SelectedObjectHint == hint)
                return;

            _viewModel.SelectedObjectHint = hint;
            // Hover feedback changes often; update the hint bar only, not the whole chrome.
            _view?.RefreshHint();
        }

        /// <summary>Drop a transient hover message and show the tool/asset default hint again.</summary>
        public void RestoreDefaultPlacementHint()
        {
            string previous = _viewModel.SelectedObjectHint;
            _viewModel.RefreshHint();
            if (_viewModel.SelectedObjectHint != previous)
                _view?.RefreshHint();
        }
        public Camera PickCamera => _playerCamera != null ? _playerCamera : Camera.main;

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_document == null)
                _document = GetComponent<UIDocument>();
        }

        protected override void OnStart()
        {
            base.OnStart();
            _inputSystem = SubSystems.Get<InputSubSystem>();
            _tileSystem = SubSystems.Get<TileSubSystem>();
            _controls = _inputSystem.Inputs.TileCreator;
            _persistence = new MapEditorLocalPersistence(_tileSystem);
            _templatePersistence = SubSystems.Get<PersistenceSubSystem>();
            _templatePersistence.StationTemplateSaved += TemplateSaved;
            _templatePersistence.StationTemplateLoaded += TemplateLoaded;
            _gameplayHud = new MapEditorGameplayHud(transform);

            // TileCreator.ToggleMenu is always enabled by the Global context.
            _controls.ToggleMenu.performed += HandleToggleMenu;
            EnsureCommandServiceBound();

            ResolvePlayerCamera();
            _started = true;
        }

        /// <summary>
        /// Forgets the template identity and edit history once the station they belong to is gone
        /// (round stop unloads it), so the next round's map doesn't inherit stale unsaved changes.
        /// </summary>
        [Server]
        public void ResetAuthoringState()
        {
            EditingTemplateName = null;
            _commandService.ClearHistory();
            _inspectedRooms.Clear();
        }

        private void ResolvePlayerCamera()
        {
            if (SubSystems.TryGet(out CameraSubSystem cameraSystem) && cameraSystem.PlayerCamera != null)
                _playerCamera = cameraSystem.PlayerCamera.GetComponent<Camera>();

            if (_playerCamera == null)
                _playerCamera = Camera.main;

            if (_playerCamera != null)
                _cameraFollow = _playerCamera.GetComponent<CameraFollow>();
        }

        private void EnsureCommandServiceBound()
        {
            if (!IsServerInitialized || _tileSystem?.CurrentMap == null || _tileSystem.Loader == null)
                return;

            _commandService.Bind(
                _tileSystem.CurrentMap,
                _tileSystem.Loader,
                new ConstructionService(_tileSystem.CurrentMap, _tileSystem.QueryService),
                () => _tileSystem.RequestFloorVisualsSync(),
                _tileSystem.SpawnPoints,
                () => MapMarkerEditorView.RefreshAll(),
                _tileSystem.GasMarkers,
                SubSystems.GetOrNull<AreaSubSystem>() is { } areas ? new MapEditorRooms(areas, _tileSystem.CurrentMap) : null);
        }

        // Taken on enable and let go on disable. AddHandle keeps a handle until destroy, and a scene NetworkObject is
        // disabled and enabled again as it spawns, so every tick (undo, Q / E, the wheel, V) used to run twice.
        private readonly List<EventHandle> _enabledHandles = new(3);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            _enabledHandles.RemoveListenersAndClear();
            _enabledHandles.Add(UpdateEvent.AddListener(HandleUpdate));
            _enabledHandles.Add(UserPermissionsChangedEvent.AddListener(HandleUserPermissionsChanged));
            _enabledHandles.Add(RoundStateUpdated.AddListener(HandleSystemsRoundState));
        }

        protected override void OnDisabled()
        {
            _enabledHandles.RemoveListenersAndClear();
            base.OnDisabled();
        }

        protected override void OnDestroyed()
        {
            if (_templatePersistence != null)
            {
                _templatePersistence.StationTemplateSaved -= TemplateSaved;
                _templatePersistence.StationTemplateLoaded -= TemplateLoaded;
            }
            // OnStart may not have run when the scene unloads mid-load (a client disconnecting).
            if (_started)
                _controls.ToggleMenu.performed -= HandleToggleMenu;
            SetGameplayInputBlocked(false);
            _lighting.Restore();
            _gameplayHud?.SetVisible(true);
            _mapEditorHandle?.Dispose();
            _mapEditorHandle = null;
            _areaOverlay.Dispose();
            _selectTool?.Dispose();
            _systemsViewClient.Dispose();
            TeardownView();
            UnregisterDocument();
            if (_document != null)
                _document.enabled = false;
            if (_active)
            {
                _active = false;
                // Static render suppression would survive a scene unload; never leave it latched.
                ApplyEditorVisualSuppression(false);
                EditorClosed?.Invoke();
            }

            base.OnDestroyed();
        }

        private void BuildView()
        {
            if (_document == null || _document.rootVisualElement == null)
                return;

            _document.rootVisualElement.pickingMode = PickingMode.Ignore;

            _overlayRoot = _document.rootVisualElement.Q<VisualElement>("overlay-root") ??
                           _document.rootVisualElement;
            _overlayRoot.pickingMode = PickingMode.Ignore;

            _view = new MapEditorView(_styleSheet, _icons, _viewModel, _catalog, _tileSystem.Loader);
            _view.Build(_overlayRoot);
            WireViewEvents();
            RebuildCatalog();
            RegisterDocument();
        }

        private void RegisterDocument()
        {
            if (_documentRegistered || _document == null)
                return;

            InputInterface.RegisterDocument(_document);
            _documentRegistered = true;
        }

        private void UnregisterDocument()
        {
            if (!_documentRegistered || _document == null)
                return;

            InputInterface.UnregisterDocument(_document);
            _documentRegistered = false;
        }

        private void WireViewEvents()
        {
            BindSystemsTraceView(true);
            _view.ValidationLocateRequested += OnValidationLocateRequested;
            _view.ValidationShowInPaletteRequested += OnValidationShowInPaletteRequested;
            _view.ToolSelected += OnToolSelected;
            _view.AreaApplyRequested += OnAreaApplyRequested;
            _view.GasMarkerApplyRequested += OnGasMarkerApplyRequested;
            _view.RoomPaletteSelected += OnRoomPaletteSelected;
            _view.UndoRequested += OnUndoRequested;
            _view.RedoRequested += OnRedoRequested;
            _view.SaveAsRequested += OnSaveAsRequested;
            _view.ExportRequested += OnExportRequested;
            _view.OpenMapsFolderRequested += OnOpenMapsFolderRequested;
            _view.LoadMapRequested += OnLoadMapRequested;
            _view.DeleteMapRequested += OnDeleteMapRequested;
            _view.NewMapRequested += OnNewMapRequested;
            _view.MapListRefreshRequested += RefreshMapList;
            _view.ResetViewRequested += OnResetViewRequested;
            _view.ShowUIRequested += OnShowUiRequested;
            _view.DebugOverlayChanged += OnDebugOverlayChanged;
            _view.AlwaysPowerLightsChanged += OnAlwaysPowerLightsChanged;
            _view.InvincibleChanged += OnInvincibleChanged;
            _view.CameraSettingsChanged += OnCameraSettingsChanged;
            _view.CameraRotateRequested += OnCameraRotateRequested;
            _view.CameraZoomRequested += OnCameraZoomRequested;
            _view.LayerCategoryVisibilityChanged += OnLayerCategoryVisibilityChanged;
            _view.SystemsViewSelected += OnSystemsViewSelected;
            _view.ModeSelected += OnModeSelected;
            _view.SubcategorySelected += OnSubcategorySelected;
            _view.SearchChanged += OnSearchChanged;
            _view.AssetSelected += OnPaletteEntryPicked;
            _view.OpenSubTabRequested += OpenSubTab;
        }

        private void RebuildCatalog()
        {
            if (_tileSystem?.Loader == null)
                return;

            _catalog.Build(_tileSystem.Loader.Assets, _catalogAsset);
            _viewModel.Catalog = _catalog;
            _viewModel.NotifyChanged();
        }

        private void HandleToggleMenu(InputAction.CallbackContext context)
        {
            if (_active)
            {
                _awaitingOpenGrant = false;
                SetActive(false);
            }
            else if (CanOpenEditor() && !_awaitingOpenGrant)
            {
                // The server decides who may build (admin, or anyone on -sandbox): the client can't
                // tell sandbox from its own command line, and opening first would hand a non-admin the
                // free camera and the underfloor view even though every edit is refused.
                _awaitingOpenGrant = true;
                RpcRequestOpen(LocalConnection);
            }
        }

        /// <summary>Shown when the server refuses to open the editor for this player.</summary>
        public const string OpenDeniedMessage = "The map editor is only available to admins on this server.";

        /// <summary>Client: the server refused to open the editor. Carries the player-facing reason.</summary>
        public event Action<string> OpenDenied;

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcRequestOpen(NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
            {
                TargetOpenDenied(conn);
                return;
            }

            TargetOpenGranted(conn);
        }

        [TargetRpc]
        private void TargetOpenGranted(NetworkConnection conn)
        {
            bool requested = _awaitingOpenGrant;
            _awaitingOpenGrant = false;
            if (requested && !_active && CanOpenEditor())
                SetActive(true);
        }

        /// <summary>Also closes an open editor, so a re-check after a demotion takes it away.</summary>
        [TargetRpc]
        private void TargetOpenDenied(NetworkConnection conn)
        {
            _awaitingOpenGrant = false;
            if (_active)
                SetActive(false);

            Log.Information(this, OpenDeniedMessage, Logs.Generic);
            OpenDenied?.Invoke(OpenDeniedMessage);
        }

        /// <summary>Re-asks the server while open, so losing admin closes the editor.</summary>
        private void HandleUserPermissionsChanged(ref EventContext context, in UserPermissionsChangedEvent e)
        {
            if (_active && IsClientInitialized)
                RpcRequestOpen(LocalConnection);
        }

        /// <summary>
        /// The editor takes over the in-world player camera, so it only opens while a round is
        /// running and the local player has a body. From the lobby or before a round starts there
        /// is no station to edit and the camera has nowhere sensible to be.
        /// </summary>
        private static bool CanOpenEditor()
        {
            if (!SubSystems.TryGet(out RoundSubSystem rounds) || rounds.CurrentRoundState != RoundState.Ongoing)
                return false;

            NetworkConnection local = InstanceFinder.ClientManager != null ? InstanceFinder.ClientManager.Connection : null;
            return local != null
                && SubSystems.TryGet(out EntitySubSystem entities)
                && entities.IsPlayerSpawned(local);
        }

        /// <summary>The first open of a session reopens the tab used last on this machine (creative-mode §2).</summary>
        private void RestoreLastTab()
        {
            if (_lastTabRestored)
                return;

            _lastTabRestored = true;
            _viewModel.OpenSubTab(MapEditorLastTab.Load(_viewModel.IsSubTabShown));
        }

        private void SetActive(bool active)
        {
            _active = active;

            if (active)
            {
                _viewModel.HideUI = false;
                EnableDocument();
                RebuildCatalog();
                RestoreLastTab();
                EnsureCommandServiceBound();
                _viewModel.EnsureLayerDefaults();
                MapEditorLayerVisibility.Activate();
                MapEditorLayerVisibility.Apply(_viewModel);

                _mapEditorHandle ??= _inputSystem.PushContext(InputContext.MapEditor);

                // Stop CameraFollow BEFORE taking the camera — its LateUpdateEvent still fires
                // while disabled unless it early-outs, and it was overwriting orbit every frame.
                SetGameplayInputBlocked(true);

                if (_playerCamera == null)
                    ResolvePlayerCamera();

                Vector3 entry = _playerCamera != null ? _playerCamera.transform.position : Vector3.zero;
                if (_session.IsActive)
                    _session.Exit();
                _session.Enter(_playerCamera, entry);

                _hologramManager.enabled = true;
                OnToolSelected(MapEditorTool.Edit);
                OnCameraSettingsChanged(_viewModel.CameraFov, _viewModel.CameraZoomSpeed, _viewModel.CameraRotationSpeed);
                _lighting.Apply();
                SetMouseOverUI(false);
                _gameplayHud.SetVisible(false);
                MapMarkerEditorView.EnsureExists().SetEditorOpen(true);
                ApplyEditorVisualSuppression(true);
                RefreshTileHostVisibility();
                EditorOpened?.Invoke();
                ReportEditorOpen(true);
                RpcRequestUndoState(LocalConnection);
                ApplySessionSettingsOnOpen();
                RequestValidation();
            }
            else
            {
                _gameplayHud.SetVisible(true);
                MapMarkerEditorView.EnsureExists().SetEditorOpen(false);
                _hologramManager.DestroyHolograms();
                _hologramManager.enabled = false;
                _session.Exit();
                _lighting.Restore();
                CancelAreaStroke();
                _selectTool?.Clear();
                FloorPainter.Cancel();
                WallPanelPainter.Cancel();
                _areaOverlay.SetVisible(false);
                _systemsViewClient.Stop(_viewModel);
                MapEditorLayerVisibility.Deactivate();
                SetGameplayInputBlocked(false);
                _mapEditorHandle?.Dispose();
                _mapEditorHandle = null;
                ShutdownDocument();
                ApplyEditorVisualSuppression(false);
                // IsActive is already false — re-apply HashGrid AOI host visibility.
                RefreshTileHostVisibility();
                ReleaseCursorLabel();
                _setupCopy.Clear();
                ReportEditorOpen(false);
                EditorClosed?.Invoke();
            }
        }

        /// <summary>
        /// The editor camera is not the player's in-body camera: hide the health/damage overlays and
        /// the animated atmos volume/wind streaks while authoring, then restore them on close.
        /// </summary>
        private static void ApplyEditorVisualSuppression(bool suppressed)
        {
            if (SubSystems.TryGet(out ScreenEffectsSubSystem screenEffects))
            {
                screenEffects.SetGameplayFeedbackSuppressed(suppressed);
            }

            AtmosRenderContext.SetRenderingSuppressed(suppressed);
        }

        /// <summary>
        /// Map Editor free-fly bypasses HashGrid AOI for host MeshRenderers; leaving restores AOI.
        /// </summary>
        private void RefreshTileHostVisibility()
        {
            if (_tileSystem?.CurrentMap == null)
                return;

            _tileSystem.CurrentMap.RefreshAllHostVisibility();
        }

        /// <summary>
        /// Disables the normal follow camera while the Map Editor's own free-fly session is active.
        /// Movement/Camera/Hotkeys action maps are masked separately by <see cref="InputContext.MapEditor"/>.
        /// </summary>
        private void SetGameplayInputBlocked(bool blocked)
        {
            if (_cameraFollow != null)
                _cameraFollow.enabled = !blocked;
        }

        private void HandleAssetSelected(MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            if (entry == null)
                return;

            _viewModel.SelectEntry(entry, asset);

            if (MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out int paintIndex))
            {
                _viewModel.FloorPaintColor = (byte)paintIndex;
                _hologramManager.ClearSelection();
                return;
            }

            if (MapEditorWallPanelCatalog.TryDecode(entry.AssetName, out Construction.WallPanelKind panelKind))
            {
                _viewModel.WallPanelKind = panelKind;
                _hologramManager.ClearSelection();
                return;
            }

            if (MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out ushort decalId) &&
                FloorDecalCatalog.Get()?.TryGet(decalId, out FloorDecalDefinition definition) == true &&
                _viewModel.CurrentTool == MapEditorTool.Edit)
            {
                _hologramManager.SetSelectedFloorDecal(definition);
                return;
            }

            if (MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName) &&
                _viewModel.CurrentTool == MapEditorTool.Edit)
            {
                _hologramManager.SetSelectedMarker(entry.AssetName);
                return;
            }

            if (MapEditorGasMarkerCatalog.TryDecode(entry.AssetName, out GasMarkerKind gasKind) &&
                _viewModel.CurrentTool == MapEditorTool.Edit)
            {
                SelectGasMarkerKind(gasKind);
                return;
            }

            if (asset != null && _viewModel.CurrentTool == MapEditorTool.Edit)
                _hologramManager.SetSelectedObject(asset);
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent)
        {
            HandleSystemsViewServerUpdate();
            if (!_active)
                return;

            // Round ended (or the body went away) while editing: drop back out instead of leaving
            // the editor driving a camera over a station that is being torn down.
            if (!CanOpenEditor())
            {
                SetActive(false);
                return;
            }

            bool showAreas = _viewModel.IsLayerCategoryVisible(TileLayerCategory.Areas);
            _areaOverlay.SetVisible(showAreas);
            SubSystems.TryGet(out AreaSubSystem labelAreas);
            _view?.UpdateAreaLabels(_areaOverlay.LabelPositions, labelAreas?.FloorVisualCache, PickCamera, showAreas);
            UpdateSystemsViewClient();

            UpdatePendingValidation();

            if (_session.IsActive)
                _session.Update(updateEvent.DeltaTime);

            // While orbiting, skip UI hover / tool clicks — placement picks are frozen too.
            if (!_session.IsOrbiting)
            {
                UpdateMouseOverUI();

                bool ownInput = IsRoomCategory || IsFloorPaintCategory || IsWallPanelCategory;
                if (IsRoomCategory)
                    HandleAreaInput();
                else if (IsFloorPaintCategory)
                    FloorPainter.Update(_viewModel.FloorPaintColor);
                else if (IsWallPanelCategory)
                    WallPanelPainter.Update(_viewModel.WallPanelKind);

                if (!ownInput && _viewModel.CurrentTool == MapEditorTool.Select)
                    (_selectTool ??= new MapEditorSelectTool(this, _viewModel, HandleSelectClick)).Update();

                if (!ownInput && _viewModel.CurrentTool == MapEditorTool.Dropper && _controls.Place.WasPerformedThisFrame() && !MouseOverUI)
                    HandleDropperClick();

                if (!ownInput && _viewModel.CurrentTool == MapEditorTool.Move && !MouseOverUI)
                    HandleMoveInput();
            }
            else
            {
                CancelAreaStroke();
                FloorPainter.Cancel();
                WallPanelPainter.Cancel();
                _selectTool?.Cancel();
                SetMouseOverUI(false);
            }

            SyncCursorLabel();
            if (Keyboard.current != null)
            {
                if (Keyboard.current.f7Key.wasPressedThisFrame)
                {
                    _viewModel.HideUI = !_viewModel.HideUI;
                    _viewModel.NotifyChanged();
                }

                if (!InputInterface.IsCapturingText)
                {
                    HandleToolHotkeys();
                    HandleVariantHotkey();

                    if (IsChordModifierPressed(Keyboard.current) && Keyboard.current.zKey.wasPressedThisFrame)
                        RpcUndo(LocalConnection);
                    if (IsChordModifierPressed(Keyboard.current) && Keyboard.current.yKey.wasPressedThisFrame)
                        RpcRedo(LocalConnection);
                }

                // File shortcuts work even while a search/save field is focused.
                // Ctrl+Shift+O — Unity Editor steals plain Ctrl+O for File/Open Scene (read-only profile).
                if (IsChordModifierPressed(Keyboard.current)
                    && Keyboard.current.shiftKey.isPressed
                    && Keyboard.current.oKey.wasPressedThisFrame)
                    HandleOpenMapHotkey();
                if (IsChordModifierPressed(Keyboard.current)
                    && !Keyboard.current.shiftKey.isPressed
                    && Keyboard.current.sKey.wasPressedThisFrame)
                    HandleQuickSaveHotkey();
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= updateEvent.DeltaTime;
                if (_toastTimer <= 0f)
                    _viewModel.ClearToast();
            }

            // Do NOT RefreshMapList every frame — PopulateLoadList destroys/recreates Load/Del
            // buttons, so pointer-down never meets pointer-up on the same element (New Map
            // worked because it is built once in BuildMapsPopover). Refresh on open / after save/delete.
        }

        private void RefreshMapList() => _view?.PopulateMapList(_persistence.ListMaps());

        private void HandleSelectClick()
        {
            if (TryPickGasMarker(MapEditorTool.Select))
                return;

            bool picked = MapEditorCursorPick.TryPick(PickCamera, _tileSystem.CurrentMap, _viewModel,
                out PlacedTileObject placed, out PlacedItemObject item);
            TraceSystemsView(picked ? placed : null);
            if (!picked)
                return;

            if (placed != null)
            {
                GenericObjectSo asset = _tileSystem.GetAsset(placed.NameString);
                _viewModel.SelectEntry(new MapEditorCatalogEntry { AssetName = placed.NameString }, asset);
                _viewModel.ShowToast($"Selected {placed.NameString} on {placed.Layer}");
                _toastTimer = 1.6f;
                return;
            }

            GenericObjectSo itemAsset = _tileSystem.GetAsset(item.NameString);
            _viewModel.SelectEntry(new MapEditorCatalogEntry { AssetName = item.NameString }, itemAsset);
            _viewModel.ShowToast($"Selected item {item.NameString}");
            _toastTimer = 1.6f;
        }

        /// <summary>
        /// Copies whatever is under the cursor into the active library selection and switches to
        /// Edit so the user can immediately place more of it.
        /// </summary>
        private void HandleDropperClick()
        {
            if (TryPickGasMarker(MapEditorTool.Dropper))
                return;

            if (!MapEditorCursorPick.TryPick(PickCamera, _tileSystem.CurrentMap, _viewModel,
                    out PlacedTileObject placed, out PlacedItemObject item))
                return;

            CopyIntoActiveSelection(placed != null ? placed.NameString : item.NameString);

            // The copy carries the object's setup and contents (object-setup-persistence Q5); only the server knows them.
            if (placed != null)
                RequestDropperSetup(placed.NameString, false, new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y), placed.Direction);
            else
                RequestDropperSetup(item.NameString, true, item.transform.position, Direction.North);
        }

        private void CopyIntoActiveSelection(string assetName)
        {
            GenericObjectSo asset = _tileSystem.GetAsset(assetName);
            _viewModel.SetTool(MapEditorTool.Edit);
            SelectAsset(new MapEditorCatalogEntry { AssetName = assetName }, asset);
            _viewModel.ShowToast($"Copied {assetName}");
            _toastTimer = 1.6f;
        }

        private void HandleMoveInput()
        {
            if (_controls.Place.WasPerformedThisFrame())
            {
                if (_moveSource == null)
                    TryBeginMove();
                else
                    TryCompleteMove();
            }
        }

        private void TryBeginMove()
        {
            if (!MapEditorCursorPick.TryPick(PickCamera, _tileSystem.CurrentMap, _viewModel,
                    out PlacedTileObject placed, out PlacedItemObject item))
                return;

            if (placed != null)
            {
                _moveSource = new Vector3(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);
                _moveAssetName = placed.NameString;
                _moveDirection = placed.Direction;
                _moveIsItem = false;
                _viewModel.ShowToast($"Moving {placed.NameString} — click destination");
                _toastTimer = 2f;
                return;
            }

            _moveSource = item.transform.position;
            _moveAssetName = item.NameString;
            _moveDirection = Direction.North;
            _moveIsItem = true;
            _viewModel.ShowToast($"Moving item {item.NameString} — click destination");
            _toastTimer = 2f;
        }

        private void TryCompleteMove()
        {
            if (_moveSource == null)
                return;

            Vector3 destination = TileHelper.GetPointedPosition(!_moveIsItem, PickCamera);
            RpcMoveObject(_moveAssetName, _moveSource.Value, destination, _moveDirection, _moveIsItem, LocalConnection);
            _moveSource = null;
            _moveAssetName = null;
        }

        /// <summary>
        /// The examine badge by the cursor names what Edit is about to place ("Office Chair (Blue)", the room being
        /// painted) instead of examining the object under the pointer, which is rarely what you're building with.
        /// Other tools, the pointer over the editor's UI, and F7's hidden UI show no badge.
        /// </summary>
        private void SyncCursorLabel()
        {
            if (_examine == null && !SubSystems.TryGet(out _examine))
                return;

            string label = string.Empty;
            if (!_viewModel.HideUI && !_mouseOverUI && (_viewModel.CurrentTool == MapEditorTool.Edit || _hologramManager.IsErasing))
            {
                if (IsRoomCategory)
                    label = _viewModel.AreaRoomName ?? string.Empty;
                else if (IsFloorPaintCategory)
                    label = FloorPainter.IsErasing ? EraseLabel(MapEditorSubcategory.FloorPaint) : _viewModel.FloorPaintLabel;
                else if (IsWallPanelCategory)
                    label = WallPanelPainter.IsErasing ? EraseLabel(MapEditorSubcategory.WallPanels) : _viewModel.WallPanelLabel;
                else if (_hologramManager.IsErasing)
                    label = EraseLabel(_viewModel.CurrentSubcategory);
                else if (_viewModel.SelectedEntry != null)
                    label = PlacingLabel(_viewModel.SelectedEntry);
            }

            if (!_viewModel.HideUI && !_mouseOverUI && !IsRoomCategory
                && _viewModel.CurrentTool is MapEditorTool.Edit or MapEditorTool.Room or MapEditorTool.Delete)
                label = _hologramManager.WithDragReadout(label);

            if (!_viewModel.HideUI && !_mouseOverUI)
                label = MapEditorSystemsViewClient.CursorLabel(label, SystemsViewHoverLabel());

            _examine.SetCursorLabelOverride(label);
        }

        // One string per held entry, not one per frame.
        private MapEditorCatalogEntry _placingLabelEntry;
        private string _placingLabel;

        private string PlacingLabel(MapEditorCatalogEntry entry)
        {
            if (!ReferenceEquals(entry, _placingLabelEntry))
            {
                _placingLabelEntry = entry;
                _placingLabel = MapEditorCatalog.PlacingLabel(entry);
            }

            return _placingLabel;
        }

        // "Erase Walls & Windows" while Ctrl is held: one string per sub-tab, not one per frame.
        private MapEditorSubcategory? _eraseLabelFor;
        private string _eraseLabel;

        private string EraseLabel(MapEditorSubcategory subcategory)
        {
            if (_eraseLabelFor != subcategory)
            {
                _eraseLabelFor = subcategory;
                _eraseLabel = "Erase " + MapEditorSubTabs.LabelOf(subcategory);
            }

            return _eraseLabel;
        }

        private void ReleaseCursorLabel()
        {
            if (_examine != null || SubSystems.TryGet(out _examine))
                _examine.SetCursorLabelOverride(null);
        }

        private void UpdateMouseOverUI()
        {
            bool over = InputInterface.IsPointerOverInterface();
            if (over != _mouseOverUI)
                SetMouseOverUI(over);
        }

        private void SetMouseOverUI(bool over)
        {
            _mouseOverUI = over;
            _view?.SetMouseOverUI(over);
        }

        private void EnableDocument()
        {
            if (_document == null)
                return;

            if (!_document.enabled)
                _document.enabled = true;

            if (_view == null || _view.Root?.panel == null)
            {
                TeardownView();
                BuildView();
            }

            if (_view?.Root != null)
                _view.Root.style.display = DisplayStyle.Flex;

            RegisterDocument();
            _viewModel.NotifyChanged();
        }

        private void ShutdownDocument()
        {
            if (_view?.Root != null)
                _view.Root.style.display = DisplayStyle.None;
        }

        private void TeardownView()
        {
            if (_view == null)
                return;

            UnwireViewEvents();
            _view.Destroy();
            _view = null;
        }

        private void UnwireViewEvents()
        {
            if (_view == null)
                return;

            BindSystemsTraceView(false);
            _view.ValidationLocateRequested -= OnValidationLocateRequested;
            _view.ValidationShowInPaletteRequested -= OnValidationShowInPaletteRequested;
            _view.ToolSelected -= OnToolSelected;
            _view.AreaApplyRequested -= OnAreaApplyRequested;
            _view.GasMarkerApplyRequested -= OnGasMarkerApplyRequested;
            _view.RoomPaletteSelected -= OnRoomPaletteSelected;
            _view.UndoRequested -= OnUndoRequested;
            _view.RedoRequested -= OnRedoRequested;
            _view.SaveAsRequested -= OnSaveAsRequested;
            _view.ExportRequested -= OnExportRequested;
            _view.OpenMapsFolderRequested -= OnOpenMapsFolderRequested;
            _view.LoadMapRequested -= OnLoadMapRequested;
            _view.DeleteMapRequested -= OnDeleteMapRequested;
            _view.NewMapRequested -= OnNewMapRequested;
            _view.MapListRefreshRequested -= RefreshMapList;
            _view.ResetViewRequested -= OnResetViewRequested;
            _view.ShowUIRequested -= OnShowUiRequested;
            _view.DebugOverlayChanged -= OnDebugOverlayChanged;
            _view.AlwaysPowerLightsChanged -= OnAlwaysPowerLightsChanged;
            _view.InvincibleChanged -= OnInvincibleChanged;
            _view.CameraSettingsChanged -= OnCameraSettingsChanged;
            _view.CameraRotateRequested -= OnCameraRotateRequested;
            _view.CameraZoomRequested -= OnCameraZoomRequested;
            _view.LayerCategoryVisibilityChanged -= OnLayerCategoryVisibilityChanged;
            _view.SystemsViewSelected -= OnSystemsViewSelected;
            _view.ModeSelected -= OnModeSelected;
            _view.SubcategorySelected -= OnSubcategorySelected;
            _view.SearchChanged -= OnSearchChanged;
            _view.AssetSelected -= OnPaletteEntryPicked;
            _view.OpenSubTabRequested -= OpenSubTab;
        }

        private void OnToolSelected(MapEditorTool tool)
        {
            _view.CloseAreaProperties();
            CancelAreaStroke();
            // The grid selection belongs to the select tool; leaving it lets go.
            if (tool != MapEditorTool.Select)
                _selectTool?.Clear();
            else
                _selectTool?.Cancel();
            _viewModel.SetTool(tool);
            if (tool == MapEditorTool.Room)
            {
                EnterRoomTool();
                return;
            }

            FloorPainter.Cancel();
            WallPanelPainter.Cancel();
            if (IsRoomCategory || IsFloorPaintCategory || IsWallPanelCategory)
            {
                _hologramManager.ClearSelection();
                return;
            }

            switch (tool)
            {
                case MapEditorTool.Delete:
                    _hologramManager.EnterDeleteMode();
                    break;
                case MapEditorTool.Edit:
                    RestoreConstructHologramFromSelection();
                    break;
                default:
                    // Select / Dropper / Move — placement ghosts must not linger.
                    _hologramManager.ClearSelection();
                    break;
            }
        }

        /// <summary>
        /// The room tool builds with the last wall and floor picked. Switching to it opens Walls &amp; Windows unless a part's
        /// tab is already open; browsing on while it is on does not (<paramref name="openPartTab"/> false), the tool stays.
        /// </summary>
        private void EnterRoomTool(bool openPartTab = true)
        {
            if (openPartTab && !MapEditorViewModel.IsRoomPartTab(_viewModel.CurrentSubcategory))
            {
                _viewModel.SearchText = string.Empty;
                OpenSubTab(MapEditorSubcategory.WallsAndWindows); // comes back here through AfterSubTabChanged
                return;
            }

            _viewModel.EnsureRoomParts(entry => _catalog.AssetFor(entry, _tileSystem.Loader));
            _viewModel.RefreshHint();
            _view?.RefreshHint();
            _hologramManager.EnterRoomMode(_viewModel.RoomWall, _viewModel.RoomFloor);
            // The room panel shows the parts just worked out.
            _viewModel.NotifyChanged();
        }

        /// <summary>
        /// A click on the held slot again: put down what the cursor holds (a right click deletes now). The room tool is a
        /// mode, not a held object, so it stays on (another tool's key or a click on its button leaves it).
        /// </summary>
        public void DropHeldObject()
        {
            if (!_active || IsRoomCategory || _viewModel.CurrentTool == MapEditorTool.Room)
                return;

            if (_viewModel.CurrentTool != MapEditorTool.Edit || _viewModel.SelectedEntry == null)
                return;

            _setupCopy.Clear();
            _viewModel.ClearSelection();
            _hologramManager.ClearSelection();
        }

        private void RestoreConstructHologramFromSelection()
        {
            MapEditorCatalogEntry entry = _viewModel.SelectedEntry;
            if (entry == null)
            {
                _hologramManager.ClearSelection();
                return;
            }

            HandleAssetSelected(entry, _viewModel.SelectedAsset);
        }

        /// <summary>
        /// V next variant, Shift+V previous. With no family held it does nothing;
        /// mid-drag it swaps the ghosts' prefab and keeps the drag, as R keeps it when rotating.
        /// </summary>
        private void HandleVariantHotkey()
        {
            if (!_controls.CycleVariant.WasPressedThisFrame() || !_viewModel.HoldsFamily)
                return;

            Keyboard keyboard = Keyboard.current;
            bool previous = keyboard != null && keyboard.shiftKey.isPressed;
            StepVariant(_catalog.SlotOf(_viewModel.SelectedEntry), previous ? -1 : 1);
        }

        private void StepVariant(MapEditorPaletteSlot slot, int step)
        {
            if (slot == null || !slot.IsFamily)
                return;

            MapEditorCatalogEntry next = slot.Step(_viewModel.SelectedEntry, step);
            _catalog.TryGetAsset(next.AssetName, _tileSystem.Loader, out GenericObjectSo asset);
            if (asset == null)
                return;

            _viewModel.SelectEntry(next, asset);
            if (_viewModel.CurrentTool == MapEditorTool.Edit)
                _hologramManager.SwapSelectedObject(asset);
            else if (_viewModel.CurrentTool == MapEditorTool.Room)
                EnterRoomTool();
        }

        private void HandleToolHotkeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || IsChordModifierPressed(keyboard) || keyboard.altKey.isPressed)
                return;

            if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
                OnToolSelected(MapEditorTool.Edit);
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
                OnToolSelected(MapEditorTool.Select);
            else if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
                OnToolSelected(MapEditorTool.Dropper);
            else if (keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame)
                OnToolSelected(MapEditorTool.Delete);
            else if (keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame)
                OnToolSelected(MapEditorTool.Room);
        }

        private static bool IsChordModifierPressed(Keyboard keyboard) =>
            keyboard != null
            && (keyboard.ctrlKey.isPressed
                || keyboard.leftCommandKey.isPressed
                || keyboard.rightCommandKey.isPressed);

        private void HandleOpenMapHotkey()
        {
            if (!_active || _view == null || RefuseLocalPersistence())
                return;

            _view.OpenPopover("maps");
            RefreshMapList();
        }

        private void HandleQuickSaveHotkey()
        {
            if (!_active || RefuseLocalPersistence())
                return;

            string name = ResolveQuickSaveName();
            if (string.IsNullOrWhiteSpace(name))
            {
                _view?.OpenPopover("saveMenu");
                RefreshMapList();
                return;
            }

            RpcSaveMap(name, overwrite: true, LocalConnection);
        }

        /// <summary>Client-side mirror of the server's persistence gate, for the file hotkeys.</summary>
        private bool RefuseLocalPersistence()
        {
            if (_viewModel.Capabilities.Persistence)
                return false;

            ShowLocalToast(MapEditorPermissions.PersistenceRefusedMessage);
            return true;
        }

        private string ResolveQuickSaveName()
        {
            if (!string.IsNullOrWhiteSpace(_lastQuickSaveName))
                return _lastQuickSaveName.Trim();

            string typed = _viewModel.SaveMapName?.Trim();
            if (!string.IsNullOrWhiteSpace(typed) &&
                !string.Equals(typed, "Untitled Map", StringComparison.OrdinalIgnoreCase))
                return typed;

            return null;
        }

        private void RememberQuickSaveName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            _lastQuickSaveName = name.Trim();
            _viewModel.SaveMapName = _lastQuickSaveName;
        }

        private void OnUndoRequested() => RpcUndo(LocalConnection);

        private void OnRedoRequested() => RpcRedo(LocalConnection);

        // The Save Map popover always shows an "Overwriting" warning inline when the typed name
        // collides with an existing save, so the Save button itself can safely always overwrite.
        private void OnSaveAsRequested(string name)
        {
            RpcSaveMap(name, true, LocalConnection);
        }

        private void OnExportRequested(string name)
        {
            _viewModel.ShowToast($"Exporting {name}…");
            _toastTimer = 1.6f;
            RpcExportMap(name, LocalConnection);
        }

        private void OnOpenMapsFolderRequested()
        {
            // Maps live on the server's disk; a remote client has no local folder to open.
            if (!IsServerInitialized)
            {
                _viewModel.ShowToast("Maps are stored on the server. Ask the host to add shared maps.");
                _toastTimer = 3f;
                return;
            }

            System.IO.Directory.CreateDirectory(SS3D.Data.Persistence.MapFileSharing.StationTemplatesFolder);
            SS3D.Data.Persistence.MapFileSharing.Reveal(SS3D.Data.Persistence.MapFileSharing.StationTemplatesFolder);
        }

        private void OnLoadMapRequested(string name)
        {
            ClearAreaSelection();
            _selectTool?.Clear();
            // Immediate local feedback — TargetToast only runs if the ServerRpc auth path succeeds.
            _viewModel.ShowToast($"Loading {name}…");
            _toastTimer = 1.6f;

            if (IsServerInitialized)
            {
                ApplyLoadMap(name, LocalConnection);
                return;
            }

            RpcLoadMap(name, LocalConnection);
        }

        private void ApplyLoadMap(string mapName, NetworkConnection conn) => LoadEditorMapAsync(mapName, conn).Forget();

        private async UniTask LoadEditorMapAsync(string mapName, NetworkConnection conn)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
            {
                TargetToast(conn, "Not authorized to load maps.");
                return;
            }

            if (RefusePersistence(conn))
                return;

            Log.Information(this, "Map editor loading template {mapName}", Logs.Important, mapName);
            try
            {
                if (!await _templatePersistence.LoadStationTemplateAsync(mapName))
                {
                    TargetToast(conn, $"Could not load {mapName}. Your edits are still here.");
                    return;
                }
                _tileSystem.SyncFloorDecalsToClients();
                TargetRememberTemplate(conn, mapName);
                TargetSaveState(conn, mapName, false);
                TargetSyncUndoState(conn, 0, 0, false);
                SendMapValidation(conn, true);
                string message = DescribeLoad(mapName, DescribeSkipped(_tileSystem.CurrentMap?.LastLoadSkipped),
                    _templatePersistence.LastLoadWasNewerVersion);
                if (message == null)
                    TargetToast(conn, $"Loaded {mapName}.");
                else
                    TargetToastFor(conn, message, 10f);
            }
            catch (Exception exception)
            {
                Log.Error(this, "Map editor load failed: {error}", Logs.ServerOnly, exception.Message);
                TargetToast(conn, $"Could not finish loading {mapName}. Reload a saved template before editing.");
            }
        }

        private void OnDeleteMapRequested(string name) => RpcDeleteMap(name, LocalConnection);

        private void OnNewMapRequested()
        {
            ClearAreaSelection();
            _selectTool?.Clear();
            _lastQuickSaveName = null;
            _viewModel.SaveMapName = "Untitled Map";
            RpcNewMap(LocalConnection);
        }

        private void OnResetViewRequested() => _session.ResetPosition();

        private void OnCameraRotateRequested(int direction) => _session.RotateStep(15f * direction);

        private void OnCameraZoomRequested(int direction) => _session.ZoomStep(2f * direction);

        private void OnShowUiRequested()
        {
            _viewModel.HideUI = false;
            _viewModel.NotifyChanged();
        }


        private void OnCameraSettingsChanged(float fov, float zoomSpeed, float rotationSpeed)
        {
            Camera cam = PickCamera;
            if (cam != null)
                cam.fieldOfView = fov;

            _session?.SetSpeeds(zoomSpeed, rotationSpeed);

            // Sliders are shown on a 1-10 scale; 5 is the neutral (1x) speed multiplier.
            // CameraFollow is disabled while the map editor is open; keep multipliers in sync
            // for when the editor closes.
            if (_cameraFollow != null)
            {
                _cameraFollow.ZoomSpeedMultiplier = zoomSpeed / 5f;
                _cameraFollow.RotationSpeedMultiplier = rotationSpeed / 5f;
            }
        }

        private void OnDebugOverlayChanged(bool value)
        {
            _viewModel.DebugOverlay = value;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AreaDevSettings.ShowAreaGizmos = value;
#endif
        }

        private void OnLayerCategoryVisibilityChanged(TileLayerCategory category, bool visible)
        {
            _viewModel.SetLayerCategoryVisible(category, visible);
            MapEditorLayerVisibility.Apply(_viewModel);
        }

        // Clicking a tab means browsing it, so it ends a palette-wide search.
        private void OnModeSelected(MapEditorMode mode)
        {
            _viewModel.SearchText = string.Empty;
            _viewModel.SetMode(mode);
            AfterSubTabChanged();
        }

        private void OnSubcategorySelected(MapEditorSubcategory sub)
        {
            _viewModel.SearchText = string.Empty;
            _viewModel.SetSubcategory(sub);
            AfterSubTabChanged();
        }

        /// <summary>Opens a sub-tab in any mode, as a search pick or Show in palette does.</summary>
        private void OpenSubTab(MapEditorSubcategory sub)
        {
            if (_viewModel.CurrentSubcategory == sub)
                return;

            _viewModel.OpenSubTab(sub);
            AfterSubTabChanged();
        }

        private void AfterSubTabChanged()
        {
            // Scripts follows its tab, Turfs the Lower run tabs, the x-ray layers a systems view turning on or off.
            MapEditorLayerVisibility.Sync(_viewModel);
            if (_viewModel.CurrentTool != MapEditorTool.Room)
            {
                OnToolSelected(_viewModel.CurrentTool);
            }
            else if (IsRoomCategory || IsFloorPaintCategory || IsWallPanelCategory)
            {
                // Those tabs take the input themselves, so the tool can't run there.
                OnToolSelected(MapEditorTool.Edit);
            }
            else
            {
                // The room tool stays on while you browse the library: its wall and floor are kept in the room panel.
                EnterRoomTool(openPartTab: false);
            }

            SyncHologramToLibrarySelection();
            MapEditorLastTab.Save(_viewModel.CurrentSubcategory);
        }

        /// <summary>
        /// A palette click. Search results come from every tab, so the entry's sub-tab opens first:
        /// delete scope, forms and hints all key off the open sub-tab.
        /// </summary>
        private void OnPaletteEntryPicked(MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            // Placing from the palette always gives the default object (object-setup-persistence Q5).
            _setupCopy.Clear();
            if (entry == null)
                return;

            // The held slot clicked again puts it down; a right click in the world deletes instead.
            if (_viewModel.CurrentTool == MapEditorTool.Edit && _viewModel.SelectedEntry != null
                && string.Equals(_viewModel.SelectedEntry.AssetName, entry.AssetName, StringComparison.OrdinalIgnoreCase))
            {
                DropHeldObject();
                return;
            }

            // The room tool takes a wall or floor as what it builds with, and stays on.
            if (_viewModel.CurrentTool == MapEditorTool.Room && _viewModel.RememberRoomPart(entry, asset, allowWindow: true))
            {
                if (!_viewModel.SelectAsset(entry, asset))
                    EnterRoomTool();
                else
                    AfterSubTabChanged();
                return;
            }

            // Picking from the library means placing it: Select, Dropper, Delete and the room tool hand over to Construct.
            if (!IsRoomCategory && _viewModel.CurrentTool != MapEditorTool.Edit)
                OnToolSelected(MapEditorTool.Edit);

            SelectAsset(entry, asset);
        }

        /// <summary>
        /// Dropper, search and Show in palette all select through here: the asset's family
        /// slot shows it as the current variant, its sub-tab opens, and the ghost follows in Edit.
        /// </summary>
        private void SelectAsset(MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            if (entry == null)
                return;

            if (_viewModel.SelectAsset(entry, asset))
                AfterSubTabChanged();
            HandleAssetSelected(_viewModel.SelectedEntry, asset);
        }

        /// <summary>Map Check's Show in palette: search for the entry and select it in the sub-tab it lives in.</summary>
        private void OnValidationShowInPaletteRequested(string entryKey)
        {
            if (string.IsNullOrEmpty(entryKey) || !_catalog.TryGetEntry(entryKey, out MapEditorCatalogEntry entry))
            {
                _viewModel.ShowToast("That isn't in this build's palette.");
                return;
            }

            _viewModel.SearchText = MapEditorCatalog.SearchTermFor(entry.AssetName);
            _setupCopy.Clear();
            GenericObjectSo asset = null;
            if (!MapEditorCatalog.IsVirtualKey(entry.AssetName))
                _catalog.TryGetAsset(entry.AssetName, _tileSystem.Loader, out asset);
            SelectAsset(entry, asset);
            _viewModel.NotifyChanged();
        }

        /// <summary>
        /// Subcategory/mode tabs should update the ghost immediately — delete used to keep the
        /// previous prefab until the cursor hovered a matching tile (wall mounts especially).
        /// </summary>
        private void SyncHologramToLibrarySelection()
        {
            if (IsRoomCategory) { _hologramManager.ClearSelection(); return; }
            if (IsDeleting)
            {
                _hologramManager.RefreshDeletePreview();
                return;
            }

            if (CurrentTool != MapEditorTool.Edit)
                return;

            TrySelectFirstAssetInCurrentSubcategory();
        }

        /// <summary>
        /// First placeable catalog entry for the active subcategory (skips floor-decal slots).
        /// Used as the Delete-tool ghost prototype when the cursor is not over a matching target.
        /// </summary>
        public bool TryGetSubcategoryPrototypeAssetName(MapEditorSubcategory subcategory, out string assetName)
        {
            assetName = null;
            if (_catalog == null)
                return false;

            // Only tile-layer scopes have a prefab to ghost; decals, markers, items and rooms don't.
            if (!MapEditorSubTabs.TryGet(subcategory, out MapEditorSubTab row) ||
                !MapEditorDeleteTargeting.IsTileScope(row.DeleteScope))
                return false;

            foreach (MapEditorCatalogEntry entry in _catalog.Query(row.Mode, subcategory, null))
            {
                if (MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out _))
                    continue;

                assetName = entry.AssetName;
                return !string.IsNullOrEmpty(assetName);
            }

            return false;
        }

        private void TrySelectFirstAssetInCurrentSubcategory()
        {
            MapEditorSubcategory sub = _viewModel.CurrentSubcategory;
            if (_viewModel.SelectedEntry != null &&
                _viewModel.SelectedEntry.Subcategory == sub)
            {
                // Already holding something from this tab — keep it, but refresh the ghost.
                HandleAssetSelected(_viewModel.SelectedEntry, _viewModel.SelectedAsset);
                return;
            }

            foreach (MapEditorCatalogEntry entry in _catalog.Query(_viewModel.CurrentMode, sub, _viewModel.SearchText))
            {
                GenericObjectSo asset = null;
                if (MapEditorCatalog.IsVirtualKey(entry.AssetName))
                {
                    HandleAssetSelected(entry, null);
                    return;
                }

                _catalog.TryGetAsset(entry.AssetName, _tileSystem.Loader, out asset);
                HandleAssetSelected(entry, asset);
                return;
            }

            _hologramManager.ClearSelection();
        }

        private void OnSearchChanged(string text)
        {
            _viewModel.SearchText = text;
            _viewModel.NotifyChanged();
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcSaveMap(string mapName, bool overwrite, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn) || RefusePersistence(conn))
                return;

            // The player hears about it from TrySaveFor: the toast, the save chip, and the Save Map popover closing.
            TrySaveFor(conn, mapName, overwrite, out _);
        }

        /// <summary>
        /// Saves the current edits under <paramref name="mapName"/>, then zips the template into
        /// <c>Data/Exports/</c> on the server's machine for sharing.
        /// </summary>
        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcExportMap(string mapName, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn) || RefusePersistence(conn))
                return;

            // The export's own toast follows, so the save only marks the map saved.
            if (!TrySaveFor(conn, mapName, true, out _, announce: false))
                return;

            if (!SS3D.Data.Persistence.MapFileSharing.TryExport(mapName, out string zipPath, out string error))
            {
                Log.Error(this, "Map export failed: {error}", Logs.ServerOnly, error);
                TargetToast(conn, $"Saved {mapName}, but could not export it: {error}");
                return;
            }

            Log.Information(this, "Exported map {map} to {path}", Logs.ServerOnly, mapName, zipPath);
            TargetMapExported(conn, mapName, zipPath);
        }

        [TargetRpc]
        private void TargetMapExported(NetworkConnection conn, string mapName, string zipPath)
        {
            // The zip lives on the server's disk. Only a host can open it on this machine.
            if (IsServerInitialized)
            {
                GUIUtility.systemCopyBuffer = zipPath;
                SS3D.Data.Persistence.MapFileSharing.Reveal(zipPath);
                _viewModel.ShowToast($"Exported {mapName}.zip. Drag it from the opened folder into Discord.");
                _toastTimer = 5f;
            }
            else
            {
                _viewModel.ShowToast($"Exported {mapName}.zip on the server (Data/Exports). Ask the host for it.");
                _toastTimer = 5f;
            }
        }

        /// <param name="announce">Tell the player it worked (the Save buttons do; Save &amp; Export has its own message).</param>
        private bool TrySaveFor(NetworkConnection conn, string mapName, bool overwrite, out bool hasWarnings, bool announce = true)
        {
            hasWarnings = false;
            if (_persistence.Exists(mapName) && !MapEditorPermissions.MayReplaceMapFile(conn, mapName))
            {
                TargetToastAs(conn, $"Not saved: {mapName} belongs to someone else on this server. Save under a new name.", 5f,
                    MapEditorToastKind.Error);
                return false;
            }

            try
            {
                if (!_persistence.Save(mapName, overwrite))
                {
                    TargetToastAs(conn, $"Not saved: could not write {mapName}. Your edits are still unsaved.", 5f,
                        MapEditorToastKind.Error);
                    return false;
                }
                MapEditorPermissions.RecordSave(conn, mapName);
                TargetRememberTemplate(conn, mapName);
                string mode = SubSystems.Get<SS3D.Systems.Rounds.ServerSettingsService>().Current.Mode;
                Validation.MapValidationReport report = Validation.MapValidationService.Validate(_tileSystem, mode);
                TargetMapValidation(conn, report.Issues.ToArray(), mode, false);
                TargetRefreshMapList(conn);
                hasWarnings = report.HasIssues;
                TargetMapSaved(conn, mapName, hasWarnings, announce);
                return true;
            }
            catch (Exception exception)
            {
                Log.Error(this, "Map editor save failed: {error}", Logs.ServerOnly, exception.Message);
                TargetToastAs(conn, $"Not saved: could not write {mapName}. Your edits are still unsaved.", 5f,
                    MapEditorToastKind.Error);
                return false;
            }
        }

        /// <summary>
        /// The save worked: the save chip turns to "Saved 14:32", the Save Map popover closes, and a green toast says so.
        /// </summary>
        [TargetRpc]
        private void TargetMapSaved(NetworkConnection conn, string mapName, bool hasWarnings, bool announce)
        {
            _viewModel.SetSaveState(mapName, unsaved: false, justSaved: true);
            _view?.ClosePopoverIfOpen("saveMenu");
            if (!announce)
                return;

            string time = DateTime.Now.ToString("HH:mm");
            _viewModel.ShowToast(
                hasWarnings
                    ? $"Saved \"{mapName}\" at {time}. Map Check still lists warnings."
                    : $"Saved \"{mapName}\" at {time}.",
                MapEditorToastKind.Success);
            _toastTimer = 3.5f;
        }

        /// <summary>What the file holds as the server knows it: on open, after a load or a new map.</summary>
        [TargetRpc]
        private void TargetSaveState(NetworkConnection conn, string mapName, bool unsaved) =>
            _viewModel.SetSaveState(mapName, unsaved, justSaved: false);

        private void RequestValidation()
        {
            _validationDueTime = -1f;
            RpcValidateMap(LocalConnection);
        }

        /// <summary>Runs the debounced Map Check once edits have been quiet for <see cref="ValidationDebounceSeconds"/>.</summary>
        private void UpdatePendingValidation()
        {
            if (_validationDueTime >= 0f && Time.unscaledTime >= _validationDueTime)
                RequestValidation();
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcValidateMap(NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            SendMapValidation(conn);
        }

        [Server]
        private void SendMapValidation(NetworkConnection conn, bool resetDismissed = false)
        {
            string mode = SubSystems.Get<ServerSettingsService>().Current.Mode;
            Validation.MapValidationReport report = Validation.MapValidationService.Validate(_tileSystem, mode);
            TargetMapValidation(conn, report.Issues.ToArray(), mode, resetDismissed);
            AwaitSystemsForValidation(conn);
        }

        [TargetRpc]
        private void TargetMapValidation(NetworkConnection conn, Validation.MapValidationIssue[] issues, string mode, bool resetDismissed)
        {
            _viewModel.SetValidation(issues, mode, resetDismissed);
        }

        private void OnValidationLocateRequested(Validation.MapValidationIssue issue)
        {
            if (issue.HasPosition)
                _session.CenterOn(issue.Position);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcLoadMap(string mapName, NetworkConnection conn = null)
        {
            ApplyLoadMap(mapName, conn);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcDeleteMap(string mapName, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn) || RefusePersistence(conn))
                return;

            if (!MapEditorPermissions.MayReplaceMapFile(conn, mapName))
            {
                TargetToast(conn, $"Only admins can delete {mapName} on this server.");
                return;
            }

            _persistence.Delete(mapName);
            TargetToast(conn, $"Deleted {mapName}.");
            TargetRefreshMapList(conn);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcNewMap(NetworkConnection conn = null)
        {
            // New Map replaces the station for everyone, so it sits behind the persistence gate with Load.
            if (!MapEditorPermissions.TryAuthorize(conn) || RefusePersistence(conn))
                return;

            if (_tileSystem?.CurrentMap == null)
                return;

            _tileSystem.CurrentMap.Clear();
            _tileSystem.ClearMarkers();
            _commandService.MarkNewMap();
            EditingTemplateName = null;
            _hologramManager.DestroyHolograms();
            MapMarkerEditorView.RefreshAll();
            TargetSaveState(conn, null, false);
            TargetSyncUndoState(conn, 0, 0, false);
            SendMapValidation(conn, true);
            TargetToast(conn, "Started a new empty map.");
        }

        [TargetRpc]
        private void TargetRefreshMapList(NetworkConnection conn) => RefreshMapList();

        /// <summary>True (and the player told why) when map persistence is off on this server.</summary>
        [Server]
        private bool RefusePersistence(NetworkConnection conn)
        {
            if (MapEditorPermissions.TryAllowPersistence(out string refusal))
                return false;

            TargetToastFor(conn, refusal, 4f);
            return true;
        }

        /// <summary>
        /// Drops what a sandbox player may not build (<see cref="MapEditorSandboxRules"/>) and tells them once.
        /// Admins and the host keep everything.
        /// </summary>
        [Server]
        private MapEditorCommandDto[] FilterDeniedCommands(MapEditorCommandDto[] commands, NetworkConnection conn)
        {
            if (!MapEditorPermissions.IsSandboxPlayer(conn) || !commands.Any(MapEditorSandboxRules.IsDenied))
                return commands;

            Log.Warning(this, "Refused denied map edits from client {clientId}", Logs.ServerOnly, conn.ClientId);
            TargetToastFor(conn, MapEditorSandboxRules.DeniedMessage, 4f);
            return commands.Where(command => !MapEditorSandboxRules.IsDenied(command)).ToArray();
        }

        /// <summary>Client: sends one gesture's edits; places of the Dropper's copied asset carry its setup.</summary>
        public void SubmitCommands(MapEditorCommandDto[] commands)
        {
            if (commands == null)
                return;

            _setupCopy.ApplyTo(commands);
            if (MapEditorSetupCopy.Chars(commands) > MapEditorSetupCopy.MaxCharsPerSubmit)
                ShowLocalToast(MapEditorSetupCopy.TooLargeMessage);
            else
                RpcExecuteCommands(commands, LocalConnection);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcExecuteCommands(MapEditorCommandDto[] commands, NetworkConnection conn = null)
        {
            EnsureCommandServiceBound();
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            if (commands == null || commands.Length == 0 || _commandService.Context == null)
                return;

            foreach (MapEditorCommandDto dto in commands)
            {
                if (!RpcInput.IsInStation(dto.Position) || !RpcInput.IsInStation(dto.PreviousPosition))
                    return;

                // Only what the editor sends: a kind that is undefined, or made on the server (a setup change), or never
                // sent at all (a compound is built here) is no edit a client may ask for.
                if (!MapEditorCommandFactory.IsClientKind(dto.Kind))
                    return;

                if (dto.Kind is MapEditorCommandKind.MoveCells or MapEditorCommandKind.ClearCells
                    && !MapEditorSelectTool.IsValidMoveCells(dto))
                    return;
            }

            if (MapEditorSetupCopy.Chars(commands) > MapEditorSetupCopy.MaxCharsPerSubmit)
            {
                TargetToastFor(conn, MapEditorSetupCopy.TooLargeMessage, 4f);
                return;
            }

            commands = FilterDeniedCommands(commands, conn);
            if (commands.Length == 0)
                return;

            MapEditorCommandContext ctx = _commandService.Context;
            List<IMapEditorCommand> list = new(commands.Length);
            foreach (MapEditorCommandDto dto in commands)
            {
                if (dto.Kind is MapEditorCommandKind.PlaceTile or MapEditorCommandKind.PlaceItem
                    or MapEditorCommandKind.SetFloorDecal or MapEditorCommandKind.PlaceSpawnPoint
                    or MapEditorCommandKind.PlaceGasMarker or MapEditorCommandKind.SetFloorPaint
                    or MapEditorCommandKind.SetWallPanels)
                {
                    MapEditorCommandFactory.TryCreatePlaceCommands(dto, ctx, list);
                    continue;
                }

                list.Add(MapEditorCommandFactory.FromDto(dto, ctx));
            }

            // A sandbox builder may neither place nor clear a spawn point, so a moved selection leaves them where they are.
            if (MapEditorPermissions.IsSandboxPlayer(conn))
            {
                foreach (IMapEditorCommand command in list)
                {
                    if (command is MoveCellsCommand move)
                        move.MovesSpawnPoints = false;
                }
            }

            if (list.Count == 0)
                return;

            // A pasted crate costs one operation per item it holds, contents included (object-setup-persistence Q15).
            if (IsThrottled(conn, Math.Max(list.Count, commands.Sum(MapEditorSandboxRules.OperationCost))))
                return;

            _commandService.ExecuteCompound(list, conn.ClientId);
            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, true);

            // A room says what it built and what it couldn't, so a drawn room never looks like it did nothing.
            foreach (IMapEditorCommand command in list)
            {
                if (command is BuildRoomCommand room)
                    TargetToast(conn, room.Summary);
                else if (command is MoveCellsCommand { Refusal: not null } refused)
                    TargetToast(conn, refused.Refusal);
            }
        }

        /// <summary>Sandbox players share one edit budget across every edit RPC (sandbox-server §6).</summary>
        private bool IsThrottled(NetworkConnection conn, int operations)
        {
            if (!MapEditorPermissions.IsSandboxPlayer(conn)
                || _rateLimiter.TryConsume(conn.ClientId, operations, Time.unscaledTimeAsDouble))
                return false;

            Log.Warning(this, "Throttled map edits from client {clientId} ({count} operations)",
                Logs.ServerOnly, conn.ClientId, operations);
            TargetToast(conn, "Slow down: too many edits at once. Try again in a few seconds.");
            return true;
        }

        /// <summary>Sandbox players may only undo their own edits; admins and hosts undo anything.</summary>
        private static int UndoActor(NetworkConnection conn) =>
            MapEditorPermissions.IsSandboxPlayer(conn) ? conn.ClientId : MapEditorUndoStack.AnyOwner;

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcUndo(NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            if (!_commandService.Undo(UndoActor(conn)) && _commandService.UndoDepth > 0)
                TargetToast(conn, "Someone else edited since your last change, so there's nothing of yours to undo.");
            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, true);
            TargetRefreshAreaProperties(conn);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcRedo(NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            if (!_commandService.Redo(UndoActor(conn)) && _commandService.RedoDepth > 0)
                TargetToast(conn, "The next redo is someone else's change.");
            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, true);
            TargetRefreshAreaProperties(conn);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcMoveObject(string assetName, Vector3 from, Vector3 to, Direction direction, bool isItem,
            NetworkConnection conn = null)
        {
            if (!RpcInput.IsInStation(from) || !RpcInput.IsInStation(to) || !MapEditorPermissions.TryAuthorize(conn))
                return;

            if (MapEditorPermissions.IsSandboxPlayer(conn) && MapEditorSandboxRules.IsDeniedAsset(assetName))
            {
                TargetToastFor(conn, MapEditorSandboxRules.DeniedMessage, 4f);
                return;
            }

            if (IsThrottled(conn, 1))
                return;

            IMapEditorCommand command = isItem
                ? new MoveItemCommand(assetName, from, to, direction)
                : new MoveTileCommand(assetName, from, to, direction);

            // A refused move changes nothing and adds no undo step (tech-debt P2.4).
            bool moved = _commandService.Execute(command, conn.ClientId);
            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, true);
            TargetToast(conn, moved ? "Moved object." : "Can't move that there.");
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcRequestUndoState(NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            TargetSyncUndoState(conn, _commandService.UndoDepth, _commandService.RedoDepth, false);
            TargetRememberTemplate(conn, EditingTemplateName);
            TargetSaveState(conn, EditingTemplateName, _commandService.HasUnsavedChanges);
            TargetCapabilities(conn, MapEditorPermissions.CapabilitiesFor(conn));
        }

        /// <summary>Hides what this player can't use: persistence, the invincibility setting, denied palette entries.</summary>
        [TargetRpc]
        private void TargetCapabilities(NetworkConnection conn, MapEditorCapabilities capabilities)
        {
            _catalog.HideSandboxDenied = capabilities.RestrictedPalette;
            if (!capabilities.Invincibility)
                _viewModel.Invincible = false;
            _viewModel.SetCapabilities(capabilities);
        }

        [TargetRpc]
        private void TargetRememberTemplate(NetworkConnection conn, string name)
        {
            _lastQuickSaveName = name;
            _viewModel.SaveMapName = string.IsNullOrEmpty(name) ? "Untitled Map" : name;
        }

        [TargetRpc]
        private void TargetSyncUndoState(NetworkConnection conn, int undoDepth, int redoDepth, bool mapChanged)
        {
            if (mapChanged)
            {
                _viewModel.ValidationStale = true;
                _validationDueTime = Time.unscaledTime + ValidationDebounceSeconds;
                _viewModel.MarkUnsaved();
            }
            _viewModel.SetUndoState(undoDepth, redoDepth);
        }

        /// <summary>The load toast when assets or settings didn't come through, or a newer version saved the map; null otherwise.</summary>
        public static string DescribeLoad(string mapName, string skipped, bool savedByNewerVersion)
        {
            if (skipped == null && !savedByNewerVersion)
                return null;

            string what = skipped != null ? $"this version doesn't have {skipped}. They were left out" : "it was saved by a newer version, so some settings may be missing";
            string also = skipped != null && savedByNewerVersion ? ". It was also saved by a newer version, so other settings may be missing" : "";
            return $"Loaded {mapName}, but {what}{also}. Saving over the map makes that permanent; save under a new name to keep the original.";
        }

        /// <summary>"3 × OldLamp, 1 × RemovedChair" for the load summary, or null when nothing was skipped.</summary>
        public static string DescribeSkipped(IReadOnlyDictionary<string, int> skipped)
        {
            if (skipped == null || skipped.Count == 0)
                return null;

            const int shown = 4;
            IEnumerable<string> parts = skipped
                .OrderByDescending(pair => pair.Value)
                .Take(shown)
                .Select(pair => $"{pair.Value} × {pair.Key}");
            string text = string.Join(", ", parts);
            return skipped.Count > shown ? $"{text} and {skipped.Count - shown} more kinds" : text;
        }

        [TargetRpc]
        private void TargetToastFor(NetworkConnection conn, string message, float seconds)
        {
            _viewModel.ShowToast(message);
            _toastTimer = seconds;
        }

        [TargetRpc]
        private void TargetToast(NetworkConnection conn, string message)
        {
            _viewModel.ShowToast(message);
            _toastTimer = 1.6f;
        }

        [TargetRpc]
        private void TargetToastAs(NetworkConnection conn, string message, float seconds, MapEditorToastKind kind)
        {
            _viewModel.ShowToast(message, kind);
            _toastTimer = seconds;
        }
    }
}
