using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The select tool's panel: save the selected tiles as a group, pick a saved group to place, and choose whether empty
    /// tiles clear what they land on. Sits where the room tool's panel does.
    /// </summary>
    internal sealed class MapEditorTileGroupPanel
    {
        private readonly MapEditorViewModel _vm;
        private readonly InputTextEntryScope _textEntry = new();
        private readonly List<Row> _rowList = new();
        private VisualElement _panel;
        private VisualElement _saved;
        private MapEditorView.SwitchRow _clear;
        private TextField _name;
        private Button _save;
        private ScrollView _rows;
        private IReadOnlyList<TileGroupSummary> _shown;
        private string _deleting;
        private bool _visible;

        public MapEditorTileGroupPanel(MapEditorViewModel viewModel)
        {
            _vm = viewModel;
        }

        private MapEditorTileGroups Model => _vm.TileGroups;

        public void Build(VisualElement parent)
        {
            _panel = new VisualElement { name = "tile-group-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-patrol-panel");
            _panel.AddToClassList("map-editor-tile-group-panel");
            _panel.AddToClassList("map-editor-area-form");
            _panel.style.display = DisplayStyle.None;

            Label title = new("TILE GROUPS") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("map-editor-tile-group-panel__title");
            _panel.Add(title);

            _clear = new MapEditorView.SwitchRow("Clear under empty tiles", Model.ClearUnderEmpty)
            {
                name = "tile-group-clear",
                tooltip = "On: empty tiles you move or place delete what they land on. Off: they leave it.",
            };
            _clear.ValueChanged += value => Model.ClearUnderEmpty = value;
            _panel.Add(_clear);

            _saved = new VisualElement();
            _saved.AddToClassList("map-editor-tile-group-panel__saved");
            _saved.Add(BuildSaveRow());
            _rows = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _rows.AddToClassList("map-editor-patrol-panel__rows");
            _saved.Add(_rows);
            _panel.Add(_saved);

            // The editor builds its view again each time it opens; the model outlives it.
            _panel.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Model.Changed += Update;
                Model.SelectionChanged += UpdateSave;
            });
            _panel.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Model.Changed -= Update;
                Model.SelectionChanged -= UpdateSave;
                _textEntry.Exit();
            });
            parent.Add(_panel);
        }

        public void Refresh()
        {
            if (_panel == null)
                return;

            bool inUse = _vm.CurrentTool == MapEditorTool.Select && !_vm.IsRoomCategory && !_vm.IsFloorPaintCategory
                && !_vm.IsWallPanelCategory && _vm.CurrentSubcategory != MapEditorSubcategory.Patrol;
            if (!inUse)
                Model.Drop();

            bool show = inUse && !_vm.HideUI;
            bool opened = show && !_visible;
            _visible = show;
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                _textEntry.Exit();
                return;
            }

            _saved.style.display = CanSave ? DisplayStyle.Flex : DisplayStyle.None;
            if (opened && CanSave)
                Model.RequestList();
            Update();
        }

        /// <summary>The panel sits just over the library, whatever size that is.</summary>
        public void PlaceAbove(float libraryTop)
        {
            if (_panel != null)
                _panel.style.bottom = libraryTop;
        }

        /// <summary>Groups are files on the server, for whoever may save maps there.</summary>
        private bool CanSave => _vm.Capabilities.Persistence && !_vm.Capabilities.RestrictedPalette;

        private VisualElement BuildSaveRow()
        {
            VisualElement row = new();
            row.AddToClassList("map-editor-tile-group-save");

            _name = new TextField { name = "tile-group-name", maxLength = TileGroupStore.MaxNameLength };
            _name.textEdition.placeholder = "Name";
            _name.AddToClassList("map-editor-area-field");
            _name.AddToClassList("map-editor-tile-group-save__name");
            _name.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
            _name.RegisterCallback<FocusOutEvent>(_ => _textEntry.Exit());
            _name.RegisterValueChangedCallback(_ => UpdateSave());
            row.Add(_name);

            _save = new Button(Save) { name = "tile-group-save", text = "Save" };
            _save.AddToClassList("map-editor-action-btn");
            row.Add(_save);
            return row;
        }

        private void Save()
        {
            Model.Save(_name.value);
            _name.SetValueWithoutNotify(string.Empty);
            UpdateSave();
        }

        private void Update()
        {
            _clear.SetValueWithoutNotify(Model.ClearUnderEmpty);
            if (_shown != Model.Groups)
                RebuildRows();

            foreach (Row row in _rowList)
            {
                row.Root.EnableInClassList("map-editor-tile-group-row--held", Model.Held?.Name == row.Name);
                row.Delete.text = _deleting == row.Name ? "Sure?" : "Delete";
            }

            UpdateSave();
        }

        private void UpdateSave()
        {
            string name = TileGroupStore.CleanName(_name.value);
            _save.text = name != null && Model.Contains(name) ? "Replace" : "Save";
            _save.tooltip = Model.Selection.Count == 0 ? "Select the tiles to save first" : string.Empty;
            _save.SetEnabled(name != null && Model.Selection.Count > 0);
        }

        private void RebuildRows()
        {
            _shown = Model.Groups;
            _deleting = null;
            _rows.Clear();
            _rowList.Clear();
            if (_shown.Count == 0)
                _rows.Add(new Label("Select tiles and save them here to place them again on any map."));

            foreach (TileGroupSummary group in _shown)
                _rows.Add(BuildRow(group));
        }

        private VisualElement BuildRow(TileGroupSummary group)
        {
            VisualElement root = new() { pickingMode = PickingMode.Position };
            root.AddToClassList("map-editor-tile-group-row");
            root.Add(BuildThumbnail(group));

            Label name = new(group.Name) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("map-editor-tile-group-row__name");
            root.Add(name);

            Label size = new($"{group.Size.x} × {group.Size.y}") { pickingMode = PickingMode.Ignore };
            size.AddToClassList("map-editor-tile-group-row__size");
            root.Add(size);

            Button delete = new() { text = "Delete" };
            delete.AddToClassList("map-editor-action-btn");
            delete.RegisterCallback<ClickEvent>(evt =>
            {
                evt.StopPropagation();
                if (_deleting == group.Name)
                    Model.Delete(group.Name);
                _deleting = _deleting == group.Name ? null : group.Name;
                Update();
            });
            root.Add(delete);

            root.RegisterCallback<ClickEvent>(_ =>
            {
                if (Model.Held?.Name == group.Name)
                    Model.Drop();
                else
                    Model.Hold(group);
            });
            root.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_deleting != group.Name)
                    return;

                _deleting = null;
                Update();
            });

            _rowList.Add(new Row(group.Name, root, delete));
            return root;
        }

        /// <summary>The group from above, north up, one pixel per tile.</summary>
        private static VisualElement BuildThumbnail(TileGroupSummary group)
        {
            Texture2D texture = new(Math.Max(1, group.Size.x), Math.Max(1, group.Size.y), TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.DontSave,
            };
            for (int y = 0; y < texture.height; y++)
            {
                for (int x = 0; x < texture.width; x++)
                {
                    Color color = TileGroupColors.Of(group.KindAt(x, y));
                    color.a = group.KindAt(x, y) is TileGroupCellKind.Outside or TileGroupCellKind.Empty ? 0f : 1f;
                    texture.SetPixel(x, y, color);
                }
            }

            texture.Apply();

            Image image = new() { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList("map-editor-tile-group-row__picture");
            image.RegisterCallback<DetachFromPanelEvent>(_ => UnityEngine.Object.Destroy(texture));
            return image;
        }

        private readonly struct Row
        {
            public Row(string name, VisualElement root, Button delete)
            {
                Name = name;
                Root = root;
                Delete = delete;
            }

            public string Name { get; }
            public VisualElement Root { get; }
            public Button Delete { get; }
        }
    }
}
