using System;
using System.Globalization;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// A Substances sub-tab that places an amount (creative-mode.md §2): Liquids' balls and Gases' clouds. It holds what was
    /// picked and how much a click places or Delete takes away, for <see cref="MapEditorSubSystem"/>; the ghost is that much.
    /// Over the map the wheel changes the amount, and pointing at a tile says what it holds.
    /// </summary>
    public abstract class MapEditorSubstanceTab
    {
        // What the tile under the cursor holds, worded again when the cursor moves to another tile or a moment has passed.
        private const float TileLabelSeconds = 0.25f;

        private readonly ConstructionHologramManager _holograms;
        private readonly Action<string> _openPopover;

        private string _label;
        private string _labelId;
        private float _labelAmount;

        // Wheel turned over the map, short of a whole notch.
        private float _wheel;

        // "Remove 10 L", for the amount it was written for.
        private string _removeLabel;
        private float _removeLabelAmount;

        private Vector2Int _tileLabelTile;
        private float _tileLabelFrom = float.NegativeInfinity;
        private string _tileLabel = string.Empty;

        /// <param name="openPopover">Opens the popover with a key (<see cref="MapEditorView.OpenPopover"/>).</param>
        protected MapEditorSubstanceTab(MapEditorViewModel viewModel, ConstructionHologramManager holograms, Action<string> openPopover)
        {
            ViewModel = viewModel;
            _holograms = holograms;
            _openPopover = openPopover;
        }

        protected MapEditorViewModel ViewModel { get; }

        /// <summary>The sub-tab this is.</summary>
        protected abstract MapEditorSubcategory Tab { get; }

        /// <summary>" L" or " mol".</summary>
        protected abstract string Unit { get; }

        /// <summary>How much a click places, kept on the view model.</summary>
        protected abstract float Amount { get; set; }

        /// <summary>Whether the station's side of it is up to ask.</summary>
        protected abstract bool IsAvailable { get; }

        protected abstract bool TryDecode(string assetName, out string id);

        protected abstract string Encode(string id);

        /// <summary>"Water, 5 L": the cursor label for <paramref name="amount"/> of <paramref name="id"/>.</summary>
        protected abstract string LabelOf(string id, float amount);

        /// <summary>What the tile under <paramref name="point"/> holds, in words, one line each; empty where nothing.</summary>
        protected abstract string DescribeTile(Vector3 point);

        /// <summary>What there is most of over the tile under <paramref name="point"/>, and how much there is in all.</summary>
        protected abstract bool TryGetAt(Vector3 point, out string id, out float amount);

        /// <summary>Something picked in the library: hold it and show its amount. False for an entry of another tab.</summary>
        public bool TrySelect(string assetName)
        {
            if (!TryDecode(assetName, out _))
                return false;

            if (ViewModel.CurrentTool == MapEditorTool.Edit)
                _holograms.SetSelectedMarker(assetName);

            _openPopover(MapEditorSubstanceForm.PopoverKey);
            return true;
        }

        /// <summary>"Water, 5 L" while <paramref name="entry"/> is this tab's, else null.</summary>
        public string Label(MapEditorCatalogEntry entry)
        {
            if (!TryDecode(entry.AssetName, out string id))
                return null;

            // One string per amount held, not one per frame.
            if (_labelId != id || _labelAmount != Amount)
            {
                _labelId = id;
                _labelAmount = Amount;
                _label = LabelOf(id, _labelAmount);
            }

            return _label;
        }

        /// <summary>
        /// On this tab, <paramref name="label"/> with what the tile under the cursor holds below it; <paramref name="label"/> as
        /// it is on other tabs and over an empty tile.
        /// </summary>
        public string WithTile(string label)
        {
            if (ViewModel.CurrentSubcategory != Tab || !IsAvailable)
                return label;

            if (IsRemoving)
                label = WithRemove(label);

            Vector3 point = _holograms.GetPlacementPoint(forceTileSnap: true);
            Vector2Int tile = new(Mathf.RoundToInt(point.x), Mathf.RoundToInt(point.z));
            if (tile != _tileLabelTile || Time.unscaledTime >= _tileLabelFrom + TileLabelSeconds)
            {
                _tileLabelTile = tile;
                _tileLabelFrom = Time.unscaledTime;
                _tileLabel = DescribeTile(point);
            }

            return _tileLabel.Length == 0 ? label : string.IsNullOrEmpty(label) ? _tileLabel : label + "\n" + _tileLabel;
        }

        /// <summary>
        /// Runs every frame. While this tab's entry is held (or Delete or Ctrl takes some away) with the cursor over the map, the
        /// wheel changes how much a click places or takes away (<see cref="MapEditorSubstances.Scrolled"/>; Shift: ten steps a
        /// notch) instead of zooming. True while it counts, so the camera leaves the wheel alone.
        /// </summary>
        public bool Scroll(bool mouseOverUI)
        {
            Mouse mouse = Mouse.current;
            bool counts = !mouseOverUI && mouse != null && ViewModel.CurrentSubcategory == Tab
                          && (IsRemoving || (ViewModel.CurrentTool == MapEditorTool.Edit
                                             && TryDecode(ViewModel.SelectedEntry?.AssetName, out _)));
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
                Amount = MapEditorSubstances.Scrolled(Amount, notches, keyboard != null && keyboard.shiftKey.isPressed);
            }

            return true;
        }

        /// <summary>
        /// On this tab, Dropper holds what there is most of over the tile under the cursor, and as much; the ordinary pick is for
        /// the other tabs. False off the tab or where there is nothing.
        /// </summary>
        public bool TryCopy(MapEditorCatalog catalog, Vector3 position)
        {
            if (ViewModel.CurrentSubcategory != Tab || !IsAvailable || !TryGetAt(position, out string id, out float amount)
                || !catalog.TryGetEntry(Encode(id), out MapEditorCatalogEntry entry))
                return false;

            Amount = amount;
            ViewModel.SelectEntry(entry, null);
            ViewModel.SetTool(MapEditorTool.Edit);
            return TrySelect(entry.AssetName);
        }

        /// <summary>The ghost takes the size of the new amount. Subclasses call it when their amount changes.</summary>
        protected void HoldAgain()
        {
            if (ViewModel.CurrentTool == MapEditorTool.Edit && TryDecode(ViewModel.SelectedEntry?.AssetName, out _))
                _holograms.SetSelectedMarker(ViewModel.SelectedEntry.AssetName);
        }

        private bool IsRemoving => ViewModel.CurrentTool == MapEditorTool.Delete || _holograms.IsErasing;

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
            if (_removeLabel == null || _removeLabelAmount != Amount)
            {
                _removeLabelAmount = Amount;
                _removeLabel = "Remove " + _removeLabelAmount.ToString("0.#", CultureInfo.InvariantCulture) + Unit;
            }

            return _removeLabel;
        }
    }
}
