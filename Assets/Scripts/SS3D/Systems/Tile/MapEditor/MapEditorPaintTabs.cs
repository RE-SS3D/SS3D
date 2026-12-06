using System;
using SS3D.Core;
using SS3D.Systems.Tile.MapEditor.UI;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Upper › Floor Paint and Upper › Wall Panels: the tabs that paint what is there rather than place objects. While one
    /// is open its painter (<see cref="MapEditorFloorPainter"/>, <see cref="MapEditorWallPanelPainter"/>) takes the
    /// editor's input, not the ghosts. Holds both painters and answers <see cref="MapEditorSubSystem"/>'s questions about them.
    /// </summary>
    public sealed class MapEditorPaintTabs
    {
        public const string NoFloorPaint = "That square isn't painted";
        public const string NoWallPanel = "That face has no panelling";

        private readonly MapEditorSubSystem _editor;
        private readonly MapEditorViewModel _viewModel;
        private MapEditorFloorPainter _floor;
        private MapEditorWallPanelPainter _wallPanels;

        public MapEditorPaintTabs(MapEditorSubSystem editor, MapEditorViewModel viewModel)
        {
            _editor = editor;
            _viewModel = viewModel;
        }

        /// <summary>Whether a paint tab is open, so its painter takes the input.</summary>
        public bool IsOpen => _viewModel.IsFloorPaintCategory || _viewModel.IsWallPanelCategory;

        private MapEditorFloorPainter Floor => _floor ??= new MapEditorFloorPainter(_editor);

        private MapEditorWallPanelPainter WallPanels => _wallPanels ??= new MapEditorWallPanelPainter(_editor);

        public void Update()
        {
            if (_viewModel.IsFloorPaintCategory)
                Floor.Update(_viewModel.FloorPaintColor);
            else if (_viewModel.IsWallPanelCategory)
                WallPanels.Update(_viewModel.WallPanelKind);
        }

        /// <summary>Drops any stroke in progress, on either tab.</summary>
        public void Cancel()
        {
            _floor?.Cancel();
            _wallPanels?.Cancel();
        }

        /// <summary>The cursor label while a paint tab is open (what a click paints, or the erase label); null when none is.</summary>
        public string Label(Func<MapEditorSubcategory, string> eraseLabel)
        {
            if (_viewModel.IsFloorPaintCategory)
                return Floor.IsErasing ? eraseLabel(MapEditorSubcategory.FloorPaint) : _viewModel.FloorPaintLabel;

            if (_viewModel.IsWallPanelCategory)
                return WallPanels.IsErasing ? eraseLabel(MapEditorSubcategory.WallPanels) : _viewModel.WallPanelLabel;

            return null;
        }

        /// <summary>A paint swatch picked in the library: hold its colour or panel. False for any other entry.</summary>
        public bool TrySelect(string assetName)
        {
            if (MapEditorFloorPaintCatalog.TryDecode(assetName, out int paintIndex))
            {
                _viewModel.FloorPaintColor = (byte)paintIndex;
                return true;
            }

            if (MapEditorWallPanelCatalog.TryDecode(assetName, out WallPanelKind panelKind))
            {
                _viewModel.WallPanelKind = panelKind;
                return true;
            }

            return false;
        }

        /// <summary>Dropper on Floor Paint: the library entry for the picked square's colour; null when it isn't painted.</summary>
        public static string FloorPaintEntry(int paletteIndex) =>
            FloorVisuals.FloorPaint.IsPaint(paletteIndex) ? MapEditorFloorPaintCatalog.Encode(paletteIndex) : null;

        /// <summary>Dropper on Wall Panels: the library entry for the picked face's panel; null when it has none.</summary>
        public static string WallPanelEntry(WallPanelKind kind)
        {
            // Dual-grid walls draw every metal shade as one steel panel; the palette there only offers Metal and Wood.
            bool experimentalWalls = SubSystems.TryGet(out TileSubSystem tiles) && tiles.HasMapTag(ExperimentalWallRules.MapTag);
            if (kind != WallPanelKind.None && !MapEditorWallPanelCatalog.AllowedOn(kind, experimentalWalls))
                kind = WallPanelKind.Metal;

            return kind == WallPanelKind.None ? null : MapEditorWallPanelCatalog.Encode(kind);
        }
    }
}
