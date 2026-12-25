using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.TileMapCreator;
using SS3D.Systems.Tile.Validation;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>How a toast reads: news, a thing that worked, or a thing that didn't.</summary>
    public enum MapEditorToastKind
    {
        Info,
        Success,
        Error,
    }

    /// <summary>
    /// View-model state for the map editor UI.
    /// </summary>
    public sealed class MapEditorViewModel : IMapEditorAmounts
    {
        public string AreaRoomName { get; set; } = "New room";
        public ushort AreaRoomId { get; set; }
        /// <summary>The templates stand in the library's place, so whichever tab was open behind them takes no input.</summary>
        public bool ShowsTemplates => CurrentTool == MapEditorTool.Templates;
        public bool IsRoomCategory => CurrentSubcategory == MapEditorSubcategory.Rooms && !ShowsTemplates;
        public bool IsFloorPaintCategory => CurrentSubcategory == MapEditorSubcategory.FloorPaint && !ShowsTemplates;
        public bool IsWallPanelCategory => CurrentSubcategory == MapEditorSubcategory.WallPanels && !ShowsTemplates;

        private WallPanelKind _wallPanelKind = WallPanelKind.Metal;

        /// <summary>The panelling Wall Panels fits (Construction's <c>WallPanels</c>).</summary>
        public WallPanelKind WallPanelKind
        {
            get => _wallPanelKind;
            set
            {
                _wallPanelKind = value;
                WallPanelLabel = "Panel: " + MapEditorWallPanelCatalog.DisplayName(value);
                UpdateHint();
            }
        }

        /// <summary>"Panel: Wood", for the cursor badge.</summary>
        public string WallPanelLabel { get; private set; } = "Panel: " + MapEditorWallPanelCatalog.DisplayName(WallPanelKind.Metal);

        private byte _floorPaintColor = 1;

        /// <summary>The palette colour Tile Paints paints with (<see cref="FloorVisuals.FloorPaint"/>).</summary>
        public byte FloorPaintColor
        {
            get => _floorPaintColor;
            set
            {
                _floorPaintColor = value;
                FloorPaintLabel = "Paint: " + FloorVisuals.FloorPaint.NameOf(value);
                UpdateHint();
            }
        }

        /// <summary>"Paint: Blue", for the cursor badge.</summary>
        public string FloorPaintLabel { get; private set; } = "Paint: " + FloorVisuals.FloorPaint.NameOf(1);
        public MapEditorTool CurrentTool { get; set; } = MapEditorTool.Edit;
        public MapEditorMode CurrentMode { get; set; } = MapEditorMode.Upper;
        public MapEditorSubcategory CurrentSubcategory { get; set; } = MapEditorSubTabs.Default;
        /// <summary>Decides which sub-tabs are drawn (empty ones are not); null draws every row the sandbox allows.</summary>
        public MapEditorCatalog Catalog { get; set; }
        public string SearchText { get; set; } = string.Empty;
        /// <summary>A non-empty search shows matches from every tab instead of the open sub-tab.</summary>
        public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
        public GenericObjectSo SelectedAsset { get; set; }
        public MapEditorCatalogEntry SelectedEntry { get; set; }
        public bool HideUI { get; set; }
        public bool DebugOverlay { get; set; }
        /// <summary>Light fixtures glow without grid power (server-wide; persists after closing the editor).</summary>
        public bool AlwaysPowerLights { get; set; }
        /// <summary>Builder takes no damage and walks on open space (persists after closing the editor).</summary>
        public bool Invincible { get; set; } = true;
        /// <summary>Lay a subfloor under anything placed where there is none (<see cref="MapEditorPlacementRules"/>).</summary>
        public bool AutoSubfloor { get; set; } = true;

        /// <summary>The room tool's wall: the last wall picked (windows aside), else the first in Walls &amp; Windows.</summary>
        public TileObjectSo RoomWall { get; private set; }
        public string RoomWallLabel { get; private set; }

        /// <summary>The room tool's floor: the last floor picked, else the first in Floors.</summary>
        public TileObjectSo RoomFloor { get; private set; }
        public string RoomFloorLabel { get; private set; }

        /// <summary>
        /// Remembers <paramref name="asset"/> as the room tool's wall or floor when it is one, as the room tool in a
        /// house builder uses the wall and floor you last picked. Returns whether it was. A window counts only when
        /// <paramref name="allowWindow"/> (picked with the room tool on), so placing windows never turns rooms to glass.
        /// </summary>
        public bool RememberRoomPart(MapEditorCatalogEntry entry, GenericObjectSo asset, bool allowWindow = false)
        {
            if (asset is not TileObjectSo tile)
                return false;

            switch (MapEditorPlacementRules.KindOf(tile))
            {
                case TurfKind.Wall when allowWindow || !IsWindow(tile):
                    RoomWall = tile;
                    RoomWallLabel = entry != null ? MapEditorCatalog.PlacingLabel(entry) : tile.NameString;
                    return true;
                case TurfKind.Floor:
                    RoomFloor = tile;
                    RoomFloorLabel = entry != null ? MapEditorCatalog.PlacingLabel(entry) : tile.NameString;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The sub-tabs whose picks the room tool takes as its wall or floor.</summary>
        public static bool IsRoomPartTab(MapEditorSubcategory subcategory) =>
            subcategory is MapEditorSubcategory.WallsAndWindows or MapEditorSubcategory.Floors;

        /// <summary>Windows are walls to the tile map, but a room is never built out of them by default.</summary>
        public static bool IsWindow(TileObjectSo tile) => MapEditorPlacementRules.IsWindow(tile);
        public float CameraFov { get; set; } = 72f;
        public float CameraZoomSpeed { get; set; } = 5f;
        public float CameraRotationSpeed { get; set; } = 4f;
        public int UndoDepth { get; set; }
        public int RedoDepth { get; set; }
        public string SelectedObjectHint { get; set; } = "Select the Edit tool to place this object";
        public MapValidationIssue[] ValidationIssues { get; private set; } = Array.Empty<MapValidationIssue>();
        public bool ValidationChecked { get; private set; }
        public string ValidationMode { get; private set; }
        public bool ValidationStale { get; set; }
        public int ValidationRevision { get; private set; }
        public int ValidationContext { get; private set; }

        public void SetValidation(MapValidationIssue[] issues, string mode, bool resetDismissed = false)
        {
            ValidationIssues = issues ?? Array.Empty<MapValidationIssue>();
            ValidationMode = mode;
            ValidationChecked = true;
            ValidationStale = false;
            ValidationRevision++;
            if (resetDismissed) ValidationContext++;
            NotifyChanged();
        }
        /// <summary>What the server lets this player use; full until the server answers on open.</summary>
        public MapEditorCapabilities Capabilities { get; private set; } = MapEditorCapabilities.Full;

        public void SetCapabilities(MapEditorCapabilities capabilities)
        {
            Capabilities = capabilities;
            if (ShowsTemplates && !CanUseTemplates)
                CurrentTool = MapEditorTool.Edit;
            if (!capabilities.Persistence && OpenPopover is "saveMenu" or "maps")
                OpenPopover = null;
            // A tab remembered from an admin session can be one this player may not see.
            if (MapEditorSubTabs.TryGet(CurrentSubcategory, out MapEditorSubTab open) && !IsSubTabShown(open))
            {
                SetMode(CurrentMode);
                return;
            }
            NotifyChanged();
        }

        public string ToastMessage { get; set; }
        public MapEditorToastKind ToastKind { get; private set; }
        public string OpenPopover { get; set; }

        /// <summary>The sub-tab the Substances amount popover was last built for: Liquids or Gases (<see cref="MapEditorSubstanceForm"/>).</summary>
        public MapEditorSubcategory SubstancePopoverFor { get; set; } = MapEditorSubcategory.Liquids;

        /// <summary>The select tool's grid selection, for its hint.</summary>
        public int SelectedTileCount { get; set; }

        /// <summary>The saved templates, the one held for placing, and the box being saved.</summary>
        public MapEditorTileGroups TileGroups { get; } = new();

        /// <summary>Templates are files on the server, for whoever may save maps there.</summary>
        public bool CanUseTemplates => Capabilities.Persistence && !Capabilities.RestrictedPalette;

        /// <summary>Edits since the last save, load or new map: what the save chip beside the save button shows.</summary>
        public bool UnsavedChanges { get; private set; }

        /// <summary>The map the editor is working on, as the server last said: saved or loaded under this name; null for a new map.</summary>
        public string LastSavedName { get; private set; }

        /// <summary>When this session last saved (local time); null until it does.</summary>
        public DateTime? LastSavedAt { get; private set; }

        /// <summary>An edit landed: the map now differs from its file.</summary>
        public void MarkUnsaved()
        {
            if (UnsavedChanges)
                return;

            UnsavedChanges = true;
            NotifyChanged();
        }

        /// <summary>The server's word on the map's file: a save (<paramref name="justSaved"/>), a load, a new map or opening the editor.</summary>
        public void SetSaveState(string name, bool unsaved, bool justSaved)
        {
            LastSavedName = string.IsNullOrWhiteSpace(name) ? null : name;
            UnsavedChanges = unsaved;
            LastSavedAt = justSaved ? DateTime.Now : unsaved ? LastSavedAt : null;
            NotifyChanged();
        }

        /// <summary>What the next placed gas marker writes, or what the marker form is editing.</summary>
        public GasMarkerRecord GasMarkerDraft { get; set; } = GasMarkerRecord.Default(GasMarkerKind.Source);

        private float _liquidLitres = MapEditorLiquids.DefaultLitres;

        /// <summary>Litres in the ball of liquid a click places.</summary>
        public float LiquidLitres
        {
            get => _liquidLitres;
            set
            {
                float litres = UnityEngine.Mathf.Clamp(value, MapEditorLiquids.LeastLitres, MapEditorLiquids.MostLitres);
                if (litres == _liquidLitres)
                    return;

                _liquidLitres = litres;
                LiquidLitresChanged?.Invoke();
            }
        }

        public event Action LiquidLitresChanged;

        private float _gasMoles = MapEditorGases.DefaultMoles;

        /// <summary>Moles in the cloud of gas a click places.</summary>
        public float GasMoles
        {
            get => _gasMoles;
            set
            {
                float moles = UnityEngine.Mathf.Clamp(value, MapEditorSubstances.LeastAmount, MapEditorSubstances.MostAmount);
                if (moles == _gasMoles)
                    return;

                _gasMoles = moles;
                GasMolesChanged?.Invoke();
            }
        }

        public event Action GasMolesChanged;

        public string SaveMapName { get; set; } = "Untitled Map";
        public Direction CurrentRotation { get; set; } = Direction.North;
        public MapEditorSaveTarget SaveTarget { get; set; } = MapEditorSaveTarget.LocalTemplate;
        public MapEditorPlacementMode PlacementMode { get; set; } = MapEditorPlacementMode.Normal;

        private readonly Dictionary<TileLayerCategory, bool> _layerCategoryVisibility = new();

        // Layers the editor hid by itself: Turfs on a Lower run tab (Cables, Gas Pipes, Disposal Pipes), and the x-ray
        // layers while a systems view is on. Each comes back when its reason ends; a manual toggle of it clears the claim.
        private readonly HashSet<TileLayerCategory> _autoHidden = new();

        /// <summary>Dimmed by a view of the runs under the floor: floors and upper objects, so they show (creative-mode §4).</summary>
        public static readonly IReadOnlyList<TileLayerCategory> SystemsViewXRayLayers = new[]
        {
            TileLayerCategory.Turfs, TileLayerCategory.Furniture, TileLayerCategory.WallMounts, TileLayerCategory.Items,
        };

        /// <summary>
        /// What <paramref name="view"/> dims: what its domain names (<see cref="SystemsViewDomain.Dims"/>), else
        /// <see cref="SystemsViewXRayLayers"/>, plus the layer the domain draws over (<see cref="SystemsViewDomain.OwnLayer"/>,
        /// Gas Pipes for Atmos), so that layer's own paint never competes with network colours. The own layer stays pickable
        /// (<see cref="IsLayerPickable"/>).
        /// </summary>
        public static bool IsXRayLayer(SystemsViewKind view, TileLayerCategory category)
        {
            if (view == SystemsViewKind.Off)
                return false;
            SystemsViewDomain domain = SystemsViewDomains.For(view);
            if (domain?.OwnLayer == category)
                return true;

            foreach (TileLayerCategory layer in domain?.Dims ?? SystemsViewXRayLayers)
            {
                if (layer == category)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Whether picks prefer this layer like a visible one: visible layers, and the active view's own layer while the
        /// view dims it. A view never makes its own layer harder to pick (Select traces it, hover names it).
        /// </summary>
        public bool IsLayerPickable(TileLayerCategory category) =>
            IsLayerCategoryVisible(category) || SystemsViewDomains.For(ActiveSystemsView)?.OwnLayer == category;

        /// <summary>The view the toolbar toggle keeps on from any tab; <see cref="SystemsViewKind.Off"/> leaves it to the tab.</summary>
        public SystemsViewKind PinnedSystemsView { get; private set; }

        // The sub-tab on which the author switched its own view off; it stays off there until another sub-tab opens.
        private MapEditorSubcategory? _systemsViewDeclinedOn;

        /// <summary>The view on now: the pinned one, else the open sub-tab's own (Cables → Power).</summary>
        public SystemsViewKind ActiveSystemsView =>
            PinnedSystemsView != SystemsViewKind.Off ? PinnedSystemsView
            : _systemsViewDeclinedOn == CurrentSubcategory ? SystemsViewKind.Off
            : SystemsViewFor(CurrentSubcategory);

        /// <summary>
        /// The view a sub-tab turns on by itself, the way Rooms shows rooms. Not Gas Pipes: the Atmos view dims the pipes'
        /// own paint, which is what an author laying Supply and Waste runs needs to see (owner, 2026-12-13).
        /// </summary>
        public static SystemsViewKind SystemsViewFor(MapEditorSubcategory subcategory) => subcategory switch
        {
            MapEditorSubcategory.Cables => SystemsViewKind.Power,
            MapEditorSubcategory.Patrol => SystemsViewKind.Patrol,
            _ => SystemsViewKind.Off,
        };

        /// <summary>
        /// The toolbar toggle. A view pins it on from any tab; Off unpins it, and on a tab with its own view also
        /// turns that off until another sub-tab opens. Layers come back by the same rule the Lower tabs use.
        /// </summary>
        public void SetSystemsView(SystemsViewKind view)
        {
            PinnedSystemsView = view;
            _systemsViewDeclinedOn = view == SystemsViewKind.Off && SystemsViewFor(CurrentSubcategory) != SystemsViewKind.Off
                ? CurrentSubcategory
                : null;
            UpdateAutoHiddenLayers();
            NotifyChanged();
        }

        /// <summary>The Atmos view's Room air sub-toggle (creative-mode §4): off by default, for this session only.</summary>
        public bool SystemsRoomAir { get; private set; }

        public void SetSystemsRoomAir(bool on)
        {
            if (SystemsRoomAir == on)
                return;

            SystemsRoomAir = on;
            NotifyChanged();
        }

        /// <summary>The server's word: its atmospherics and power are paused by an admin (Phase 5, Q6).</summary>
        public bool SystemsSimulationPaused { get; private set; }

        /// <summary>The server's word: this player may pause and step them (an admin or the host, never a sandbox player).</summary>
        public bool MaySystemsSimulationControl { get; private set; }

        public void SetSystemsSimulation(bool paused, bool mayControl)
        {
            if (SystemsSimulationPaused == paused && MaySystemsSimulationControl == mayControl)
                return;

            SystemsSimulationPaused = paused;
            MaySystemsSimulationControl = mayControl;
            NotifyChanged();
        }

        public event Action StateChanged;

        public void EnsureLayerDefaults()
        {
            foreach (TileLayerCategory category in TileLayerCategoryMapping.AllCategories)
            {
                if (!_layerCategoryVisibility.ContainsKey(category))
                    _layerCategoryVisibility[category] = category is not (TileLayerCategory.Areas or TileLayerCategory.Scripts);
            }
        }

        public bool IsLayerCategoryVisible(TileLayerCategory category) =>
            _layerCategoryVisibility.TryGetValue(category, out bool visible) ? visible : category is not (TileLayerCategory.Areas or TileLayerCategory.Scripts);

        public void SetLayerCategoryVisible(TileLayerCategory category, bool visible)
        {
            _layerCategoryVisibility[category] = visible;
            _autoHidden.Remove(category);
            NotifyChanged();
        }

        public void NotifyChanged() => StateChanged?.Invoke();

        public void SetTool(MapEditorTool tool)
        {
            CurrentTool = tool;
            _layerCategoryVisibility[TileLayerCategory.Areas] = IsRoomCategory;
            UpdateHint();
            NotifyChanged();
        }

        public void SetMode(MapEditorMode mode)
        {
            CurrentMode = mode;
            MapEditorSubTab first = FirstShownSubTab(mode);
            if (first != null)
                CurrentSubcategory = first.Id;
            UpdateCategoryTool();
            UpdateHint();
            NotifyChanged();
        }

        public void SetSubcategory(MapEditorSubcategory subcategory)
        {
            CurrentSubcategory = subcategory;
            UpdateCategoryTool();
            UpdateHint();
            NotifyChanged();
        }

        /// <summary>Opens <paramref name="subcategory"/> together with its mode (search picks, Show in palette, last tab).</summary>
        public void OpenSubTab(MapEditorSubcategory subcategory)
        {
            if (!MapEditorSubTabs.TryGet(subcategory, out MapEditorSubTab row))
                return;

            CurrentMode = row.Mode;
            CurrentSubcategory = subcategory;
            UpdateCategoryTool();
            UpdateHint();
            NotifyChanged();
        }

        /// <summary>Whether the palette draws <paramref name="row"/> for this player.</summary>
        public bool IsSubTabShown(MapEditorSubTab row) =>
            Catalog?.IsShown(row, Capabilities.RestrictedPalette)
            ?? (row != null && !(Capabilities.RestrictedPalette && row.SandboxRestricted));

        /// <summary>The mode's sub-tabs this player sees, in build order.</summary>
        public IEnumerable<MapEditorSubTab> ShownSubTabs(MapEditorMode mode)
        {
            foreach (MapEditorSubTab row in MapEditorSubTabs.InMode(mode))
            {
                if (IsSubTabShown(row))
                    yield return row;
            }
        }

        private MapEditorSubTab FirstShownSubTab(MapEditorMode mode)
        {
            foreach (MapEditorSubTab row in ShownSubTabs(mode))
                return row;

            return null;
        }

        private void UpdateCategoryTool()
        {
            bool rooms = IsRoomCategory;
            if (CurrentTool == MapEditorTool.Area) CurrentTool = MapEditorTool.Edit;
            _layerCategoryVisibility[TileLayerCategory.Areas] = rooms;
            // Markers show on Scripts, and on Substances › Starting Air, whose gas markers they are.
            _layerCategoryVisibility[TileLayerCategory.Scripts] =
                CurrentMode == MapEditorMode.Scripting || CurrentSubcategory == MapEditorSubcategory.StartingAir;
            if (_systemsViewDeclinedOn != CurrentSubcategory)
                _systemsViewDeclinedOn = null;
            UpdateAutoHiddenLayers();
        }

        /// <summary>
        /// Cables, gas pipes and disposals run under the turf, so their tabs hide Turfs until you leave them; a systems
        /// view dims its x-ray layers (<see cref="IsXRayLayer"/>) until it turns off. A layer you had hidden yourself stays hidden,
        /// and one you toggled meanwhile is yours: it isn't restored.
        /// </summary>
        private void UpdateAutoHiddenLayers()
        {
            bool underTurf = CurrentSubcategory is MapEditorSubcategory.Cables
                or MapEditorSubcategory.GasPipes or MapEditorSubcategory.DisposalPipes;
            SystemsViewKind view = ActiveSystemsView;
            foreach (TileLayerCategory category in TileLayerCategoryMapping.AllCategories)
            {
                bool hide = (underTurf && category == TileLayerCategory.Turfs) || IsXRayLayer(view, category);
                if (hide && !_autoHidden.Contains(category) && IsLayerCategoryVisible(category))
                {
                    _layerCategoryVisibility[category] = false;
                    _autoHidden.Add(category);
                }
                else if (!hide && _autoHidden.Remove(category))
                {
                    _layerCategoryVisibility[category] = true;
                }
            }
        }

        public void SelectEntry(MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            SelectedEntry = entry;
            SelectedAsset = asset;
            RememberVariant(entry);
            RememberRoomPart(entry, asset);
            UpdateHint();
            NotifyChanged();
        }

        /// <summary>
        /// The one route for Dropper, search and Show in palette: holds the catalog's own entry for
        /// <paramref name="entry"/>'s asset, so a variant becomes its family's current one and is remembered, and opens
        /// the sub-tab it lives in when this player sees it. An asset the catalog lacks is held as given.
        /// Returns whether the open sub-tab changed.
        /// </summary>
        public bool SelectAsset(MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            if (entry == null)
                return false;

            bool inCatalog = Catalog != null && Catalog.TryGetEntry(entry.AssetName, out MapEditorCatalogEntry known)
                && (entry = known) != null;

            // Selected first, so opening the sub-tab keeps this entry instead of picking its first one.
            SelectEntry(entry, asset);
            if (!inCatalog
                || entry.Subcategory == CurrentSubcategory
                || !MapEditorSubTabs.TryGet(entry.Subcategory, out MapEditorSubTab row)
                || !IsSubTabShown(row))
                return false;

            OpenSubTab(entry.Subcategory);
            return true;
        }

        /// <summary>
        /// The variant a family slot shows: the held one, else the family's last pick this session,
        /// else its base variant. A plain slot shows its entry.
        /// </summary>
        public MapEditorCatalogEntry ShownVariant(MapEditorPaletteSlot slot)
        {
            if (slot.IndexOf(SelectedEntry) >= 0)
                return SelectedEntry;

            if (slot.IsFamily && _lastVariant.TryGetValue(FamilyKey(slot.Variants[0]), out string assetName))
            {
                foreach (MapEditorCatalogEntry variant in slot.Variants)
                {
                    if (string.Equals(variant.AssetName, assetName, StringComparison.OrdinalIgnoreCase))
                        return variant;
                }
            }

            return slot.Variants[0];
        }

        /// <summary>Whether the held entry belongs to a family with more than one variant (V cycles it).</summary>
        public bool HoldsFamily => SelectedEntry != null && !string.IsNullOrEmpty(SelectedEntry.Family)
            && (Catalog?.SlotOf(SelectedEntry).IsFamily ?? true);

        // Last variant picked per family, for this session only (not PlayerPrefs).
        private readonly Dictionary<string, string> _lastVariant = new(StringComparer.OrdinalIgnoreCase);

        private void RememberVariant(MapEditorCatalogEntry entry)
        {
            if (entry != null && !string.IsNullOrEmpty(entry.Family))
                _lastVariant[FamilyKey(entry)] = entry.AssetName;
        }

        // Family labels are unique within a sub-tab (MapEditorCatalogGeneration.FamilyProblems), not across them.
        private static string FamilyKey(MapEditorCatalogEntry entry) => $"{(int)entry.Subcategory}/{entry.Family}";

        public void ClearSelection()
        {
            SelectedEntry = null;
            SelectedAsset = null;
            UpdateHint();
            NotifyChanged();
        }

        public void ShowToast(string message, MapEditorToastKind kind = MapEditorToastKind.Info)
        {
            ToastMessage = message;
            ToastKind = kind;
            NotifyChanged();
        }

        public void ClearToast()
        {
            ToastMessage = null;
            ToastKind = MapEditorToastKind.Info;
            NotifyChanged();
        }

        public void SetUndoState(int undoDepth, int redoDepth)
        {
            UndoDepth = undoDepth;
            RedoDepth = redoDepth;
            NotifyChanged();
        }

        /// <summary>Recompute the default hint (after a transient hover message such as a build failure).</summary>
        public void RefreshHint() => UpdateHint();

        /// <summary>
        /// Construct-tool hint for the selected asset. Lower-layer runs (plenum, pipes, disposals) and
        /// flooring are usually laid in areas, so Shift fill leads; wall mounts lead with R to rotate.
        /// </summary>
        public string PlacementHint()
        {
            TileLayer? layer = (SelectedAsset as TileObjectSo)?.layer;

            if (CurrentMode == MapEditorMode.Items || SelectedAsset is ItemObjectSo)
                return "Click to place — hold and move to turn — right-click deletes";

            if (layer is TileLayer.WallMountHigh or TileLayer.WallMountLow
                || (layer == null && CurrentSubcategory == MapEditorSubcategory.WallMounts))
                return "Point at a wall's side — drag a line — R turns — right-click deletes";

            if (layer == TileLayer.GlassPane)
                return "Point at a side of the tile — drag a line — R turns — right-click deletes";

            if (MapEditorPlacementRules.KindOf(SelectedAsset as TileObjectSo) == TurfKind.Door)
                return "Click a wall or a gap in one — R turns — right-click deletes";

            if (CurrentMode == MapEditorMode.Lower
                || layer is TileLayer.Plenum or TileLayer.Turf or TileLayer.Wire or TileLayer.Disposal
                    or TileLayer.PipeLeft or TileLayer.PipeMiddle or TileLayer.PipeRight or TileLayer.PipeSurface
                    or TileLayer.PipeManifold)
                return "Drag a line — Shift-drag a rectangle — right-click deletes";

            return MapEditorPlacementRules.AllowsFreeRotation(SelectedAsset as TileObjectSo)
                ? "Click to place — drag to turn — R turns — right-click deletes"
                : "Drag a line — Shift-drag a rectangle — R turns — right-click deletes";
        }

        private void UpdateHint()
        {
            if (IsRoomCategory)
            {
                SelectedObjectHint = CurrentTool switch
                {
                    MapEditorTool.Edit => $"Construct: {AreaRoomName} — drag a line; Shift-drag a rectangle",
                    MapEditorTool.Select => "Select a room to edit its properties",
                    MapEditorTool.Dropper => "Pick a room to paint with",
                    MapEditorTool.Delete => "Delete room assignments — drag a line; Shift-drag a rectangle",
                    _ => "Choose Construct, Select, Dropper or Delete for rooms",
                };
                return;
            }
            if (IsFloorPaintCategory)
            {
                SelectedObjectHint = CurrentTool switch
                {
                    MapEditorTool.Edit =>
                        $"{FloorPaintLabel} — click a square, drag a line, Shift-drag a rectangle; hold Ctrl to erase",
                    MapEditorTool.Delete => "Erase paint — click a square, drag a line, Shift-drag a rectangle",
                    _ => "Click a painted square to paint with its colour",
                };
                return;
            }

            if (IsWallPanelCategory)
            {
                SelectedObjectHint = CurrentTool switch
                {
                    MapEditorTool.Edit =>
                        $"{WallPanelLabel} — click a wall face, drag along a wall, Shift-drag over a room; hold Ctrl to strip",
                    MapEditorTool.Delete => "Strip panels — click a wall face, drag along a wall, Shift-drag over a room",
                    _ => "Click a panelled face to fit its kind",
                };
                return;
            }

            if (CurrentTool == MapEditorTool.Delete)
            {
                string label = MapEditorSubTabs.LabelOf(CurrentSubcategory);
                string piece = MapEditorDeleteTargeting.PickedPiece(
                    MapEditorDeleteTargeting.ScopeOf(CurrentSubcategory), SelectedEntry?.AssetName);
                if (piece != null)
                    label = $"{label}, {piece} only";

                SelectedObjectHint = MapEditorDeleteTargeting.ScopeOf(CurrentSubcategory) == MapEditorDeleteScope.WallMountFace
                    ? $"Delete {label} — R picks the face"
                    : $"Delete {label} — drag a line — Shift-drag a rectangle";
                return;
            }

            if (CurrentTool == MapEditorTool.Room)
            {
                SelectedObjectHint = RoomHint();
                return;
            }

            if (CurrentTool == MapEditorTool.Edit && MapEditorSubstances.IsSubstance(SelectedEntry?.AssetName))
            {
                SelectedObjectHint = "Click a tile — it floats there until you close the editor — right-click deletes";
                return;
            }

            if (CurrentTool == MapEditorTool.Edit && SelectedAsset != null)
            {
                SelectedObjectHint = HoldsFamily ? PlacementHint() + " — V: variant" : PlacementHint();
                return;
            }

            if (CurrentTool == MapEditorTool.Templates)
            {
                SelectedObjectHint = TemplatesHint();
                return;
            }

            if (CurrentTool == MapEditorTool.Select)
            {
                SelectedObjectHint = SelectedTileCount > 0
                    ? $"{(SelectedTileCount == 1 ? "1 tile" : SelectedTileCount + " tiles")} — drag to move over what's there, R turns — Del empties — Shift adds{(CanUseTemplates && SelectedTileCount > 1 ? " — 6 saves a template" : string.Empty)} — right-click lets go"
                    : "Drag a box to select — click to inspect";
                return;
            }

            if (CurrentTool == MapEditorTool.Move)
            {
                SelectedObjectHint = "Drag an object to move it";
                return;
            }

            if (CurrentTool == MapEditorTool.Dropper)
            {
                SelectedObjectHint = "Click a placed object to pick it up";
                return;
            }

            SelectedObjectHint = SelectedAsset != null
                ? "Select the Edit tool to place this object"
                : "Choose an object from the library";
        }

        private string TemplatesHint()
        {
            if (TileGroups.Held is { } held)
                return $"{held.Name} — click to place over what's there — R turns — Esc lets go";
            if (TileGroups.Draft is { } draft)
                return draft.Doors.Count > 1 && draft.Dock == null
                    ? "Click the docking door — drag again to change the box — Esc closes"
                    : "Drag again to change the box — Esc closes";
            return TileGroups.Over is { } over ? $"Save over {over.Name} — drag a box" : "Pick a template — or drag a box to save one";
        }

        /// <summary>The room tool's hint: what it builds with, and how to change that.</summary>
        public string RoomHint()
        {
            if (RoomWall == null || RoomFloor == null)
                return "Room: pick a wall and a floor in the library first";

            return $"Room: {RoomWallLabel} walls, {RoomFloorLabel} floor — drag a box, it replaces what's inside";
        }

        /// <summary>
        /// Fills in the room tool's wall and floor from the first entries in Walls &amp; Windows and Floors when nothing
        /// has been picked yet this session.
        /// </summary>
        public void EnsureRoomParts(Func<MapEditorCatalogEntry, GenericObjectSo> resolve)
        {
            if (Catalog == null || resolve == null)
                return;

            if (RoomWall == null)
                RememberFirstRoomPart(MapEditorSubcategory.WallsAndWindows, TurfKind.Wall, resolve);
            if (RoomFloor == null)
                RememberFirstRoomPart(MapEditorSubcategory.Floors, TurfKind.Floor, resolve);
        }

        private void RememberFirstRoomPart(MapEditorSubcategory subcategory, TurfKind kind,
            Func<MapEditorCatalogEntry, GenericObjectSo> resolve)
        {
            foreach (MapEditorCatalogEntry entry in Catalog.Query(MapEditorMode.Upper, subcategory, null))
            {
                if (resolve(entry) is TileObjectSo tile && MapEditorPlacementRules.KindOf(tile) == kind && !IsWindow(tile))
                {
                    RememberRoomPart(entry, tile);
                    return;
                }
            }
        }
    }
}
