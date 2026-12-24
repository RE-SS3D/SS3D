using SS3D.Core;
using System;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>The panels that sit over the library for one tool or tab: the room tool's, the Patrol tab's and the select tool's.</summary>
    internal sealed class MapEditorSidePanels
    {
        private readonly MapEditorRoomPanel _room;
        private readonly MapEditorPatrolPanel _patrol;
        private readonly MapEditorTileGroupPanel _tileGroups;

        /// <param name="openSubTab">Opens a sub-tab (in whichever category it lives) from the room panel.</param>
        public MapEditorSidePanels(MapEditorViewModel viewModel, MapEditorIconsSo icons, Action<MapEditorSubcategory> openSubTab)
        {
            _room = new MapEditorRoomPanel(viewModel, icons, openSubTab);
            _patrol = new MapEditorPatrolPanel(viewModel,
                commands => SubSystems.GetOrNull<MapEditorSubSystem>()?.SubmitCommands(commands));
            _tileGroups = new MapEditorTileGroupPanel(viewModel);
        }

        public void Build(VisualElement parent)
        {
            _room.Build(parent);
            _patrol.Build(parent);
            _tileGroups.Build(parent);
        }

        public void Refresh()
        {
            _room.Refresh();
            _patrol.Refresh();
            _tileGroups.Refresh();
        }

        public void PlaceAbove(float libraryTop)
        {
            _room.PlaceAbove(libraryTop);
            _patrol.PlaceAbove(libraryTop);
            _tileGroups.PlaceAbove(libraryTop);
        }
    }
}
