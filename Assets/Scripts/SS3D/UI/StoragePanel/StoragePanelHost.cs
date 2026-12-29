using SS3D.Systems.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile.MapEditor;
using SS3D.UI.MachineInterface;
using SS3D.UI.Shell;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// On-demand storage panel host (design doc: Documents/design/inventory-storage.md §6). Unlike
    /// MachineInterfaceHost (deliberately single-panel), this host manages any number of
    /// simultaneously open panels — backpack, a world locker, and a nested lockbox opened from that
    /// locker can all be visible side by side, per the imported "Looting Scene" mockup.
    /// <para>
    /// Self-bootstraps the same way MainHudSubSystem/ScreenEffectsSubSystem do rather than living on a
    /// scene/prefab GameObject — hand-editing scene/prefab YAML outside the Unity Editor isn't safe.
    /// </para>
    /// <para>
    /// Binds to the local player's ContainerViewer (replacing the old condemned ContainerView) so a
    /// panel opens/closes automatically whenever the server-authoritative open/close RPCs fire —
    /// whether that request came from this host (gear strip / world container click) or any other
    /// source.
    /// </para>
    /// <para>
    /// Observes <see cref="MachineInterfaceSubSystem"/> open/close like Main HUD and hides the panel
    /// layer while a machine UI is up (does not close panels — they return when MI closes).
    /// </para>
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class StoragePanelHost : SubSystem, ISessionScoped
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (StandaloneSceneMarker.IsLoaded)
            {
                return;
            }

            if (SubSystems.TryGet(out StoragePanelHost _))
            {
                return;
            }

            GameObject host = new(nameof(StoragePanelHost));
            SessionScope.KeepAcrossScenes(host, typeof(StoragePanelHost));
            host.AddComponent<UIDocument>();
            host.AddComponent<StoragePanelHost>();
        }

        [SerializeField] private UIDocument _document;
        [SerializeField] private StyleSheet _storagePanelStyle;
        [SerializeField] private StyleSheet _inventorySlotStyle;

        private readonly Dictionary<AttachedContainer, StoragePanelView> _openPanels = new();
        private readonly Dictionary<AttachedContainer, VisualElement> _pendingAnchors = new();
        private readonly List<HudDropTarget> _hudDropTargets = new();
        private readonly List<HudDropTarget> _characterDropTargets = new();

        private VisualElement _root;
        private VisualElement _panels; // The open panels' parent: a HudFrame drawing them at the HudSettings scale.
        private StoragePanelLayout _layout;
        private HumanInventory _localInventory;

        // Active drag state (panel slot and/or HUD-origin drag).
        private StoragePanelView _dragSourcePanel;
        private StorageSlot _dragSourceSlot;
        private Item _dragItem;
        private AttachedContainer _dragSourceContainer;
        private VisualElement _dragGhost;
        private Image _dragGhostIcon;
        private StorageDropHighlight _dropHighlight;

        private SessionModalWatch _modals;

        protected override void OnAwake()
        {
            base.OnAwake();
            _modals = new SessionModalWatch(HandleModalsChanged);

            if (_document == null)
            {
                _document = GetComponent<UIDocument>();
            }

            if (!TryEnsureAssets())
            {
                enabled = false;
                return;
            }

            BuildRoot();
            InputInterface.RegisterDocument(_document);
            SessionScope.Register(this);
            ScreenProjector.EachFrame(this, TrackWorld);
        }

        protected override void OnStart()
        {
            base.OnStart();
            _modals.Follow();
            EnsureMenuSubscription();
        }

        private void Update()
        {
            // MI and the map editor may bootstrap after this host — keep trying until subscribed (same as MainHudSubSystem).
            _modals.Follow();
            EnsureMenuSubscription();

            // Stack merges and spends change only an item's synced count, not container contents (no event). The compact
            // setting and the slots a panel hangs from are read here too, so a change shows without a subscription.
            bool compact = HudSettings.Current.CompactStoragePanels; // The grid alone, no header (off by default).
            foreach (StoragePanelView panel in _openPanels.Values)
            {
                panel.RefreshStackCounts();
                panel.RefreshPending(_localInventory != null ? _localInventory.Pending : null);
                panel.Compact = compact;
                _layout.Track(panel);
            }
        }

        private void TrackWorld(ScreenProjector screen)
        {
            foreach (StoragePanelView panel in _openPanels.Values)
            {
                _layout.TrackWorld(screen, panel);
            }
        }

        protected override void OnDestroyed()
        {
            SessionScope.Unregister(this);
            _modals.Forget();
            CleanupDrag();
            UnsubscribeMenu();
            InputInterface.UnregisterDocument(_document);
            base.OnDestroyed();
        }

        private bool TryEnsureAssets()
        {
            StoragePanelAssetCatalog catalog =
                Resources.Load<StoragePanelAssetCatalog>(StoragePanelAssetPaths.ResourcesCatalogName);
            if (catalog == null)
            {
#if UNITY_EDITOR
                EnsureEditorAssets();
                if (_storagePanelStyle != null)
                {
                    ApplyDocumentPanelSettings(null);
                    return true;
                }
#endif
                Debug.LogError(
                    $"StoragePanelHost could not load Resources/{StoragePanelAssetPaths.ResourcesCatalogName}. "
                    + "Run SS3D → Data → Rebuild All UI Catalogs and commit the asset.",
                    this);
                return false;
            }

            if (!catalog.HasRequiredAssets(out string missingField))
            {
                Debug.LogError(
                    $"StoragePanelAssetCatalog is missing required assets ({missingField}). "
                    + "Run SS3D → Data → Rebuild All UI Catalogs.",
                    this);
                return false;
            }

            _storagePanelStyle = catalog.StoragePanelStyle;
            _inventorySlotStyle = catalog.InventorySlotStyle;
            ApplyDocumentPanelSettings(catalog.PanelSettings);
            return true;
        }

        private void ApplyDocumentPanelSettings(PanelSettings panelSettings)
        {
            if (_document == null)
            {
                return;
            }

            if (_document.panelSettings == null && panelSettings != null)
            {
                _document.panelSettings = panelSettings;
            }
            if (SubSystems.TryGet(out PlayerSettingsSubSystem playerSettings)) playerSettings.RegisterUiPanel(_document.panelSettings);

            // Above the persistent Main HUD (-10), and below the shell's document (0), so the interaction menus, examine
            // and the Search view open on top of the panels (owner, 2026-12-26). At 0 too, the later document won.
            _document.sortingOrder = -5;
        }

        private void BuildRoot()
        {
            _root = _document.rootVisualElement;
            _root.styleSheets.Add(_storagePanelStyle);
            _root.styleSheets.Add(_inventorySlotStyle);
            _root.style.position = UnityEngine.UIElements.Position.Absolute;
            _root.style.left = 0;
            _root.style.top = 0;
            _root.style.right = 0;
            _root.style.bottom = 0;
            _root.pickingMode = PickingMode.Ignore;
            _panels = HudFrame.Screen(_root, HudElement.StoragePanels, HudPush.None);
            _layout = new StoragePanelLayout(_panels, _openPanels.Values);
            _dropHighlight = new StorageDropHighlight(_openPanels.Values, _hudDropTargets.Concat(_characterDropTargets),
                (item, target) => target.Takes != null ? target.Takes(item) : InventoryDrop.Takes(item, target.GetItem?.Invoke()) || TryResolveHudDrop(item, target, out _, out _));
            ApplyMachineUiVisibility();
        }

        private InputSubSystem _menuInput;
        private bool _menuOpen;

        /// <summary>
        /// The in-round (Escape) menu hides this like a machine panel does. Its signal is the Menu input context
        /// being pushed, so typing in the menu's chat (TextEntry on top) keeps it hidden.
        /// </summary>
        private void EnsureMenuSubscription()
        {
            if (_menuInput != null || !SubSystems.TryGet(out InputSubSystem input))
            {
                return;
            }

            _menuInput = input;
            _menuInput.ContextsChanged += HandleInputContextsChanged;
            HandleInputContextsChanged();
        }

        private void UnsubscribeMenu()
        {
            if (_menuInput == null)
            {
                return;
            }

            _menuInput.ContextsChanged -= HandleInputContextsChanged;
            _menuInput = null;
        }

        private void HandleInputContextsChanged()
        {
            bool open = _menuInput != null && _menuInput.IsContextPushed(InputContext.Menu);
            if (open == _menuOpen)
            {
                return;
            }

            _menuOpen = open;
            ApplyMachineUiVisibility();
        }

        /// <summary>
        /// The machine UI or the map editor opened or closed; both hide storage panels like the Main HUD does (tech-debt
        /// P2.7; P7.2 replaces both copies with one visibility arbiter), and an open one ends any drag.
        /// </summary>
        private void HandleModalsChanged()
        {
            if (_modals.AnyOpen)
            {
                CleanupDrag();
            }

            ApplyMachineUiVisibility();
        }

        /// <summary>
        /// Hide open storage panels while machine UI, the Escape menu or the map editor is up (same suppress as Main HUD).
        /// Panels stay bound and return when it closes — do not tear them down here.
        /// </summary>
        private void ApplyMachineUiVisibility()
        {
            if (_root == null)
            {
                return;
            }

            _root.style.display = _modals.AnyOpen || _menuOpen ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private ContainerViewer _boundViewer;
        private ContainerViewer.ContainerEventHandler _boundOpenedHandler;

        /// <summary>
        /// Called by MainHudSubSystem once it resolves the local player's ContainerViewer (same
        /// binding moment as HumanInventory/Hands) — Systems-layer code must not depend on a UI
        /// assembly, so this host can't discover its own local player the way MainHudSubSystem does;
        /// it piggybacks on that already-correct lifecycle instead of duplicating it.
        /// </summary>
        public void BindContainerViewer(ContainerViewer viewer)
        {
            _modals.Follow();
            EnsureMenuSubscription();

            if (_boundViewer == viewer)
            {
                return;
            }

            UnbindContainerViewer();

            _boundViewer = viewer;
            _localInventory = viewer.inventory;
            _boundOpenedHandler = container => HandleContainerOpened(viewer, container);
            viewer.OnContainerOpened += _boundOpenedHandler;
            viewer.OnContainerClosed += HandleContainerClosed;
        }

        /// <summary>Called by MainHudSubSystem when the local player unbinds (respawn, disconnect).</summary>
        public void UnbindContainerViewer()
        {
            if (_boundViewer != null)
            {
                _boundViewer.OnContainerOpened -= _boundOpenedHandler;
                _boundViewer.OnContainerClosed -= HandleContainerClosed;
            }

            _boundViewer = null;
            _boundOpenedHandler = null;
            _localInventory = null;
            ClearHudDropTargets();

            foreach (AttachedContainer container in new List<AttachedContainer>(_openPanels.Keys))
            {
                ClosePanel(container);
            }
        }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Clears;

        /// <summary>
        /// This host lives across scenes, and leaving to the main menu doesn't always reach
        /// <see cref="UnbindContainerViewer"/> (the local body's ownership is already gone when it
        /// despawns). Once the session ends (<see cref="SessionScope"/>) every container is gone, so drop whatever panels and drag
        /// state are left rather than leave them drawn over the launcher.
        /// </summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _openPanels.Count;
            _modals.Forget();
            CleanupDrag();
            UnbindContainerViewer();
            _pendingAnchors.Clear();

            // Panels whose container was destroyed before the close could run.
            foreach (StoragePanelView view in new List<StoragePanelView>(_openPanels.Values))
            {
                view.RemoveFromHierarchy();
            }

            _openPanels.Clear();
            _layout.ResetCascade();

            return found;
        }

        /// <summary>
        /// Registers Main HUD slots (equipment / gear / hands) as peers for panel↔HUD drag-drop.
        /// Cleared on unbind; MainHudSubSystem re-registers after each equipment refresh.
        /// </summary>
        public void SetHudDropTargets(IEnumerable<HudDropTarget> targets)
        {
            _hudDropTargets.Clear();
            if (targets != null)
            {
                _hudDropTargets.AddRange(targets);
            }
        }

        public void ClearHudDropTargets()
        {
            _hudDropTargets.Clear();
        }

        /// <summary>The slots of the other character's Search view while it is open, or null once it closes.</summary>
        public void SetCharacterDropTargets(IEnumerable<HudDropTarget> targets)
        {
            _characterDropTargets.Clear();
            _characterDropTargets.AddRange(targets ?? Enumerable.Empty<HudDropTarget>());
        }

        /// <summary>
        /// Requests opening a container's panel over the slot it is opened from (a HUD well, a panel's cell; null for
        /// none on screen). The actual open still round-trips through ContainerViewer/the server, same as every other
        /// container-open path; the slot is kept until the OnContainerOpened callback fires (StoragePanelLayout).
        /// </summary>
        public void RequestOpenNear(ContainerViewer viewer, AttachedContainer container, VisualElement anchor)
        {
            if (_openPanels.ContainsKey(container))
            {
                return;
            }

            _pendingAnchors[container] = anchor;
            viewer.CmdShowContainerUI(container);
        }

        /// <summary>Glyph for the corner open button on container items; Main HUD hands over its catalog sprite.</summary>
        public Sprite OpenStorageIcon { get; set; }

        /// <summary>A panel opened or closed: open buttons (HUD and panels) re-read <see cref="IsOpen"/>.</summary>
        public event Action PanelsChanged;

        public bool IsOpen(AttachedContainer container) => container != null && _openPanels.ContainsKey(container);

        /// <summary>The open button: closes the container's panel if it is open, else opens it over the slot.</summary>
        public void ToggleNear(ContainerViewer viewer, AttachedContainer container, VisualElement anchor)
        {
            if (IsOpen(container))
            {
                RequestClose(viewer, container);
                return;
            }

            RequestOpenNear(viewer, container, anchor);
        }

        /// <summary>Player-initiated close (× button) — tears the panel down locally and notifies the server.</summary>
        public void RequestClose(ContainerViewer viewer, AttachedContainer container)
        {
            ClosePanel(container);
            viewer.CmdContainerClose(container);
        }

        private void HandleContainerOpened(ContainerViewer viewer, AttachedContainer container)
        {
            if (_openPanels.ContainsKey(container))
            {
                return;
            }

            _pendingAnchors.TryGetValue(container, out VisualElement anchor);
            _pendingAnchors.Remove(container);

            StoragePanelView view = new(OpenStorageIcon) { Anchor = anchor, Compact = HudSettings.Current.CompactStoragePanels };
            view.CloseRequested += () => RequestClose(viewer, container);
            view.SlotDragStarted += HandleSlotDragStarted;
            view.SlotDragMoved += HandleSlotDragMoved;
            view.SlotDragEnded += HandleSlotDragEnded;
            view.SlotClicked += HandleSlotClicked;
            view.SlotOpenRequested += HandleSlotNestedOpenRequested;
            view.SlotContextRequested += HandleSlotContextRequested;
            view.OpenKeyHeld = () => OpenClickInput.IsModifierHeld(_menuInput);
            view.Bind(container);

            _panels.Add(view);
            _layout.Open(view);
            _openPanels[container] = view;
            container.OpenPanel = view;
            NotifyPanelsChanged();
        }

        private void NotifyPanelsChanged()
        {
            foreach (StoragePanelView panel in _openPanels.Values)
            {
                panel.RefreshOpenButtons(IsOpen);
            }

            PanelsChanged?.Invoke();
        }

        private void HandleContainerClosed(AttachedContainer container)
        {
            ClosePanel(container);
        }

        private void ClosePanel(AttachedContainer container)
        {
            if (!_openPanels.TryGetValue(container, out StoragePanelView view))
            {
                return;
            }

            // Closing the panel a drag started from takes the source slot and its pointer capture with it, so the
            // release never arrives and the ghost would stay on screen until the next drag or focus loss.
            if (ReferenceEquals(_dragSourcePanel, view))
            {
                CleanupDrag();
            }

            ((IContainerPanel)view).Close();
            _openPanels.Remove(container);

            if (ReferenceEquals(container.OpenPanel, view))
            {
                container.OpenPanel = null;
            }

            NotifyPanelsChanged();
        }

        // --- Drag and drop -------------------------------------------------------------------------
        // Screen-space slot-to-slot dragging is a new UITK pointer-capture implementation, not the
        // world-space InteractionTier.Combine grammar — see the architecture effort doc's "Scope
        // decisions" for why. StorageDropHighlight colours the slots meanwhile.

        private void HandleSlotDragStarted(StoragePanelView panel, StorageSlot slot, Vector2 position)
        {
            BeginDrag(slot.BoundItem, panel.Container, panel, slot, position);
        }

        /// <summary>Starts a drag that originated on a Main HUD slot (equipment / gear / hand).</summary>
        public void BeginHudDrag(Item item, AttachedContainer sourceContainer, Vector2 position)
        {
            BeginDrag(item, sourceContainer, null, null, position);
        }

        /// <summary>Pointer moved during a HUD-originated drag.</summary>
        public void MoveHudDrag(Vector2 position)
        {
            HandleSlotDragMoved(position);
        }

        /// <summary>Pointer released during a HUD-originated drag.</summary>
        public void EndHudDrag(Vector2 releasePosition)
        {
            TryCompleteTransfer(releasePosition);
            CleanupDrag();
        }

        private void BeginDrag(
            Item item,
            AttachedContainer sourceContainer,
            StoragePanelView sourcePanel,
            StorageSlot sourceSlot,
            Vector2 position)
        {
            if (item == null || sourceContainer == null)
            {
                return;
            }

            // A drag whose release never arrived (released while the window was unfocused) would
            // otherwise leave its ghost drawn with nothing referencing it, across scenes too.
            CleanupDrag();

            _dragItem = item;
            _dragSourceContainer = sourceContainer;
            _dragSourcePanel = sourcePanel;
            _dragSourceSlot = sourceSlot;

            _dragGhost = new VisualElement();
            _dragGhost.AddToClassList("storage-drag-ghost");
            _dragGhost.pickingMode = PickingMode.Ignore;

            _dragGhostIcon = new Image { sprite = item.ItemSprite, pickingMode = PickingMode.Ignore };
            _dragGhostIcon.AddToClassList("storage-drag-ghost__icon");
            _dragGhost.Add(_dragGhostIcon);

            // In the shell's overlay, so it stays in sight over what is drawn above the panels (the Search view).
            _dragGhost.styleSheets.Add(_storagePanelStyle);
            (SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Overlay, out VisualElement overlay) ? overlay : _root).Add(_dragGhost);
            PositionGhost(position);
            _dropHighlight.Begin(item, sourceContainer, sourceSlot);
        }

        private void HandleSlotDragMoved(Vector2 position)
        {
            if (_dragGhost == null)
            {
                return;
            }

            PositionGhost(position);
            UpdateDropHighlight(position);
        }

        private void HandleSlotDragEnded(StoragePanelView sourcePanel, StorageSlot sourceSlot, Vector2 releasePosition)
        {
            TryCompleteTransfer(releasePosition);
            CleanupDrag();
        }

        private void TryCompleteTransfer(Vector2 releasePosition)
        {
            if (_dragItem == null || _localInventory == null)
            {
                return;
            }

            // The Search view is drawn over the panels and the HUD, so its slots come first.
            if (HitTestCharacter(releasePosition) is { } characterSlot)
            {
                if (characterSlot.Takes(_dragItem))
                {
                    characterSlot.Drop(_dragItem);
                }

                return;
            }

            (StoragePanelView targetPanel, StorageSlot targetSlot) = HitTestPanels(releasePosition);
            if (targetPanel != null && targetSlot != null)
            {
                // Panel slot under the pointer owns the drop — including the source slot (cancel) and
                // invalid targets. Never fall through to HUD or world.
                if (targetSlot != _dragSourceSlot && InventoryDrop.TryDrop(_dragItem, targetSlot.BoundItem))
                {
                    return;
                }

                if (targetSlot != _dragSourceSlot
                    && targetPanel.Container.CanContainItemAtPosition(_dragItem, targetSlot.Position))
                {
                    _localInventory.ClientTransferItem(_dragItem, targetSlot.Position, targetPanel.Container);
                }

                return;
            }

            HudDropTarget hudTarget = HitTestHud(releasePosition);
            if (hudTarget?.Element != null)
            {
                if (hudTarget.Container != null
                    && hudTarget.Container != _dragSourceContainer
                    && !InventoryDrop.TryDrop(_dragItem, hudTarget.GetItem?.Invoke())
                    && TryResolveHudDrop(_dragItem, hudTarget, out AttachedContainer dropContainer, out Vector2Int dropPosition))
                {
                    _localInventory.ClientTransferItem(_dragItem, dropPosition, dropContainer);
                }

                return;
            }

            // Over any interface but not a slot (a panel's header, a gap between wells, a window): cancel, the item never
            // goes on the floor behind it (owner, 2026-12-26). Do not use InputInterface.IsPointerOverInterface():
            // leftover uGUI canvases often keep it true and would block every world drop.
            if (IsOverOpenPanel(releasePosition) || _root.panel?.Pick(releasePosition) != null)
            {
                return;
            }

            TryPlaceDraggedItemInWorld();
        }

        /// <summary>
        /// Camera-raycasts the current pointer into the world and requests a DropInteraction-equivalent
        /// placement via <see cref="HumanInventory.ClientPlaceItemInWorld"/>.
        /// </summary>
        private void TryPlaceDraggedItemInWorld()
        {
            if (_dragItem == null || _localInventory == null)
            {
                return;
            }

            Camera camera = ResolveGameplayCamera();
            if (camera == null)
            {
                return;
            }

            Ray ray = camera.ScreenPointToRay(InputInterface.GetPointerScreenPosition());
            // Match gameplay interaction rays: hit whatever the camera sees (tiles are often not on Default).
            if (!Physics.Raycast(ray, out RaycastHit hit, 100f, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers), QueryTriggerInteraction.Ignore))
            {
                return;
            }

            _localInventory.ClientPlaceItemInWorld(_dragItem, hit.point, hit.normal);
        }

        private static Camera ResolveGameplayCamera()
        {
            if (SubSystems.TryGet(out CameraSubSystem cameras)
                && cameras.PlayerCamera != null
                && cameras.PlayerCamera.TryGetComponent(out Camera playerCamera))
            {
                return playerCamera;
            }

            return Camera.main;
        }

        private bool IsOverOpenPanel(Vector2 panelPosition)
        {
            foreach (StoragePanelView panel in _openPanels.Values)
            {
                if (panel != null && panel.worldBound.Contains(panelPosition))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A click on a panel slot does what a click on a HUD slot does: with the active hand empty it takes the item,
        /// with something held it stores that item in an empty slot it fits, or inside a container item in the slot,
        /// else nothing (<see cref="HumanInventory.ClientInteractWithContainerSlot"/>). Container items open from their
        /// corner button instead of the design's double-click (inventory-storage.md §6, §7), so a click acts at once.
        /// </summary>
        private void HandleSlotClicked(StoragePanelView panel, StorageSlot slot)
        {
            if (_localInventory == null || panel.Container == null)
            {
                return;
            }

            if (!HeldItemUse.TryOn(_localInventory, slot.BoundItem))
            {
                _localInventory.ClientInteractWithContainerSlot(panel.Container, slot.Position);
            }
        }

        /// <summary>Right press on a stored item: its interactions, as a row over the cell.</summary>
        private void HandleSlotContextRequested(StoragePanelView panel, StorageSlot slot)
        {
            if (_localInventory != null && _localInventory.TryGetComponent(out InteractionController controller))
            {
                controller.ShowInventoryItemInteractions(slot.BoundItem, slot.worldBound);
            }
        }

        /// <summary>The slot's open button: toggles the container item's panel, stacked above this one.</summary>
        private void HandleSlotNestedOpenRequested(StoragePanelView panel, StorageSlot slot)
        {
            if (_boundViewer == null || panel.Container == null || !ItemStorage.TryGetStorageOn(slot.BoundItem, out AttachedContainer nested))
            {
                return;
            }

            if (IsOpen(nested))
            {
                RequestClose(_boundViewer, nested);
                return;
            }

            // A box in a box stacks above the panel it was opened from (inventory-storage.md §7: one level at a time).
            RequestOpenNear(_boundViewer, nested, slot);
        }

        private void PositionGhost(Vector2 position)
        {
            // Centred on the pointer: the ghost is a 48 px cell (StoragePanel.uss).
            _dragGhost.style.left = position.x - (StoragePanelView.SlotSizePx * 0.5f);
            _dragGhost.style.top = position.y - (StoragePanelView.SlotSizePx * 0.5f);
        }

        private void UpdateDropHighlight(Vector2 position)
        {
            // A cell covers what is under its panel, as a drop there does.
            (_, StorageSlot slot) = HitTestPanels(position);
            _dropHighlight.Point(HitTestCharacter(position)?.Element ?? slot ?? HitTestHud(position)?.Element);
        }

        private bool TryResolveHudDrop(
            Item item,
            HudDropTarget target,
            out AttachedContainer dropContainer,
            out Vector2Int position)
        {
            dropContainer = null;
            position = default;
            if (target?.Container == null || item == null)
            {
                return false;
            }

            dropContainer = target.Container;
            Hands hands = _localInventory != null ? _localInventory.Hands : null;
            if (hands != null
                && target.Container.Type == ContainerType.Hand
                && TwoHandedWeaponRules.TryResolveHandContainerForItem(hands, item, target.Container, out AttachedContainer routed)
                && routed != null)
            {
                dropContainer = routed;
            }

            if (dropContainer.CanContainItemAtPosition(item, target.Position))
            {
                position = target.Position;
                return true;
            }

            return dropContainer.TryFindPositionFor(item, out position);
        }

        private (StoragePanelView panel, StorageSlot slot) HitTestPanels(Vector2 position)
        {
            foreach (StoragePanelView panel in _openPanels.Values)
            {
                StorageSlot slot = panel.HitTestSlot(position);
                if (slot != null && !IsCovered(slot, position))
                {
                    return (panel, slot);
                }
            }

            return (null, null);
        }

        /// <summary>By what is picked, not by bounds: a closed view's slots keep theirs.</summary>
        private HudDropTarget HitTestCharacter(Vector2 position)
        {
            VisualElement picked = _characterDropTargets.Count > 0 ? _root.panel?.Pick(position) : null;
            return picked == null ? null : _characterDropTargets.Find(target => target.Element == picked || target.Element.Contains(picked));
        }

        private bool IsCovered(VisualElement slot, Vector2 position) => PointerCover.Covers(_root.panel?.Pick(position), slot);

        private HudDropTarget HitTestHud(Vector2 position)
        {
            foreach (HudDropTarget target in _hudDropTargets)
            {
                if (target?.Element != null && target.Element.worldBound.Contains(position) && !IsCovered(target.Element, position))
                {
                    return target;
                }
            }

            return null;
        }

        /// <summary>
        /// Tabbing out mid-drag means the mouse release happens outside the game and never reaches
        /// UI Toolkit, so drop the drag and the capture its source slot still holds.
        /// </summary>
        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus || _dragGhost == null)
            {
                return;
            }

            ReleaseMouseCapture(_root?.panel);
            foreach (HudDropTarget target in _hudDropTargets)
            {
                ReleaseMouseCapture(target.Element?.panel);
            }

            CleanupDrag();
        }

        private static void ReleaseMouseCapture(IPanel panel)
        {
            panel?.GetCapturingElement(PointerId.mousePointerId)?.ReleasePointer(PointerId.mousePointerId);
        }

        private void CleanupDrag()
        {
            _dropHighlight?.Clear();
            _dragGhost?.RemoveFromHierarchy();
            _dragGhost = null;
            _dragGhostIcon = null;
            _dragSourcePanel = null;
            _dragSourceSlot = null;
            _dragItem = null;
            _dragSourceContainer = null;
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor-only fallback when the Resources catalog is missing (pre-rebuild iteration).
        /// Player builds never hit this path.
        /// </summary>
        private void EnsureEditorAssets()
        {
            if (_storagePanelStyle == null)
            {
                _storagePanelStyle = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(
                    StoragePanelAssetPaths.StoragePanelStyle);
            }

            if (_inventorySlotStyle == null)
            {
                _inventorySlotStyle = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(
                    StoragePanelAssetPaths.InventorySlotStyle);
            }

            if (_document != null && _document.panelSettings == null)
            {
                _document.panelSettings = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(
                    StoragePanelAssetPaths.PanelSettings);
            }
        }
#endif
    }
}
