using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>
    /// Upper › Liquids (creative-mode.md §2): holds a liquid and how many litres a click places or Delete takes away, for
    /// <see cref="MapEditorSubSystem"/>. The ghost is a ball of that many litres. Over the map the wheel changes the litres.
    /// </summary>
    public sealed class MapEditorLiquidTab
    {
        private readonly MapEditorViewModel _viewModel;
        private readonly ConstructionHologramManager _holograms;
        private readonly Action<string> _openPopover;

        private string _label;
        private string _labelLiquid;
        private float _labelLitres;

        // Wheel turned over the map, short of a whole notch.
        private float _wheel;

        // "Remove 10 L", for the litres it was written for.
        private string _removeLabel;
        private float _removeLabelLitres;

        // What the tile under the cursor holds, worded again when the cursor moves to another tile or a moment has passed.
        private const float TileLabelSeconds = 0.25f;
        private Vector2Int _tileLabelTile;
        private float _tileLabelFrom = float.NegativeInfinity;
        private string _tileLabel = string.Empty;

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
        /// On the Liquids tab, <paramref name="label"/> with what the tile under the cursor holds below it ("Floor: 12 L water,
        /// 3.1 L blood · 48 cm"); <paramref name="label"/> as it is on other tabs and over a dry tile.
        /// </summary>
        public string WithTile(string label)
        {
            if (_viewModel.CurrentSubcategory != MapEditorSubcategory.Liquids || MapEditorLiquids.Current == null)
                return label;

            if (IsRemoving)
                label = WithRemove(label);

            Vector3 point = _holograms.GetPlacementPoint(forceTileSnap: true);
            Vector2Int tile = new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));
            if (tile != _tileLabelTile || Time.unscaledTime >= _tileLabelFrom + TileLabelSeconds)
            {
                _tileLabelTile = tile;
                _tileLabelFrom = Time.unscaledTime;
                _tileLabel = MapEditorLiquids.Current.DescribeTile(point);
            }

            return _tileLabel.Length == 0 ? label : string.IsNullOrEmpty(label) ? _tileLabel : label + "\n" + _tileLabel;
        }

        /// <summary>
        /// Runs every frame. While a liquid is held (or Delete or Ctrl takes liquid away) with the cursor over the map, the wheel
        /// changes how many litres a click places or takes away (<see cref="MapEditorLiquids.Scrolled"/>; Shift: ten steps a
        /// notch) instead of zooming. True while it counts, so the camera leaves the wheel alone.
        /// </summary>
        public bool Scroll(bool mouseOverUI)
        {
            Mouse mouse = Mouse.current;
            bool counts = !mouseOverUI && mouse != null && _viewModel.CurrentSubcategory == MapEditorSubcategory.Liquids
                          && (IsRemoving || (_viewModel.CurrentTool == MapEditorTool.Edit
                                             && MapEditorLiquidCatalog.TryDecode(_viewModel.SelectedEntry?.AssetName, out _)));
            if (!counts)
            {
                _wheel = 0f;
                return false;
            }

            // Some systems turn the wheel sideways while Shift is held.
            Vector2 scroll = mouse.scroll.ReadValue();
            _wheel += Mathf.Abs(scroll.y) >= Mathf.Abs(scroll.x) ? scroll.y : scroll.x;
            int notches = (int)_wheel;
            _wheel -= notches;
            if (notches != 0)
            {
                Keyboard keyboard = Keyboard.current;
                _viewModel.LiquidLitres = MapEditorLiquids.Scrolled(_viewModel.LiquidLitres, notches,
                    keyboard != null && keyboard.shiftKey.isPressed);
            }

            return true;
        }

        private bool IsRemoving => _viewModel.CurrentTool == MapEditorTool.Delete || _holograms.IsErasing;

        // "Remove 10 L", keeping a drag's size after it. Ctrl's erase named the tab first ("Erase Liquids · 3 × 2"); the Delete
        // tool shows only the size.
        private string WithRemove(string label)
        {
            string size = label ?? string.Empty;
            if (_holograms.IsErasing)
            {
                int at = size.IndexOf(" · ", StringComparison.Ordinal);
                size = at >= 0 ? size.Substring(at + 3) : string.Empty;
            }

            return size.Length == 0 ? RemoveLabel() : RemoveLabel() + " · " + size;
        }

        private string RemoveLabel()
        {
            if (_removeLabel == null || _removeLabelLitres != _viewModel.LiquidLitres)
            {
                _removeLabelLitres = _viewModel.LiquidLitres;
                _removeLabel = "Remove " + _removeLabelLitres.ToString("0.#", CultureInfo.InvariantCulture) + " L";
            }

            return _removeLabel;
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
