using SS3D.Data.AssetDatabases;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The object library's grid, under three menus: layers (the rail), categories (the header's tabs) and
    /// subcategories (the strip's tabs, the folder headings inside a category). Slots come in pages (no scrolling), and
    /// a family's variants are drawn inside its one slot. Paging arithmetic is in <see cref="MapEditorPaletteRows"/>.
    /// </summary>
    public sealed partial class MapEditorView
    {
        private VisualElement _subcatRow;
        private VisualElement _gridViewport;
        private MapEditorSubcategoryStrip _strip;
        private int _pageIndex;
        private int _pageCount = 1;
        private string _pageKey;

        /// <summary>The categories of the open layer, as the header's tabs.</summary>
        private void RebuildSubcategories()
        {
            _subcatRow.Clear();
            _subcatButtons.Clear();

            // Sandbox-restricted and empty sub-tabs are not drawn (MapEditorCatalog.IsShown).
            foreach (MapEditorSubTab row in _vm.ShownSubTabs(_vm.CurrentMode))
            {
                Button tab = CreateSubcategoryTab(row.Id);
                _subcatButtons[row.Id] = tab;
                _subcatRow.Add(tab);
            }
        }

        private int GridColumns()
        {
            float width = _gridViewport?.layout.width ?? 0f;
            // Before the first layout there is no width: a generous guess, and the geometry callback redraws at the real one.
            return width <= 1f ? 12 : Math.Max(1, Mathf.FloorToInt(width / GridSlotOuterWidthPx));
        }

        private void RebuildGrid()
        {
            if (_grid == null || _paletteMode == PaletteMode.Min)
                return;

            _grid.Clear();

            if ((_vm.OpenPopover == GasMarkerPopover && _vm.CurrentSubcategory != MapEditorSubcategory.StartingAir)
                || (_vm.OpenPopover == MapEditorLiquidForm.PopoverKey && _vm.CurrentSubcategory != MapEditorSubcategory.Liquids))
                ClosePopover();

            int columns = GridColumns();
            List<PaletteRow> rows = BuildPaletteRows(columns, out string heading);
            List<int> pageStarts = MapEditorPaletteRows.Paginate(
                rows, PaletteHeight(_paletteMode) - PanelChromePx - HeaderBlockPx - StripBlockPx);

            // A new tab, subcategory, search or width starts on the page holding what is picked (else the first); a pick
            // keeps its page.
            string key = $"{(int)_vm.CurrentSubcategory}|{heading}|{_vm.SearchText}|{columns}|{RowsPerPage(_paletteMode)}";
            if (key != _pageKey)
            {
                _pageKey = key;
                _pageIndex = MapEditorPaletteRows.PageHolding(rows, pageStarts, _vm.SelectedEntry);
            }

            _pageIndex = Mathf.Clamp(_pageIndex, 0, pageStarts.Count - 1);
            int first = pageStarts[_pageIndex];
            int end = _pageIndex + 1 < pageStarts.Count ? pageStarts[_pageIndex + 1] : rows.Count;
            for (int index = first; index < end; index++)
                _grid.Add(BuildRowElement(rows[index]));

            _pageCount = Math.Max(1, pageStarts.Count);
            _strip.SetPages(_pageIndex, _pageCount);

        }

        /// <param name="heading">The subcategory shown, or null when the category has none (or a search or Rooms is on).</param>
        private List<PaletteRow> BuildPaletteRows(int columns, out string heading)
        {
            List<PaletteRow> rows = new();
            heading = null;
            _strip.ShowTabs(_vm.CurrentSubcategory, null, null);
            if (_vm.IsSearching)
            {
                _strip.ShowCaption("RESULTS FROM EVERY TAB");
                IReadOnlyList<MapEditorSearchGroup> groups = _catalog.Search(_vm.SearchText, _vm.Capabilities.RestrictedPalette);
                if (groups.Count == 0)
                {
                    rows.Add(new PaletteRow { Message = $"No matches for \"{_vm.SearchText.Trim()}\" in any tab.", Height = MessageRowPx });
                    return rows;
                }

                // Search groups come from every tab, each headed with where it lives.
                foreach (MapEditorSearchGroup group in groups)
                    AddSlotRows(rows, group.Heading, "search-group-" + group.SubTab.Id, _catalog.SlotsFor(group.Entries), columns);

                return rows;
            }

            if (_vm.CurrentSubcategory == MapEditorSubcategory.Rooms)
            {
                List<Func<VisualElement>> builders = RoomPaletteBuilders();
                for (int start = 0; start < builders.Count; start += columns)
                {
                    rows.Add(new PaletteRow
                    {
                        Builders = builders.GetRange(start, Math.Min(columns, builders.Count - start)),
                        Height = GridSlotOuterHeightPx,
                    });
                }

                return rows;
            }

            List<MapEditorCatalogEntry> entries = _catalog
                .Query(_vm.CurrentMode, _vm.CurrentSubcategory, null)
                .ToList();
            if (entries.Count == 0)
            {
                rows.Add(new PaletteRow { Message = "Nothing here yet.", Height = MessageRowPx });
                return rows;
            }

            // The category's subcategories are its folder headings (a heading counts entries, not slots; families fold within
            // each). Each is a tab: only the open one's slots are drawn. A category with none is drawn whole.
            IReadOnlyList<MapEditorHeadingGroup> headings =
                MapEditorCatalog.GroupByHeading(MapEditorSubTabs.Get(_vm.CurrentSubcategory), entries);
            if (headings.Count == 1 && headings[0].Heading == null)
            {
                IReadOnlyList<MapEditorPaletteSlot> all = MapEditorCatalog.GroupFamilies(headings[0].Entries);
                _strip.ShowCaption($"{all.Count} OBJECT{(all.Count == 1 ? string.Empty : "S")}");
                AddSlotRows(rows, null, null, all, columns);
                return rows;
            }

            heading = _strip.Choose(_vm.CurrentSubcategory, headings, _vm.SelectedEntry?.AssetName);
            _strip.ShowTabs(_vm.CurrentSubcategory, headings, heading);
            foreach (MapEditorHeadingGroup group in headings)
            {
                if (string.Equals(group.Heading, heading, StringComparison.OrdinalIgnoreCase))
                    AddSlotRows(rows, null, null, MapEditorCatalog.GroupFamilies(group.Entries), columns);
            }

            return rows;
        }

        private void AddSlotRows(List<PaletteRow> rows, string heading, string headingName,
            IReadOnlyList<MapEditorPaletteSlot> slots, int columns)
        {
            if (heading != null)
                rows.Add(new PaletteRow { Heading = heading, HeadingName = headingName, Height = HeadingRowPx });

            for (int start = 0; start < slots.Count; start += columns)
            {
                PaletteRow row = new()
                {
                    Slots = new List<MapEditorPaletteSlot>(),
                    Builders = new List<Func<VisualElement>>(),
                    Height = GridSlotOuterHeightPx,
                };
                for (int index = start; index < Math.Min(slots.Count, start + columns); index++)
                {
                    MapEditorPaletteSlot slot = slots[index];
                    row.Slots.Add(slot);
                    row.Builders.Add(() => BuildSlot(slot));
                }

                rows.Add(row);
            }
        }

        private VisualElement BuildRowElement(PaletteRow row)
        {
            if (row.Heading != null)
            {
                Label heading = new(row.Heading.ToUpperInvariant()) { name = row.HeadingName };
                heading.AddToClassList("map-editor-grid-heading");
                return heading;
            }

            if (row.Message != null)
            {
                Label message = new(row.Message);
                message.AddToClassList("map-editor-stub-message");
                return message;
            }

            VisualElement element = new() { pickingMode = PickingMode.Position };
            element.AddToClassList("map-editor-grid-row");
            foreach (Func<VisualElement> build in row.Builders)
                element.Add(build());

            return element;
        }

        private void StepPage(int step)
        {
            int next = Mathf.Clamp(_pageIndex + step, 0, _pageCount - 1);
            if (next == _pageIndex)
                return;

            _pageIndex = next;
            RebuildGrid();
        }

        private void OnGridWheel(WheelEvent evt)
        {
            if (_pageCount <= 1)
                return;

            StepPage(evt.delta.y > 0f ? 1 : -1);
            evt.StopPropagation();
        }

        /// <summary>The window changed height: the dock keeps its share of it (the expanded library's rows follow).</summary>
        private void OnViewportGeometryChanged(GeometryChangedEvent evt)
        {
            if (Math.Abs(_hudLayer.layout.height - _lastViewportHeight) < 1f)
                return;

            _lastViewportHeight = _hudLayer.layout.height;
            ApplyPaletteMode();
        }

        private void OnGridViewportGeometryChanged(GeometryChangedEvent evt)
        {
            if (_grid == null || _paletteMode == PaletteMode.Min)
                return;

            float width = _gridViewport.layout.width;
            if (width <= 1f || Math.Abs(width - _lastGridViewportWidth) < 1f)
                return;

            _lastGridViewportWidth = width;
            RebuildGrid();
        }

        private GenericObjectSo AssetOf(MapEditorCatalogEntry entry) =>
            MapEditorEntryVisuals.IsVirtual(entry) ? null : _loader.GetAsset(entry.AssetName);

        private Button BuildSlot(MapEditorPaletteSlot paletteSlot)
        {
            MapEditorCatalogEntry entry = _vm.ShownVariant(paletteSlot);
            GenericObjectSo asset = AssetOf(entry);

            Button slot = new(() => AssetSelected?.Invoke(entry, asset));
            slot.AddToClassList("map-editor-slot");
            slot.tooltip = MapEditorEntryVisuals.Tooltip(entry);
            bool active = _vm.SelectedEntry != null &&
                          string.Equals(_vm.SelectedEntry.AssetName, entry.AssetName, StringComparison.OrdinalIgnoreCase);
            slot.EnableInClassList("map-editor-slot--active", active);

            VisualElement iconFrame = new();
            iconFrame.AddToClassList("map-editor-slot__icon-frame");
            slot.Add(iconFrame);

            if (paletteSlot.IsFamily)
            {
                AddFamilyChrome(slot, iconFrame, paletteSlot, entry, active);
                return slot;
            }

            VisualElement icon = new();
            icon.AddToClassList("map-editor-slot__icon");
            MapEditorEntryVisuals.Style(icon, _icons, entry, asset);
            iconFrame.Add(icon);

            Label label = new(MapEditorCatalog.DisplayLabel(entry))
            {
                pickingMode = PickingMode.Ignore,
            };
            label.AddToClassList("map-editor-slot__label");
            slot.Add(label);
            return slot;
        }

        /// <summary>
        /// A family slot: the family's name under the cell, and inside the cell every variant as its own small button,
        /// in a grid for an even count and round a circle for an odd one (<see cref="MapEditorVariantLayout"/>). The
        /// held variant is outlined; V / Shift+V still cycle.
        /// </summary>
        private void AddFamilyChrome(Button slot, VisualElement iconFrame, MapEditorPaletteSlot paletteSlot,
            MapEditorCatalogEntry shown, bool slotActive)
        {
            slot.AddToClassList("map-editor-slot--family");
            slot.tooltip = $"{paletteSlot.Family}: {shown.VariantLabel} — pick a variant, or V / Shift+V to cycle";

            Label family = new(paletteSlot.Family) { pickingMode = PickingMode.Ignore };
            family.AddToClassList("map-editor-slot__label");
            slot.Add(family);

            MapEditorVariantCell[] cells = MapEditorVariantLayout.Layout(paletteSlot.Variants.Count, SlotFramePx - 2f * FrameBorderPx);
            for (int index = 0; index < cells.Length; index++)
                iconFrame.Add(BuildVariantCell(paletteSlot.Variants[index], cells[index], shown, slotActive));
        }

        private Button BuildVariantCell(MapEditorCatalogEntry variant, MapEditorVariantCell cell, MapEditorCatalogEntry shown,
            bool slotActive)
        {
            GenericObjectSo asset = AssetOf(variant);
            Button button = new(() => AssetSelected?.Invoke(variant, asset))
            {
                tooltip = $"{variant.VariantLabel} ({variant.AssetName})",
            };
            button.AddToClassList("map-editor-variant");
            button.style.left = cell.X;
            button.style.top = cell.Y;
            button.style.width = cell.Size;
            button.style.height = cell.Size;

            bool isShown = string.Equals(variant.AssetName, shown.AssetName, StringComparison.OrdinalIgnoreCase);
            button.EnableInClassList("map-editor-variant--shown", isShown);
            button.EnableInClassList("map-editor-variant--held", isShown && slotActive);

            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("map-editor-variant__icon");
            MapEditorEntryVisuals.Style(icon, _icons, variant, asset);
            button.Add(icon);

            // Most variants have no render of their own, so their name is what tells them apart.
            if (asset?.icon == null)
            {
                Label name = new(variant.VariantLabel) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("map-editor-variant__name");
                button.Add(name);
            }

            // The slot is a Button too: keep this press from also picking the shown variant.
            button.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());
            button.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            return button;
        }
    }
}
