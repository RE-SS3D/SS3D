#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The Item Icon Baker's library: every Item prefab (<see cref="ItemIconCatalog"/>) as a grid of its game icons, with
    /// category tabs, a search, a focused item (white line), marks for batch bakes (Ctrl / Shift + click, Ctrl + A),
    /// arrow keys and following the Project window's selection.
    /// </summary>
    internal sealed class ItemIconLibrary
    {
        private const int CellPitch = 106;

        private readonly ItemIconBakerState _state;
        private readonly ItemIconThumbnails _thumbnails;
        private readonly List<ItemIconEntry> _entries = new();
        private readonly List<ItemIconEntry> _shown = new();
        private readonly HashSet<string> _marked = new();
        private readonly Dictionary<string, VisualElement> _cells = new();

        private VisualElement _tabs;
        private VisualElement _grid;
        private ScrollView _scroll;
        private TextField _search;

        public ItemIconLibrary(ItemIconBakerState state, ItemIconThumbnails thumbnails)
        {
            _state = state;
            _thumbnails = thumbnails;
        }

        /// <summary>The focused item changed (the path, or null).</summary>
        public event Action<string> FocusChanged;

        /// <summary>What is shown or marked changed: counts and batch buttons need refreshing.</summary>
        public event Action Changed;

        public IReadOnlyList<ItemIconEntry> Entries => _entries;

        public IReadOnlyList<ItemIconEntry> Shown => _shown;

        public ItemIconEntry Focused => _state.FocusedPath != null ? _entries.Find(e => e.Path == _state.FocusedPath) : null;

        /// <summary>The marked items, in list order: a batch needs at least two (one is just the focus).</summary>
        public List<ItemIconEntry> Marked() => _marked.Count > 1 ? _entries.FindAll(e => _marked.Contains(e.Path)) : new List<ItemIconEntry>();

        public VisualElement BuildSearch()
        {
            VisualElement search = ItemIconBakerUi.Element("icon-baker__search");
            search.Add(ItemIconBakerUi.Element("icon-baker__search-icon"));
            _search = new TextField { value = _state.Search };
            _search.AddToClassList("icon-baker__search-field");
            _search.textEdition.placeholder = "Search items";
            _search.RegisterValueChangedCallback(evt =>
            {
                _state.Search = evt.newValue ?? string.Empty;
                Filter();
            });
            _search.RegisterCallback<FocusInEvent>(_ => search.AddToClassList("icon-baker__search--focus"));
            _search.RegisterCallback<FocusOutEvent>(_ => search.RemoveFromClassList("icon-baker__search--focus"));
            search.Add(_search);
            return search;
        }

        public VisualElement BuildLibrary()
        {
            VisualElement library = ItemIconBakerUi.Element("icon-baker__library");
            library.AddToClassList("icon-baker__plate");
            _tabs = ItemIconBakerUi.Element("icon-baker__tabs");
            library.Add(_tabs);
            _scroll = new ScrollView(ScrollViewMode.Vertical) { focusable = true };
            _scroll.AddToClassList("icon-baker__grid-scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.RegisterCallback<KeyDownEvent>(OnKey);
            _grid = ItemIconBakerUi.Element("icon-baker__grid");
            _scroll.Add(_grid);
            library.Add(_scroll);
            return library;
        }

        /// <summary>Finds the Item prefabs again, keeping icons, marks and the tab where they still apply.</summary>
        public void Rescan()
        {
            _entries.Clear();
            _entries.AddRange(ItemIconCatalog.FindAll());
            HashSet<string> present = new();
            _entries.ForEach(e => present.Add(e.Path));
            _thumbnails.Prune(present);
            _marked.IntersectWith(present);
            if (_state.Category != ItemIconBakerState.AllCategories && !ItemIconCatalog.Categories(_entries).Contains(_state.Category))
            {
                _state.Category = ItemIconBakerState.AllCategories;
            }

            BuildTabs();
            Filter();
            if (Focused == null && _shown.Count > 0)
            {
                Focus(_shown[0].Path, false);
            }
        }

        /// <summary>Re-reads an entry's icon state after its prefab was saved.</summary>
        public void Reread(IEnumerable<string> paths)
        {
            foreach (string path in paths)
            {
                ItemIconEntry entry = _entries.Find(e => e.Path == path);
                if (entry != null)
                {
                    ItemIconCatalog.ReadIconState(entry, AssetDatabase.LoadAssetAtPath<SS3D.Systems.Inventory.Items.Item>(path));
                }

                RefreshCell(path);
            }
        }

        /// <summary>Shown items first, in grid order, then the rest: the order icons render in.</summary>
        public List<string> RenderOrder()
        {
            List<string> order = new();
            _shown.ForEach(e => order.Add(e.Path));
            foreach (ItemIconEntry entry in _entries)
            {
                if (!order.Contains(entry.Path))
                {
                    order.Add(entry.Path);
                }
            }

            return order;
        }

        public void RefreshAllCells()
        {
            foreach (string path in _cells.Keys)
            {
                RefreshCell(path);
            }
        }

        public void RefreshCell(string path)
        {
            if (!_cells.TryGetValue(path, out VisualElement cell))
            {
                return;
            }

            VisualElement icon = cell.Q("icon");
            Texture2D thumb = _thumbnails.Get(path);
            bool failed = _thumbnails.HasFailed(path);
            icon.style.backgroundImage = thumb != null ? new StyleBackground(thumb) : new StyleBackground(StyleKeyword.Null);
            icon.EnableInClassList("icon-baker__cell-icon--glyph", thumb == null);
            icon.EnableInClassList("icon-baker__cell-icon--failed", failed);
            cell.tooltip = failed ? path + "\nNothing to draw: the icon comes out empty." : path;

            ItemIconEntry entry = _entries.Find(e => e.Path == path);
            VisualElement flag = cell.Q("flag");
            flag.style.display = entry is { IconCustomized: true } ? DisplayStyle.Flex : DisplayStyle.None;
            flag.tooltip = entry == null ? null
                : entry.IconRotationOverridden && entry.IconFramed ? "Icon rotated and framed (zoom or position) in the prefab."
                : entry.IconFramed ? "Icon framed (zoom or position) in the prefab."
                : "Icon rotated in the prefab (not the rest pose).";
            bool marked = _marked.Count > 1 && _marked.Contains(path);
            cell.Q("tick").style.display = marked ? DisplayStyle.Flex : DisplayStyle.None;
            cell.EnableInClassList("icon-baker__cell--marked", marked);
            cell.EnableInClassList("icon-baker__cell--active", path == _state.FocusedPath);
        }

        /// <summary>Focuses the item at <paramref name="path"/> if the Project window has selected one.</summary>
        public void FollowProjectSelection()
        {
            if (_grid == null || UnityEditor.Selection.activeObject is not GameObject selected)
            {
                return;
            }

            string path = AssetDatabase.GetAssetPath(selected);
            if (path == _state.FocusedPath || !_entries.Exists(e => e.Path == path))
            {
                return;
            }

            if (!_shown.Exists(e => e.Path == path))
            {
                _state.Category = ItemIconBakerState.AllCategories;
                _state.Search = string.Empty;
                _search?.SetValueWithoutNotify(string.Empty);
                BuildTabs();
                Filter();
            }

            _marked.Clear();
            _marked.Add(path);
            Focus(path, true);
        }

        public void Focus(string path, bool scrollTo)
        {
            bool changed = path != _state.FocusedPath;
            _state.FocusedPath = path;
            RefreshAllCells();
            if (scrollTo && path != null && _cells.TryGetValue(path, out VisualElement cell))
            {
                _scroll.ScrollTo(cell);
            }

            if (changed)
            {
                FocusChanged?.Invoke(path);
            }

            Changed?.Invoke();
        }

        private void BuildTabs()
        {
            if (_tabs == null)
            {
                return;
            }

            _tabs.Clear();
            List<string> categories = ItemIconCatalog.Categories(_entries);
            categories.Insert(0, ItemIconBakerState.AllCategories);
            foreach (string category in categories)
            {
                int count = category == ItemIconBakerState.AllCategories ? _entries.Count : _entries.FindAll(e => e.Category == category).Count;
                Button tab = new(() =>
                {
                    _state.Category = category;
                    BuildTabs();
                    Filter();
                });
                tab.AddToClassList("icon-baker__tab");
                tab.EnableInClassList("icon-baker__tab--active", category == _state.Category);
                tab.style.flexDirection = FlexDirection.Row;
                tab.Add(ItemIconBakerUi.Label(category.ToUpperInvariant(), "icon-baker__tab-label"));
                tab.Add(ItemIconBakerUi.Label(count.ToString(), "icon-baker__tab-count"));
                _tabs.Add(tab);
            }
        }

        private void Filter()
        {
            _shown.Clear();
            string search = _state.Search ?? string.Empty;
            foreach (ItemIconEntry entry in _entries)
            {
                bool inTab = _state.Category == ItemIconBakerState.AllCategories || entry.Category == _state.Category;
                bool matches = search.Length == 0
                    || entry.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                    || entry.Path.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                if (inTab && matches)
                {
                    _shown.Add(entry);
                }
            }

            BuildGrid();
            _thumbnails.QueueMissing(RenderOrder());
            Changed?.Invoke();
        }

        private void BuildGrid()
        {
            if (_grid == null)
            {
                return;
            }

            _grid.Clear();
            _cells.Clear();
            if (_shown.Count == 0)
            {
                _grid.Add(ItemIconBakerUi.Label(
                    _entries.Count == 0 ? "No Item prefabs under Assets/Content." : "Nothing matches.", "icon-baker__empty"));
                return;
            }

            foreach (ItemIconEntry entry in _shown)
            {
                VisualElement cell = ItemIconBakerUi.Element("icon-baker__cell");
                VisualElement frame = ItemIconBakerUi.Element("icon-baker__cell-frame");
                frame.Add(ItemIconBakerUi.Element("icon-baker__cell-icon", "icon"));
                frame.Add(ItemIconBakerUi.Element("icon-baker__cell-flag", "flag"));
                VisualElement tick = ItemIconBakerUi.Element("icon-baker__cell-tick", "tick");
                tick.tooltip = "Marked for BAKE MARKED.";
                frame.Add(tick);
                cell.Add(frame);
                cell.Add(ItemIconBakerUi.Label(entry.DisplayName, "icon-baker__cell-label"));
                cell.RegisterCallback<PointerDownEvent>(evt => OnCellPointer(entry, evt));
                _cells[entry.Path] = cell;
                _grid.Add(cell);
                RefreshCell(entry.Path);
            }
        }

        private void OnCellPointer(ItemIconEntry entry, PointerDownEvent evt)
        {
            if (evt.button != 0)
            {
                return;
            }

            _scroll.Focus();
            if (evt.clickCount == 2)
            {
                AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path));
                return;
            }

            string focused = _state.FocusedPath;
            if (evt.shiftKey && focused != null)
            {
                int from = _shown.FindIndex(e => e.Path == focused);
                int to = _shown.IndexOf(entry);
                if (from >= 0 && to >= 0)
                {
                    _marked.Add(focused);
                    for (int i = Mathf.Min(from, to); i <= Mathf.Max(from, to); i++)
                    {
                        _marked.Add(_shown[i].Path);
                    }
                }
            }
            else if (evt.actionKey)
            {
                if (_marked.Count == 0 && focused != null)
                {
                    _marked.Add(focused);
                }

                if (!_marked.Remove(entry.Path))
                {
                    _marked.Add(entry.Path);
                }
            }
            else
            {
                _marked.Clear();
                _marked.Add(entry.Path);
            }

            Focus(entry.Path, false);
        }

        private void OnKey(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.A && evt.actionKey)
            {
                _marked.Clear();
                _shown.ForEach(e => _marked.Add(e.Path));
                RefreshAllCells();
                Changed?.Invoke();
                evt.StopPropagation();
                return;
            }

            int columns = Mathf.Max(1, Mathf.FloorToInt(_grid.layout.width / CellPitch));
            int delta = evt.keyCode switch
            {
                KeyCode.LeftArrow => -1,
                KeyCode.RightArrow => 1,
                KeyCode.UpArrow => -columns,
                KeyCode.DownArrow => columns,
                _ => 0,
            };
            if (delta == 0 || _shown.Count == 0)
            {
                return;
            }

            int index = _shown.FindIndex(e => e.Path == _state.FocusedPath);
            index = index < 0 ? 0 : Mathf.Clamp(index + delta, 0, _shown.Count - 1);
            _marked.Clear();
            _marked.Add(_shown[index].Path);
            Focus(_shown[index].Path, true);
            evt.StopPropagation();
        }
    }
}
#endif
