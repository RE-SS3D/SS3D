namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>The title over each of the map editor's popovers (<see cref="MapEditorView"/>), by its key.</summary>
    internal static class MapEditorPopoverTitles
    {
        public static string Of(string key) =>
            key switch
            {
                "area" => "Room properties",
                MapEditorView.GasMarkerPopover => "Gas marker",
                MapEditorLiquidForm.PopoverKey => "Liquid",
                "maps" => "Map Selection",
                "saveMenu" => "Save Map",
                "layers" => "Layer View Mode",
                "camera" => "Camera Options",
                "settings" => "Map Editor Settings",
                _ => "Panel",
            };
    }
}
