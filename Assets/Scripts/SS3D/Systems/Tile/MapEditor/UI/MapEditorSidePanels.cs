using SS3D.Core;
using System;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// What one tool or tab puts over the library: the room tool's panel, the Patrol tab's, the select tool's, and the
    /// Templates tool's dock, which stands in the library's place, with its save form over it.
    /// </summary>
    internal sealed class MapEditorSidePanels
    {
        private readonly MapEditorViewModel _vm;
        private readonly MapEditorRoomPanel _room;
        private readonly MapEditorPatrolPanel _patrol;
        private readonly MapEditorSelectPanel _select;
        private readonly MapEditorTemplateDock _templates;
        private readonly MapEditorTemplateForm _form;

        /// <param name="openSubTab">Opens a sub-tab (in whichever category it lives) from the room panel.</param>
        public MapEditorSidePanels(MapEditorViewModel viewModel, MapEditorIconsSo icons, Action<MapEditorSubcategory> openSubTab)
        {
            _vm = viewModel;
            _room = new MapEditorRoomPanel(viewModel, icons, openSubTab);
            _patrol = new MapEditorPatrolPanel(viewModel,
                commands => SubSystems.GetOrNull<MapEditorSubSystem>()?.SubmitCommands(commands));
            _select = new MapEditorSelectPanel(viewModel);
            _templates = new MapEditorTemplateDock(viewModel, icons);
            _form = new MapEditorTemplateForm(viewModel, icons);
        }

        /// <summary>The height of what stands in the library's place, for whatever sits above it; null when the library does.</summary>
        public float? DockHeight => _vm.ShowsTemplates ? _templates.Height : null;

        public void Build(VisualElement parent)
        {
            _room.Build(parent);
            _patrol.Build(parent);
            _select.Build(parent);
            _templates.Build(parent);
            _form.Build(parent);
        }

        public void Refresh()
        {
            _room.Refresh();
            _patrol.Refresh();
            _select.Refresh();
            _templates.Refresh();
            _form.Refresh();
        }

        public void PlaceAbove(float libraryTop)
        {
            _room.PlaceAbove(libraryTop);
            _patrol.PlaceAbove(libraryTop);
            _select.PlaceAbove(libraryTop);
            _form.PlaceAbove(libraryTop);
        }
    }
}
