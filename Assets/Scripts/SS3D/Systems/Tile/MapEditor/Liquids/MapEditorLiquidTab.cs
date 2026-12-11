using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>
    /// Upper › Liquids (creative-mode.md §2): holds a liquid and how many litres a click places, for
    /// <see cref="MapEditorSubSystem"/>. The ghost is a ball of that many litres.
    /// </summary>
    public sealed class MapEditorLiquidTab
    {
        private readonly MapEditorViewModel _viewModel;
        private readonly ConstructionHologramManager _holograms;
        private readonly Action<string> _openPopover;

        private string _label;
        private string _labelLiquid;
        private float _labelLitres;

        /// <param name="openPopover">Opens the popover with a key (<see cref="MapEditorView.OpenPopover"/>).</param>
        public MapEditorLiquidTab(MapEditorViewModel viewModel, ConstructionHologramManager holograms, Action<string> openPopover)
        {
            _viewModel = viewModel;
            _holograms = holograms;
            _openPopover = openPopover;
            _viewModel.LiquidLitresChanged += HoldAgain;
        }

        /// <summary>A liquid picked in the library: hold it and show its litres. False for any other entry.</summary>
        public bool TrySelect(string assetName)
        {
            if (!MapEditorLiquidCatalog.TryDecode(assetName, out _))
                return false;

            if (_viewModel.CurrentTool == MapEditorTool.Edit)
                _holograms.SetSelectedMarker(assetName);

            _openPopover(MapEditorLiquidForm.PopoverKey);
            return true;
        }

        /// <summary>"Water, 5 L" while <paramref name="entry"/> is a liquid, else null.</summary>
        public string Label(MapEditorCatalogEntry entry)
        {
            if (!MapEditorLiquidCatalog.TryDecode(entry.AssetName, out string liquidId))
                return null;

            // One string per amount held, not one per frame.
            if (_labelLiquid != liquidId || _labelLitres != _viewModel.LiquidLitres)
            {
                _labelLiquid = liquidId;
                _labelLitres = _viewModel.LiquidLitres;
                _label = MapEditorLiquidCatalog.Label(liquidId, _labelLitres);
            }

            return _label;
        }

        /// <summary>
        /// On the Liquids tab, Dropper holds what there is most of in the ball under the cursor, and as many litres; the ordinary
        /// pick is for the other tabs. False off the tab or where no ball floats.
        /// </summary>
        public bool TryCopy(MapEditorCatalog catalog, Vector3 position)
        {
            if (_viewModel.CurrentSubcategory != MapEditorSubcategory.Liquids || MapEditorLiquids.Current == null
                || !MapEditorLiquids.Current.TryGetBall(position, out string liquidId, out float litres)
                || !catalog.TryGetEntry(MapEditorLiquidCatalog.Encode(liquidId), out MapEditorCatalogEntry entry))
                return false;

            _viewModel.LiquidLitres = litres;
            _viewModel.SelectEntry(entry, null);
            _viewModel.SetTool(MapEditorTool.Edit);
            return TrySelect(entry.AssetName);
        }

        // The ghost takes the size of the new amount.
        private void HoldAgain()
        {
            if (_viewModel.CurrentTool == MapEditorTool.Edit
                && MapEditorLiquidCatalog.TryDecode(_viewModel.SelectedEntry?.AssetName, out _))
                _holograms.SetSelectedMarker(_viewModel.SelectedEntry.AssetName);
        }
    }
}
