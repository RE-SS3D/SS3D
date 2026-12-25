using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Templates tool's dock, in the object library's place and made of its parts: Rooms and Shuttles down the rail,
    /// along the header the kinds the open one holds and the search, and a card per saved template. Pages, never scrolls.
    /// </summary>
    internal sealed class MapEditorTemplateDock
    {
        // As in MapEditorView: the panel's chrome, header row and strip, and the header alone when minimised.
        private const float ChromePx = 74f;
        private const float MinimisedPx = 44f;
        private const float ExpandedShare = 0.6f;
        private const int MaxRows = 3;

        // A card's footprint with its margins (.map-editor-template), and the narrower first one's.
        private const float CardWidthPx = 234f;
        private const float CardHeightPx = 198f;
        private const float CreateWidthPx = 138f;
        private const float MessageRowPx = 70f;

        private readonly MapEditorViewModel _vm;
        private readonly MapEditorIconsSo _icons;
        private readonly InputTextEntryScope _textEntry = new();
        private readonly MapEditorTemplateCards _cards;
        private readonly Dictionary<TileGroupUse, Button> _uses = new();
        private VisualElement _parent;
        private VisualElement _region;
        private VisualElement _rail;
        private VisualElement _kinds;
        private VisualElement _body;
        private VisualElement _viewport;
        private VisualElement _grid;
        private TextField _search;
        private Button _collapse;
        private Button _expand;
        private MapEditorView.SwitchRow _clear;
        private MapEditorSubcategoryStrip _strip;
        private Size _size = Size.Normal;
        private float _drawnWidth;
        private int _page;
        private int _pages = 1;
        private string _pageKey;
        private bool _visible;

        public MapEditorTemplateDock(MapEditorViewModel viewModel, MapEditorIconsSo icons)
        {
            _vm = viewModel;
            _icons = icons;
            _cards = new MapEditorTemplateCards(viewModel.TileGroups, icons, _textEntry, DrawGrid);
        }

        private enum Size
        {
            Minimised,
            Normal,
            Expanded,
        }

        public float Height => _size == Size.Minimised ? MinimisedPx : ChromePx + Rows * CardHeightPx;

        private MapEditorTileGroups Model => _vm.TileGroups;

        private int Rows
        {
            get
            {
                if (_size != Size.Expanded)
                    return 1;

                float height = _parent != null && _parent.layout.height > 100f ? _parent.layout.height : 1080f;
                return Mathf.Clamp(Mathf.FloorToInt((ExpandedShare * height - ChromePx) / CardHeightPx), 2, MaxRows);
            }
        }

        public void Build(VisualElement parent)
        {
            _parent = parent;
            _region = Element("map-editor-region", "map-editor-region--bottom", "map-editor-bottom-row");
            _region.name = "template-dock";
            _region.style.display = DisplayStyle.None;

            _rail = Element("map-editor-mode-rail");
            foreach (TileGroupUse use in new[] { TileGroupUse.Room, TileGroupUse.Shuttle })
            {
                Button tab = new(() => Browse(use, null)) { text = use == TileGroupUse.Shuttle ? "Shuttles" : "Rooms" };
                tab.AddToClassList("map-editor-mode-tab");
                tab.AddToClassList("map-editor-tpl-edge--" + MapEditorTemplateLook.StyleOf(use));
                _uses[use] = tab;
                _rail.Add(tab);
            }

            VisualElement library = Element("map-editor-library");
            library.Add(BuildHeader());
            library.Add(BuildBody());
            _region.Add(_rail);
            _region.Add(library);

            // The editor builds its view again each time it opens; the model outlives it.
            _region.RegisterCallback<AttachToPanelEvent>(_ => Model.Changed += Draw);
            _region.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Model.Changed -= Draw;
                _textEntry.Exit();
            });
            parent.Add(_region);
        }

        public void Refresh()
        {
            bool show = _vm.ShowsTemplates && !_vm.HideUI;
            bool opened = show && !_visible;
            _visible = show;
            _region.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            _region.style.height = Height;
            if (!show)
            {
                _cards.Calm();
                return;
            }

            if (!opened)
                return;

            Model.RequestList();
            Draw();
        }

        private static VisualElement Element(params string[] classes)
        {
            VisualElement element = new() { pickingMode = PickingMode.Position };
            foreach (string name in classes)
                element.AddToClassList(name);
            return element;
        }

        private VisualElement BuildHeader()
        {
            VisualElement header = Element("map-editor-library-header");
            _kinds = Element("map-editor-subcat-row");
            header.Add(_kinds);

            VisualElement search = Element("map-editor-search");
            search.Add(MapEditorChrome.Icon(_icons != null ? _icons.Search : null, "map-editor-search-icon"));
            _search = new TextField { name = "template-search" };
            _search.AddToClassList("map-editor-search-field");
            _search.textEdition.placeholder = "Search templates";
            _search.textEdition.hidePlaceholderOnFocus = true;
            _search.RegisterCallback<FocusInEvent>(_ =>
            {
                _textEntry.Enter();
                search.AddToClassList("map-editor-search--focus");
            });
            _search.RegisterCallback<FocusOutEvent>(_ =>
            {
                _textEntry.Exit();
                search.RemoveFromClassList("map-editor-search--focus");
            });
            _search.RegisterValueChangedCallback(evt => Model.SetSearch(evt.newValue));
            search.Add(_search);
            header.Add(search);

            VisualElement buttons = Element("map-editor-library-header__buttons");
            _collapse = MapEditorChrome.HeaderIconButton(_icons != null ? _icons.PanelCollapse : null, "Minimize panel", () => Resize(Size.Minimised));
            _expand = MapEditorChrome.HeaderIconButton(_icons != null ? _icons.PanelExpand : null, "Expand panel", () => Resize(Size.Expanded));
            buttons.Add(_collapse);
            buttons.Add(_expand);
            header.Add(buttons);
            return header;
        }

        private VisualElement BuildBody()
        {
            _body = Element("map-editor-library-body");
            _strip = new MapEditorSubcategoryStrip(StepPage, DrawGrid);
            VisualElement strip = _strip.Build();
            _clear = MapEditorSelectPanel.ClearSwitch(Model);
            _clear.AddToClassList("map-editor-template-clear");
            strip.Insert(strip.childCount - 1, _clear);
            _body.Add(strip);

            _viewport = Element("map-editor-grid-viewport");
            _grid = Element("map-editor-grid");
            _viewport.Add(_grid);
            _viewport.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_visible && Mathf.Abs(_viewport.layout.width - _drawnWidth) >= 1f)
                    DrawGrid();
            });
            _viewport.RegisterCallback<WheelEvent>(evt =>
            {
                StepPage(evt.delta.y > 0f ? 1 : -1);
                evt.StopPropagation();
            });
            _body.Add(_viewport);
            return _body;
        }

        private void Browse(TileGroupUse use, string kind)
        {
            _cards.Calm();
            Model.Browse(use, kind);
        }

        private void Resize(Size extreme)
        {
            _size = _size == extreme ? Size.Normal : extreme;
            Draw();

            // What sits above the dock follows it.
            _vm.NotifyChanged();
        }

        private void StepPage(int step)
        {
            int next = Mathf.Clamp(_page + step, 0, _pages - 1);
            if (next == _page)
                return;

            _page = next;
            DrawGrid();
        }

        private void Draw()
        {
            if (!_visible)
                return;

            bool open = _size != Size.Minimised;
            _region.style.height = Height;
            _rail.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _body.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _collapse.EnableInClassList("map-editor-header-icon-btn--active", _size == Size.Minimised);
            _expand.EnableInClassList("map-editor-header-icon-btn--active", _size == Size.Expanded);

            foreach (KeyValuePair<TileGroupUse, Button> use in _uses)
                use.Value.EnableInClassList("map-editor-mode-tab--active", use.Key == Model.Use);
            if (_search.value != Model.Search)
                _search.SetValueWithoutNotify(Model.Search);
            _clear.SetValueWithoutNotify(Model.ClearUnderEmpty);

            DrawKinds();
            DrawGrid();
        }

        /// <summary>All, then the kinds the open list holds something of.</summary>
        private void DrawKinds()
        {
            _kinds.Clear();
            AddKind("All", null, MapEditorTemplateLook.StyleOf(Model.Use));
            foreach (TemplateKind kind in TemplateKind.Of(Model.Use))
            {
                if (Model.Groups.Any(group => group.Use == Model.Use && group.Kind == kind.Id))
                    AddKind(kind.Id, kind.Id, kind.Style);
            }
        }

        private void AddKind(string label, string kind, string style)
        {
            bool active = Model.Search.Trim().Length == 0 && Model.Kind == kind;
            Button tab = new(() => Browse(Model.Use, kind)) { text = label, name = "template-kind-" + label };
            tab.AddToClassList("map-editor-subcat-tab");
            tab.EnableInClassList("map-editor-subcat-tab--active", active);
            tab.EnableInClassList("map-editor-tpl-edge--" + style, active);
            _kinds.Add(tab);
        }

        private void DrawGrid()
        {
            if (!_visible || _size == Size.Minimised)
                return;

            _grid.Clear();
            _drawnWidth = _viewport.layout.width;

            // Before the first layout there is no width: a full-HD dock's, and the geometry callback draws again at the real one.
            float width = _drawnWidth > 1f ? _drawnWidth : 1700f;
            bool searching = Model.Search.Trim().Length > 0;
            IReadOnlyList<TileGroupSummary> shown = Model.Shown();
            int shownRow = 0;
            List<PaletteRow> rows = searching && shown.Count == 0
                ? new List<PaletteRow> { new() { Message = $"No matches for \"{Model.Search.Trim()}\" in any tab.", Height = MessageRowPx } }
                : CardRows(shown, width, withCreate: !searching, out shownRow);

            List<int> starts = MapEditorPaletteRows.Paginate(rows, Rows * CardHeightPx);
            string key = $"{Model.Use}|{Model.Kind}|{Model.Search}|{width}|{Rows}";
            if (key != _pageKey || shownRow > 0)
                _page = starts.FindLastIndex(start => start <= shownRow);
            _pageKey = key;
            _pages = starts.Count;
            _page = Mathf.Clamp(_page, 0, _pages - 1);

            int end = _page + 1 < _pages ? starts[_page + 1] : rows.Count;
            for (int index = starts[_page]; index < end; index++)
                _grid.Add(BuildRow(rows[index]));

            _strip.ShowCaption(searching ? "RESULTS FROM EVERY TAB" : $"{shown.Count} TEMPLATE{(shown.Count == 1 ? string.Empty : "S")}");
            _strip.SetPages(_page, _pages);
        }

        /// <param name="shownRow">The row of the template just saved, whose page opens; 0 when there is none.</param>
        private List<PaletteRow> CardRows(IReadOnlyList<TileGroupSummary> shown, float width, bool withCreate, out int shownRow)
        {
            List<PaletteRow> rows = new();
            shownRow = 0;
            float used = 0f;
            void Add(float cardWidth, Func<VisualElement> build)
            {
                if (rows.Count == 0 || used + cardWidth > width)
                {
                    rows.Add(new PaletteRow { Builders = new List<Func<VisualElement>>(), Height = CardHeightPx });
                    used = 0f;
                }

                rows[rows.Count - 1].Builders.Add(build);
                used += cardWidth;
            }

            if (withCreate)
                Add(CreateWidthPx, _cards.BuildCreate);
            foreach (TileGroupSummary template in shown)
            {
                Add(CardWidthPx, () => _cards.Build(template));
                if (template.Name == Model.ShowName)
                    shownRow = rows.Count - 1;
            }

            return rows;
        }

        private static VisualElement BuildRow(PaletteRow row)
        {
            if (row.Message != null)
            {
                Label message = new(row.Message) { enableRichText = false };
                message.AddToClassList("map-editor-stub-message");
                return message;
            }

            VisualElement element = Element("map-editor-grid-row");
            foreach (Func<VisualElement> build in row.Builders)
                element.Add(build());
            return element;
        }
    }
}
