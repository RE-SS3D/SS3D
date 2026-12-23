using SS3D.Data.Persistence;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The save chip, in the tool bar beside the save and load buttons: says outright whether the map on screen is
    /// saved ("Saved 14:32"), has edits the file doesn't ("Unsaved changes"), or is as it was opened. The save button
    /// alone gave no sign it had worked.
    /// </summary>
    public sealed class MapEditorSaveChip
    {
        private readonly MapEditorViewModel _vm;
        private VisualElement _chip;
        private Label _text;

        public MapEditorSaveChip(MapEditorViewModel viewModel) => _vm = viewModel;

        public void Build(VisualElement strip)
        {
            _chip = new VisualElement { name = "save-chip", pickingMode = PickingMode.Position };
            _chip.AddToClassList("map-editor-save-chip");

            VisualElement dot = new() { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("map-editor-save-chip__dot");
            _chip.Add(dot);

            _text = new Label { pickingMode = PickingMode.Ignore };
            _text.AddToClassList("map-editor-save-chip__text");
            _chip.Add(_text);

            strip.Add(_chip);
        }

        public void Refresh()
        {
            if (_chip == null)
                return;

            string name = string.IsNullOrEmpty(_vm.LastSavedName) ? "Untitled map" : StationMaps.Title(_vm.LastSavedName);
            bool unsaved = _vm.UnsavedChanges;
            bool saved = !unsaved && _vm.LastSavedAt.HasValue;

            if (unsaved)
            {
                _text.text = "Unsaved changes";
                _chip.tooltip = $"{name}: edits since it was last saved. Ctrl+S saves them.";
            }
            else if (saved)
            {
                _text.text = $"Saved {_vm.LastSavedAt.Value:HH:mm}";
                _chip.tooltip = $"Saved as {name} at {_vm.LastSavedAt.Value:HH:mm}.";
            }
            else
            {
                _text.text = name;
                _chip.tooltip = $"{name}: no changes since it was opened.";
            }

            _chip.EnableInClassList("map-editor-save-chip--unsaved", unsaved);
            _chip.EnableInClassList("map-editor-save-chip--saved", saved);
        }
    }
}
