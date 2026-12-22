using SS3D.Data.Persistence;
using System;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Save Map popover's name field. It shows a map's plain name while <see cref="MapEditorViewModel.SaveMapName"/>
    /// keeps the reference (<see cref="StationMaps"/>), so a user's copy of an official map reads "Firststation" and still
    /// saves over the copy: in the Unity Editor the plain name is the official map.
    /// </summary>
    public sealed class MapEditorSaveName
    {
        private readonly MapEditorViewModel _vm;
        private readonly Action _changed;
        private string _picked;

        /// <param name="changed">Runs when the map the name saves over may have changed.</param>
        public MapEditorSaveName(MapEditorViewModel viewModel, Action changed)
        {
            _vm = viewModel;
            _changed = changed;
            if (string.IsNullOrEmpty(_vm.SaveMapName))
                _vm.SaveMapName = "Untitled Map";
            _picked = _vm.SaveMapName;

            Field = new TextField { value = StationMaps.NameOf(_picked) };
            Field.AddToClassList("map-editor-search-field");
            Field.RegisterValueChangedCallback(evt =>
            {
                _vm.SaveMapName = FromTyped(evt.newValue, _picked);
                _changed();
            });
        }

        public TextField Field { get; }

        /// <summary>The map a save writes.</summary>
        public string Reference => _vm.SaveMapName?.Trim();

        /// <summary>Saves over an existing map from the list.</summary>
        public void Pick(string reference)
        {
            _picked = reference;
            _vm.SaveMapName = reference;
            Field.SetValueWithoutNotify(StationMaps.NameOf(reference));
            _changed();
        }

        /// <summary>What a typed name refers to: the map opened or picked last while the field shows its name, else the name itself.</summary>
        public static string FromTyped(string typed, string picked) =>
            string.Equals(typed?.Trim(), StationMaps.NameOf(picked), StringComparison.OrdinalIgnoreCase) ? picked : typed;
    }
}
