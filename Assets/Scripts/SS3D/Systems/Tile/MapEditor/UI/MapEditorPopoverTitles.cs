namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The title over each of the map editor's popovers (<see cref="MapEditorView"/>), by its key and, for the Substances
    /// amount, the open sub-tab.
    /// </summary>
    internal static class MapEditorPopoverTitles
    {
        public static string Of(string key, MapEditorSubcategory subcategory) =>
            key switch
            {
                "area" => "Room properties",
                MapEditorView.GasMarkerPopover => "Gas marker",
                MapEditorSubstanceForm.PopoverKey => subcategory == MapEditorSubcategory.Gases ? "Gas" : "Liquid",
                "maps" => "Map Selection",
                "saveMenu" => "Save Map",
                "layers" => "Layer View Mode",
                "camera" => "Camera Options",
                "settings" => "Map Editor Settings",
                _ => "Panel",
            };
    }
}
