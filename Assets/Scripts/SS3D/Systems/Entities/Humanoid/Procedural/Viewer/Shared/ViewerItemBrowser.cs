using System;
using System.Collections.Generic;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The left plate of a mode that works on an item (<see cref="IViewerItemPicker"/>): the outfit, and every item to pick, by category and search.</summary>
    internal sealed class ViewerItemBrowser
    {
        private readonly IViewerItemPicker _picker;
        private readonly ViewerWorkbench _bench;
        private readonly List<Action> _refreshers;
        private readonly List<Action> _dynamic = new();
        private readonly List<RowView> _rows = new();

        private VisualElement _list;
        private ScrollView _listScroll;
        private TextField _search;
        private VisualElement _categoryChips;
        private bool _scrollPending;
        private string _builtFilter = "\0";
        private MapEditorSubcategory? _builtCategory;
        private int _builtTotal = -1;

        internal ViewerItemBrowser(ViewerWorkbench bench, IViewerItemPicker picker, ViewerWidgets ui)
        {
            _picker = picker;
            _bench = bench;
            _refreshers = ui.Refreshers;
        }

        /// <summary>Brings the chosen item into view in the list (after stepping with the keys).</summary>
        internal void ScrollToSelection() => _scrollPending = true;

        /// <summary>The list follows the search and the category, and its rows the edits.</summary>
        private void Follow()
        {
            ViewerItemCatalog catalog = _bench.Catalog;
            if (_builtFilter != catalog.Filter || _builtCategory != catalog.CategoryFilter || _builtTotal != catalog.Total)
            {
                _dynamic.Clear();
                RebuildCategories();
                RebuildList();
            }

            foreach (Action refresh in _dynamic)
            {
                refresh();
            }

            if (_scrollPending)
            {
                _scrollPending = false;
                ScrollToSelected();
            }
        }

        /// <summary>A short name for a category's chip; the group heading in the list has the map editor's full label.</summary>
        private static string ShortLabel(MapEditorSubcategory category) => category switch
        {
            MapEditorSubcategory.Tools => "TOOLS",
            MapEditorSubcategory.MaterialsAndParts => "PARTS",
            MapEditorSubcategory.Clothing => "CLOTHES",
            MapEditorSubcategory.Medical => "MEDICAL",
            MapEditorSubcategory.FoodAndDrink => "FOOD",
            MapEditorSubcategory.Devices => "DEVICES",
            MapEditorSubcategory.Weapons => "WEAPONS",
            MapEditorSubcategory.Botany => "BOTANY",
            MapEditorSubcategory.Containers => "HOLDERS",
            _ => "MISC",
        };

        internal void Build(VisualElement root)
        {
            _builtTotal = -1;
            VisualElement plate = El(root, "ih-plate", "ih-browser");
            BuildOutfits(plate);
            VisualElement head = El(plate, "ih-head");
            Txt(head, "ITEMS", "ih-title");
            Label count = Txt(head, string.Empty, "ih-count");
            _refreshers.Add(() =>
            {
                string text = $"{_bench.Catalog.Shown.Count}/{_bench.Catalog.Total}";
                if (count.text != text)
                {
                    count.text = text;
                }
            });

            VisualElement search = El(plate, "ih-search");
            _search = new TextField();
            _search.AddToClassList("ih-search__field");
            _search.textEdition.placeholder = "SEARCH";
            _search.RegisterValueChangedCallback(change => _bench.Catalog.Filter = change.newValue);
            _search.RegisterCallback<KeyDownEvent>(key =>
            {
                if (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.keyCode == KeyCode.Escape)
                {
                    _search.Blur();
                }
            });
            search.Add(_search);
            Btn(search, "×", () =>
            {
                _search.value = string.Empty;
                _bench.Catalog.Filter = string.Empty;
            }, "ih-search__clear");

            _categoryChips = El(plate, "ih-chips");
            ScrollView list = new(ScrollViewMode.Vertical);
            list.AddToClassList("ih-list");
            plate.Add(list);
            _list = list.contentContainer;
            _listScroll = list;
            Txt(plate, "UP DOWN STEP  ·  RIGHT DRAG ORBITS", "ih-foot");
            _refreshers.Add(Follow);
        }

        /// <summary>
        /// What the body wears, over the items: none or a job's clothes, to see the hold against sleeves, gloves and armour. Chips
        /// that wrap, so another job adds a chip and never widens a bar.
        /// </summary>
        private void BuildOutfits(VisualElement plate)
        {
            ViewerOutfit outfit = _bench.Outfit;
            if (outfit.Count <= 1)
            {
                return;
            }

            Txt(plate, "OUTFIT", "ih-cap");
            VisualElement chips = El(plate, "ih-chips", "ih-chips--outfit");
            for (int i = 0; i < outfit.Count; i++)
            {
                int index = i;
                VisualElement chip = El(chips, "ih-chip", "cat-all");
                Txt(chip, outfit.LabelOf(i), "ih-chip__label");
                chip.AddManipulator(new Clickable(() => outfit.Pick(index)));
                _refreshers.Add(() => chip.EnableInClassList("is-on", outfit.Index == index));
            }
        }

        private void RebuildCategories()
        {
            _categoryChips.Clear();
            ViewerItemCatalog catalog = _bench.Catalog;
            AddCategoryChip(null, "ALL", catalog.Total);
            foreach (MapEditorSubcategory category in catalog.Categories)
            {
                AddCategoryChip(category, ShortLabel(category), catalog.CountIn(category));
            }
        }

        private void AddCategoryChip(MapEditorSubcategory? category, string label, int count)
        {
            VisualElement chip = El(_categoryChips, "ih-chip", category.HasValue ? CategoryClass(category.Value) : "cat-all");
            El(chip, "ih-chip__dot", "ih-tint-bg");
            Txt(chip, label, "ih-chip__label");
            Txt(chip, count.ToString(), "ih-chip__count");
            chip.AddManipulator(new Clickable(() => _bench.Catalog.CategoryFilter = category));
            _dynamic.Add(() => chip.EnableInClassList("is-on", _bench.Catalog.CategoryFilter == category));
        }

        private sealed class RowView
        {
            internal ViewerItemCatalog.Entry Entry;
            internal VisualElement Element;
            internal VisualElement Dirty;
        }

        private void RebuildList()
        {
            ViewerItemCatalog catalog = _bench.Catalog;
            _builtFilter = catalog.Filter;
            _builtCategory = catalog.CategoryFilter;
            _builtTotal = catalog.Total;
            _list.Clear();
            _rows.Clear();
            MapEditorSubcategory? last = null;
            foreach (ViewerItemCatalog.Entry entry in catalog.Shown)
            {
                if (catalog.CategoryFilter == null && last != entry.Category)
                {
                    last = entry.Category;
                    VisualElement header = El(_list, "ih-group", CategoryClass(entry.Category));
                    El(header, "ih-group__bar", "ih-tint-bg");
                    Txt(header, ViewerItemCatalog.LabelOf(entry.Category).ToUpperInvariant(), "ih-group__label", "ih-tint-text");
                    Txt(header, catalog.CountIn(entry.Category).ToString(), "ih-group__count");
                }

                AddRow(entry);
            }

            if (catalog.Shown.Count == 0)
            {
                Txt(_list, catalog.Total == 0 ? "NO ITEM PREFABS UNDER ASSETS/CONTENT" : "NOTHING MATCHES", "ih-empty");
            }
        }

        private void AddRow(ViewerItemCatalog.Entry entry)
        {
            VisualElement row = El(_list, "ih-row", CategoryClass(entry.Category));
            El(row, "ih-row__stripe", "ih-tint-bg");
            Txt(row, entry.Name, "ih-row__name");
            if (!string.IsNullOrEmpty(entry.Detail))
            {
                Txt(row, entry.Detail.ToUpperInvariant(), "ih-row__detail");
            }

            VisualElement dirty = El(row, "ih-row__dirty");
            row.AddManipulator(new Clickable(() =>
            {
                _search.Blur();
                _picker.Select(entry.Prefab);
            }));
            RowView view = new() { Entry = entry, Element = row, Dirty = dirty };
            _rows.Add(view);
            _dynamic.Add(() =>
            {
                bool selected = _picker.PickedItem == entry.Prefab;
                row.EnableInClassList("is-selected", selected);
                dirty.EnableInClassList("is-on", _picker.IsDirty(entry.Prefab));
            });
        }

        private void ScrollToSelected()
        {
            foreach (RowView row in _rows)
            {
                if (row.Entry.Prefab == _picker.PickedItem)
                {
                    _listScroll.ScrollTo(row.Element);
                    return;
                }
            }
        }
    }
}
