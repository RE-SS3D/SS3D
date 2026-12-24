using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>The select tool's panel, over the library: whether the empty tiles of a moved selection clear what they land on.</summary>
    internal sealed class MapEditorSelectPanel
    {
        private readonly MapEditorViewModel _vm;
        private VisualElement _panel;
        private MapEditorView.SwitchRow _clear;

        public MapEditorSelectPanel(MapEditorViewModel viewModel) => _vm = viewModel;

        /// <summary>The choice, as a switch; the Templates dock has the same one.</summary>
        public static MapEditorView.SwitchRow ClearSwitch(MapEditorTileGroups model)
        {
            MapEditorView.SwitchRow row = new("Clear under empty tiles", model.ClearUnderEmpty)
            {
                tooltip = "On: empty tiles you move or place delete what they land on. Off: they leave it.",
            };
            row.ValueChanged += value => model.ClearUnderEmpty = value;
            return row;
        }

        public void Build(VisualElement parent)
        {
            _panel = new VisualElement { name = "select-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-select-panel");
            _clear = ClearSwitch(_vm.TileGroups);
            _panel.Add(_clear);
            parent.Add(_panel);
        }

        public void Refresh()
        {
            bool show = _vm.CurrentTool == MapEditorTool.Select && !_vm.HideUI && !_vm.IsRoomCategory && !_vm.IsFloorPaintCategory
                && !_vm.IsWallPanelCategory && _vm.CurrentSubcategory != MapEditorSubcategory.Patrol;
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _clear.SetValueWithoutNotify(_vm.TileGroups.ClearUnderEmpty);
        }

        public void PlaceAbove(float libraryTop) => _panel.style.bottom = libraryTop;
    }
}
