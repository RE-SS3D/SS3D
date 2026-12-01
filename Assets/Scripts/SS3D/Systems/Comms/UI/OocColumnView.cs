using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The out-of-character column on the HUD layer (comms.md §7): draws what <see cref="OocColumnModel"/> collects.
    /// Click-through except where lines are showing, so hovering them recalls the history and a persistent line's
    /// dismiss button works; the rest of the right edge stays the world's.
    /// </summary>
    public sealed class OocColumnView
    {
        private readonly StyleSheet _styleSheet;
        private readonly Dictionary<long, VisualElement> _rows = new();
        private readonly List<long> _order = new();
        private VisualElement _root;
        private VisualElement _lines;

        /// <summary>The pointer is over a showing line: the controller recalls the history while it is.</summary>
        public bool Hovered { get; private set; }

        /// <summary>The player dismissed a persistent line.</summary>
        public event Action<long> DismissRequested;

        public OocColumnView(StyleSheet styleSheet) => _styleSheet = styleSheet;

        public void Attach(VisualElement layerRoot)
        {
            _root = new VisualElement { name = "ooc-column", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("ooc-column");
            if (_styleSheet != null) _root.styleSheets.Add(_styleSheet);

            _lines = new VisualElement { name = "ooc-column-lines", pickingMode = PickingMode.Position };
            _lines.AddToClassList("ooc-column__lines");
            _lines.RegisterCallback<PointerEnterEvent>(_ => Hovered = true);
            _lines.RegisterCallback<PointerLeaveEvent>(_ => Hovered = false);
            _root.Add(_lines);
            layerRoot.Add(_root);
        }

        public void Detach()
        {
            _root?.RemoveFromHierarchy();
            _root = null;
            _lines = null;
            _rows.Clear();
            _order.Clear();
            Hovered = false;
        }

        public void SetShown(bool shown)
        {
            if (_root == null) return;
            _root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) Hovered = false;
        }

        /// <summary>Draws <paramref name="shown"/> top to bottom; rows are rebuilt only when the set of lines changes.</summary>
        public void Render(IReadOnlyList<OocColumnModel.Shown> shown)
        {
            if (_lines == null) return;

            bool same = shown.Count == _order.Count;
            for (int i = 0; same && i < shown.Count; i++) same = shown[i].Message.Id == _order[i];
            if (!same)
            {
                _lines.Clear();
                _order.Clear();
                Dictionary<long, VisualElement> kept = new();
                foreach (OocColumnModel.Shown line in shown)
                {
                    if (!_rows.TryGetValue(line.Message.Id, out VisualElement row)) row = BuildRow(line.Message);
                    kept[line.Message.Id] = row;
                    _lines.Add(row);
                    _order.Add(line.Message.Id);
                }

                _rows.Clear();
                foreach (KeyValuePair<long, VisualElement> pair in kept) _rows[pair.Key] = pair.Value;
            }

            for (int i = 0; i < shown.Count; i++) _rows[shown[i].Message.Id].style.opacity = shown[i].Opacity;

            // Nothing to hover once the lines are gone: let clicks through the whole column again.
            _lines.pickingMode = shown.Count > 0 ? PickingMode.Position : PickingMode.Ignore;
            if (shown.Count == 0) Hovered = false;
        }

        private VisualElement BuildRow(OocChatMessage message)
        {
            VisualElement row = new() { pickingMode = PickingMode.Ignore };
            row.AddToClassList("ooc-line");
            row.AddToClassList(message.IsSystem ? "ooc-line--system" : "ooc-line--" + OocChatFormat.ClassSuffix(message.Channel));
            row.EnableInClassList("ooc-line--persistent", message.Persistent);

            row.Add(Text(message.IsSystem ? "SERVER" : OocChatFormat.Tag(message.Channel), "ooc-line__tag"));
            string name = OocChatFormat.SenderName(message);
            if (name.Length > 0) row.Add(Text(name + ":", "ooc-line__name"));
            row.Add(Text(message.Text, "ooc-line__text"));

            if (message.Persistent)
            {
                long id = message.Id;
                Button dismiss = new(() => DismissRequested?.Invoke(id)) { text = "×", tooltip = "Dismiss" };
                dismiss.AddToClassList("ooc-line__dismiss");
                row.Add(dismiss);
            }

            return row;
        }

        private static Label Text(string text, string className)
        {
            // Player-supplied text: never interpret rich-text tags.
            Label label = new(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            if (className != "ooc-line__tag") label.AddToClassList("font-body");
            return label;
        }
    }
}
