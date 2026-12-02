using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The library's third menu: the strip under the category tabs. It holds the open category's subcategories (the folder
    /// headings inside it, such as Atmos, Power and Disposal in Machines) as tabs, and at its right end the page buttons.
    /// It remembers which subcategory was open in each category this session.
    /// </summary>
    internal sealed class MapEditorSubcategoryStrip
    {
        private readonly Action<int> _stepPage;
        private readonly Action _picked;
        private readonly Dictionary<MapEditorSubcategory, string> _openIn = new();
        private MapEditorSubcategory _lastCategory;
        private string _lastHeld;
        private VisualElement _tabs;
        private Label _label;
        private VisualElement _pager;
        private Label _pageLabel;
        private Button _previous;
        private Button _next;

        /// <param name="stepPage">The page buttons: -1 for the previous page, 1 for the next.</param>
        /// <param name="picked">A subcategory tab was clicked (its choice is already remembered): redraw the grid.</param>
        public MapEditorSubcategoryStrip(Action<int> stepPage, Action picked)
        {
            _stepPage = stepPage;
            _picked = picked;
        }

        public VisualElement Build()
        {
            VisualElement strip = new() { pickingMode = PickingMode.Position, name = "palette-strip" };
            strip.AddToClassList("map-editor-library-strip");

            // The caption stands at the left, where the tabs would; it is shown only while there are none.
            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.AddToClassList("map-editor-strip-label");
            _label.style.display = DisplayStyle.None;
            strip.Add(_label);

            _tabs = new VisualElement { pickingMode = PickingMode.Position, name = "palette-headings" };
            _tabs.AddToClassList("map-editor-heading-row");
            strip.Add(_tabs);

            _pager = new VisualElement { pickingMode = PickingMode.Position, name = "palette-pager" };
            _pager.AddToClassList("map-editor-pager");
            _previous = PagerButton("‹", "Previous page (mouse wheel up)", -1, "palette-page-prev");
            _pageLabel = new Label("1 / 1") { pickingMode = PickingMode.Ignore, name = "palette-page-label" };
            _pageLabel.AddToClassList("map-editor-pager__label");
            _next = PagerButton("›", "Next page (mouse wheel down)", 1, "palette-page-next");
            _pager.Add(_previous);
            _pager.Add(_pageLabel);
            _pager.Add(_next);
            _pager.style.display = DisplayStyle.None;
            strip.Add(_pager);
            return strip;
        }

        /// <summary>
        /// The subcategory to show: the held entry's when something new is held (or the category just opened), else the one
        /// last opened in this category, else the first.
        /// </summary>
        public string Choose(MapEditorSubcategory category, IReadOnlyList<MapEditorHeadingGroup> groups, string heldAssetName)
        {
            bool changed = heldAssetName != _lastHeld || category != _lastCategory;
            _lastHeld = heldAssetName;
            _lastCategory = category;

            if (changed && heldAssetName != null)
            {
                foreach (MapEditorHeadingGroup group in groups)
                {
                    if (group.Entries.Any(entry => string.Equals(entry.AssetName, heldAssetName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _openIn[category] = group.Heading;
                        return group.Heading;
                    }
                }
            }

            if (_openIn.TryGetValue(category, out string remembered)
                && groups.Any(group => string.Equals(group.Heading, remembered, StringComparison.OrdinalIgnoreCase)))
                return remembered;

            return groups[0].Heading;
        }

        /// <summary>Draws the tabs for <paramref name="groups"/> (none for null or a single group) with <paramref name="active"/> open.</summary>
        public void ShowTabs(MapEditorSubcategory category, IReadOnlyList<MapEditorHeadingGroup> groups, string active)
        {
            _tabs.Clear();
            _label.style.display = DisplayStyle.None;
            if (groups == null || groups.Count < 2)
                return;

            foreach (MapEditorHeadingGroup group in groups)
            {
                string heading = group.Heading;
                Button tab = new(() =>
                {
                    _openIn[category] = heading;
                    _picked();
                })
                {
                    text = heading,
                    name = "heading-tab-" + heading,
                    tooltip = $"{heading}: {group.Entries.Count}",
                };
                tab.AddToClassList("map-editor-heading-tab");
                tab.EnableInClassList("map-editor-heading-tab--active", string.Equals(heading, active, StringComparison.OrdinalIgnoreCase));
                _tabs.Add(tab);
            }
        }

        /// <summary>With no tabs to show, the strip says what the grid holds ("11 OBJECTS", or that it is search results).</summary>
        public void ShowCaption(string text)
        {
            _label.text = text;
            _label.style.display = DisplayStyle.Flex;
        }

        /// <summary>The page buttons: shown from two pages up, and each disabled at its end.</summary>
        public void SetPages(int index, int count)
        {
            _pager.style.display = count > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _pageLabel.text = $"{index + 1} / {count}";
            _previous.SetEnabled(index > 0);
            _next.SetEnabled(index < count - 1);
        }

        private Button PagerButton(string glyph, string tooltip, int step, string name)
        {
            Button button = new(() => _stepPage(step)) { text = glyph, tooltip = tooltip, name = name };
            button.AddToClassList("map-editor-pager__btn");
            return button;
        }
    }
}
