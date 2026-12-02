using SS3D.Data.AssetDatabases;
using System;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The room tool's panel, above the library while the tool is on: the wall and the floor it builds with. Clicking a
    /// part opens the tab to pick another from; the tool stays on.
    /// </summary>
    public sealed class MapEditorRoomPanel
    {
        private readonly MapEditorViewModel _vm;
        private readonly MapEditorIconsSo _icons;
        private readonly Action<MapEditorSubcategory> _openSubTab;
        private VisualElement _panel;
        private VisualElement _wallSwatch;
        private VisualElement _floorSwatch;
        private Label _wallName;
        private Label _floorName;

        /// <param name="openSubTab">Opens a sub-tab (in whichever category it lives) when a part is clicked.</param>
        public MapEditorRoomPanel(MapEditorViewModel viewModel, MapEditorIconsSo icons, Action<MapEditorSubcategory> openSubTab)
        {
            _vm = viewModel;
            _icons = icons;
            _openSubTab = openSubTab;
        }

        public void Build(VisualElement parent)
        {
            _panel = new VisualElement { name = "room-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-room-panel");
            _panel.style.display = DisplayStyle.None;

            Label title = new("ROOM TOOL") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("map-editor-room-panel__title");
            _panel.Add(title);

            VisualElement parts = new() { pickingMode = PickingMode.Ignore };
            parts.AddToClassList("map-editor-room-parts");
            parts.Add(BuildPart("Walls", MapEditorSubcategory.WallsAndWindows, out _wallSwatch, out _wallName));
            parts.Add(BuildPart("Floor", MapEditorSubcategory.Floors, out _floorSwatch, out _floorName));
            _panel.Add(parts);

            Label hint = new("Drag a rectangle: it replaces everything inside. Pick a wall or floor in the library to change them.")
            {
                pickingMode = PickingMode.Ignore,
            };
            hint.AddToClassList("map-editor-room-panel__hint");
            _panel.Add(hint);

            parent.Add(_panel);
        }

        public void Refresh()
        {
            if (_panel == null)
                return;

            bool show = _vm.CurrentTool == MapEditorTool.Room && !_vm.HideUI;
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
                return;

            StyleSwatch(_wallSwatch, _vm.RoomWall, MapEditorSubcategory.WallsAndWindows);
            StyleSwatch(_floorSwatch, _vm.RoomFloor, MapEditorSubcategory.Floors);
            _wallName.text = _vm.RoomWall != null ? _vm.RoomWallLabel : "Pick a wall";
            _floorName.text = _vm.RoomFloor != null ? _vm.RoomFloorLabel : "Pick a floor";
        }

        /// <summary>The panel sits just over the library, whatever size that is.</summary>
        public void PlaceAbove(float libraryTop)
        {
            if (_panel != null)
                _panel.style.bottom = libraryTop;
        }

        private Button BuildPart(string caption, MapEditorSubcategory tab, out VisualElement swatch, out Label name)
        {
            Button part = new(() => _openSubTab?.Invoke(tab)) { tooltip = $"Pick another from {MapEditorSubTabs.LabelOf(tab)}" };
            part.AddToClassList("map-editor-room-part");

            swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList("map-editor-room-part__swatch");
            part.Add(swatch);

            VisualElement text = new() { pickingMode = PickingMode.Ignore };
            text.AddToClassList("map-editor-room-part__text");
            Label captionLabel = new(caption.ToUpperInvariant()) { pickingMode = PickingMode.Ignore };
            captionLabel.AddToClassList("map-editor-room-part__caption");
            name = new Label { pickingMode = PickingMode.Ignore };
            name.AddToClassList("map-editor-room-part__name");
            text.Add(captionLabel);
            text.Add(name);
            part.Add(text);
            return part;
        }

        /// <summary>A part's render, or its tab's glyph when it has none.</summary>
        private void StyleSwatch(VisualElement swatch, TileObjectSo tile, MapEditorSubcategory tab)
        {
            bool hasRender = tile != null && tile.icon != null;
            swatch.EnableInClassList("map-editor-room-swatch--glyph", !hasRender);
            if (hasRender)
            {
                swatch.style.backgroundImage = new StyleBackground(tile.icon);
                return;
            }

            VectorImage glyph = _icons != null ? _icons.GetSubcategoryIcon(tab) : null;
            swatch.style.backgroundImage = glyph != null ? new StyleBackground(glyph) : new StyleBackground();
        }
    }
}
