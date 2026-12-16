using System;
using System.Collections.Generic;
using SS3D.Systems.Settings;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The out-of-character column on the HUD layer (comms.md §7): draws what <see cref="OocColumnModel"/> collects.
    /// Lines stack from a small OOC tab, the one piece always on screen, toward the middle of the screen, so new and
    /// recalled lines grow the same way and nothing under the pointer jumps. Hovering the tab or a showing line opens
    /// the panel: the channel chips, the recent history, then the key hints (F5 write in OOC, Tab switch channel), in
    /// that order wherever the tab sits. The tab can be dragged anywhere and double-clicked back home. The rest of the
    /// screen stays the world's.
    /// </summary>
    public sealed class OocColumnView
    {
        private const float TabWidth = 40f;
        private const float TabHeight = 56f;
        private const float DragThreshold = 4f;
        private const float EdgeGap = 8f;

        private static readonly (OocColumnFilter Channel, string Tag, string Suffix)[] FilterChips =
        {
            (OocColumnFilter.Ooc, "OOC", "ooc"),
            (OocColumnFilter.Looc, "LOOC", "looc"),
            (OocColumnFilter.Dead, "DEAD", "dead"),
            (OocColumnFilter.Admin, "ADMIN", "admin"),
        };

        // The bible card's icon per channel (white sprites, tinted by the line's --tone in OocColumn.uss).
        private static readonly Dictionary<string, string> ChannelIcons = new()
        {
            ["ooc"] = "chat", ["looc"] = "users", ["dead"] = "ghost", ["admin"] = "badge",
        };

        private readonly StyleSheet _styleSheet;
        private readonly Dictionary<long, VisualElement> _rows = new();
        private readonly List<long> _order = new();
        private readonly Dictionary<OocColumnFilter, Button> _chips = new();
        private VisualElement _root;
        private VisualElement _panel;
        private VisualElement _body;
        private VisualElement _lines;
        private VisualElement _options;
        private VisualElement _hint;
        private VisualElement _tab;
        private Label _empty;
        private Label _writeKey;
        private Label _writeLabel;
        private Button _alwaysShowChip;
        private bool _open;
        private bool _hovered;
        private Vector2 _tabPosition = PlayerDisplaySettings.DefaultOocColumnTabPosition;
        private bool _dragging;
        private bool _dragMoved;
        private Vector2 _dragStart;

        /// <summary>The pointer is over the tab, a line or the open panel, or is dragging the tab.</summary>
        public bool Hovered => _hovered || _dragging;

        /// <summary>Whether a line offers "Click to reply"; set by the controller, which knows who the player is.</summary>
        public Func<OocChatMessage, bool> CanReply { get; set; }

        /// <summary>The player dismissed a pinned line.</summary>
        public event Action<long> DismissRequested;

        /// <summary>The player clicked a line that offers a reply.</summary>
        public event Action<OocChatMessage> ReplyRequested;

        /// <summary>A channel chip was clicked: show that channel in the column, or hide it.</summary>
        public event Action<OocColumnFilter> FilterToggled;

        /// <summary>The "Always show" chip was clicked.</summary>
        public event Action AlwaysShowToggled;

        /// <summary>The tab was dropped somewhere new (or double-clicked home): its centre as a fraction of the screen.</summary>
        public event Action<Vector2> TabMoved;

        public OocColumnView(StyleSheet styleSheet) => _styleSheet = styleSheet;

        public void Attach(VisualElement layerRoot)
        {
            _root = new VisualElement { name = "ooc-column", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("ooc-column");
            if (_styleSheet != null) _root.styleSheets.Add(_styleSheet);
            _root.RegisterCallback<GeometryChangedEvent>(_ => Place());

            // The panel only covers what's drawn (the tab, plus lines when there are any), so it blocks no more of
            // the world than that.
            _panel = new VisualElement { name = "ooc-column-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("ooc-column__panel");
            _panel.RegisterCallback<PointerEnterEvent>(_ => _hovered = true);
            _panel.RegisterCallback<PointerLeaveEvent>(_ => _hovered = false);

            _body = new VisualElement { pickingMode = PickingMode.Ignore };
            _body.AddToClassList("ooc-column__body");

            // Top to bottom: the channel chips, the lines, the key hints. Always this order: the upper half of the
            // screen turns only the lines' own order (OocColumn.uss), so the newest stays next to the tab.
            _body.Add(BuildOptions());

            _lines = new VisualElement { name = "ooc-column-lines", pickingMode = PickingMode.Ignore };
            _lines.AddToClassList("ooc-column__lines");
            _body.Add(_lines);

            _empty = Text("No out-of-character chat yet.", "ooc-column__empty");
            _body.Add(_empty);

            _body.Add(BuildHint());
            _panel.Add(_body);
            _panel.Add(BuildTab());
            _root.Add(_panel);

            // Scaled as one surface (HudSettings OOC column), so the tab's saved place still maps to the same spot. The
            // tab moves up off the vitals and the other static HUD elements when they meet (HudLayout).
            HudFrame frame = HudFrame.Screen(layerRoot, HudElement.OocColumn, HudPush.Up);
            frame.Footprint = _tab;
            frame.Add(_root);
            _open = false;
            _options.style.display = DisplayStyle.None;
            _hint.style.display = DisplayStyle.None;
        }

        public void Detach()
        {
            _root?.RemoveFromHierarchy();
            _root = null;
            _panel = null;
            _body = null;
            _lines = null;
            _options = null;
            _hint = null;
            _tab = null;
            _empty = null;
            _writeKey = null;
            _writeLabel = null;
            _alwaysShowChip = null;
            _rows.Clear();
            _order.Clear();
            _chips.Clear();
            _hovered = false;
            _dragging = false;
        }

        public void SetShown(bool shown)
        {
            if (_root == null) return;
            _root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) _hovered = false;
        }

        /// <summary>Open: the panel shows its history frame, the channel filters above the lines and the key hints under them.</summary>
        public void SetOpen(bool open)
        {
            if (_panel == null || _open == open) return;
            _open = open;
            _panel.EnableInClassList("ooc-column__panel--open", open);
            _options.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _hint.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>
        /// The key that writes in OOC, as the hint row names it (the rebindable "OOC Chat" action's own display string:
        /// "F5" by default). Empty when the player has unbound it, which hides that half of the hint.
        /// </summary>
        public void SetWriteKey(string key)
        {
            if (_writeKey == null) return;
            key ??= string.Empty;
            if (_writeKey.text == key) return;
            _writeKey.text = key;
            DisplayStyle display = key.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _writeKey.style.display = display;
            _writeLabel.style.display = display;
        }

        /// <summary>The saved tab position (its centre, as a fraction of the screen); ignored mid-drag.</summary>
        public void SetTabPosition(Vector2 position)
        {
            if (_dragging || position == _tabPosition) return;
            _tabPosition = position;
            Place();
        }

        /// <summary>Marks each chip on (shown) or off (filtered out); the ADMIN chip only for admins.</summary>
        public void SetOptions(OocColumnFilter hidden, bool alwaysShow, bool admin)
        {
            if (_options == null) return;
            foreach (KeyValuePair<OocColumnFilter, Button> chip in _chips)
            {
                chip.Value.EnableInClassList("ooc-chip--off", (hidden & chip.Key) != 0);
                if (chip.Key == OocColumnFilter.Admin)
                    chip.Value.style.display = admin ? DisplayStyle.Flex : DisplayStyle.None;
            }

            _alwaysShowChip.EnableInClassList("ooc-chip--off", !alwaysShow);
        }

        /// <summary>Draws <paramref name="shown"/> in order; rows are rebuilt only when the set of lines changes.</summary>
        public void Render(IReadOnlyList<OocColumnModel.Shown> shown)
        {
            if (_lines == null) return;

            bool same = shown.Count == _order.Count;
            for (int i = 0; same && i < shown.Count; i++) same = RowKey(shown[i]) == _order[i];
            if (!same)
            {
                _lines.Clear();
                _order.Clear();
                Dictionary<long, VisualElement> kept = new();
                foreach (OocColumnModel.Shown line in shown)
                {
                    long key = RowKey(line);
                    if (!_rows.TryGetValue(key, out VisualElement row)) row = BuildRow(line.Message, line.Pinned);
                    kept[key] = row;
                    _lines.Add(row);
                    _order.Add(key);
                }

                _rows.Clear();
                foreach (KeyValuePair<long, VisualElement> pair in kept) _rows[pair.Key] = pair.Value;
            }

            for (int i = 0; i < shown.Count; i++) _rows[RowKey(shown[i])].style.opacity = shown[i].Opacity;
            _empty.style.display = _open && shown.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // A pinned line and the same message as history are drawn differently, so they're different rows.
        private static long RowKey(OocColumnModel.Shown line) => line.Pinned ? -line.Message.Id : line.Message.Id;

        /// <summary>
        /// Puts the panel against the tab. The lines open toward the middle of the screen: to the tab's left on the
        /// right half, to its right on the left half; upward from it on the lower half, downward on the upper half.
        /// </summary>
        private void Place()
        {
            if (_root == null) return;
            float width = _root.layout.width;
            float height = _root.layout.height;
            if (float.IsNaN(width) || float.IsNaN(height) || width <= 0f || height <= 0f) return;

            float x = Mathf.Clamp(_tabPosition.x * width, TabWidth / 2f, width - (TabWidth / 2f));
            float y = Mathf.Clamp(_tabPosition.y * height, TabHeight / 2f, height - (TabHeight / 2f));
            bool rightSide = x >= width / 2f;
            bool lowerHalf = y >= height / 2f;

            _root.EnableInClassList("ooc-column--left", !rightSide);
            // Against its side of the screen the tab is a pull-tab, open on the edge; anywhere else it's rounded all round.
            bool docked = rightSide ? x + (TabWidth / 2f) >= width - 1f : x - (TabWidth / 2f) <= 1f;
            _root.EnableInClassList("ooc-column--floating", !docked);
            _root.EnableInClassList("ooc-column--top", !lowerHalf);
            _panel.style.flexDirection = rightSide ? FlexDirection.Row : FlexDirection.RowReverse;
            _panel.style.alignItems = lowerHalf ? Align.FlexEnd : Align.FlexStart;

            if (rightSide)
            {
                _panel.style.right = width - (x + (TabWidth / 2f));
                _panel.style.left = StyleKeyword.Auto;
            }
            else
            {
                _panel.style.left = x - (TabWidth / 2f);
                _panel.style.right = StyleKeyword.Auto;
            }

            if (lowerHalf)
            {
                _panel.style.bottom = height - (y + (TabHeight / 2f));
                _panel.style.top = StyleKeyword.Auto;
                _body.style.maxHeight = Mathf.Max(TabHeight, y + (TabHeight / 2f) - EdgeGap);
            }
            else
            {
                _panel.style.top = y - (TabHeight / 2f);
                _panel.style.bottom = StyleKeyword.Auto;
                _body.style.maxHeight = Mathf.Max(TabHeight, height - (y - (TabHeight / 2f)) - EdgeGap);
            }
        }

        private VisualElement BuildTab()
        {
            _tab = new VisualElement { name = "ooc-column-tab", tooltip = "Out-of-character chat. Drag to move; double-click to put it back." };
            _tab.AddToClassList("ooc-column__tab");
            _tab.Add(Icon("chat"));
            _tab.Add(Text("OOC", "ooc-column__tab-label"));
            _tab.RegisterCallback<PointerDownEvent>(OnTabPointerDown);
            _tab.RegisterCallback<PointerMoveEvent>(OnTabPointerMove);
            _tab.RegisterCallback<PointerUpEvent>(OnTabPointerUp);
            _tab.RegisterCallback<PointerCaptureOutEvent>(_ => _dragging = false);
            return _tab;
        }

        private void OnTabPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;
            if (evt.clickCount >= 2)
            {
                _tabPosition = PlayerDisplaySettings.DefaultOocColumnTabPosition;
                Place();
                TabMoved?.Invoke(_tabPosition);
                evt.StopPropagation();
                return;
            }

            _dragging = true;
            _dragMoved = false;
            _dragStart = evt.position;
            _tab.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnTabPointerMove(PointerMoveEvent evt)
        {
            if (!_dragging || !_tab.HasPointerCapture(evt.pointerId)) return;
            if (!_dragMoved && Vector2.Distance(evt.position, _dragStart) < DragThreshold) return;
            _dragMoved = true;
            Vector2 local = _root.WorldToLocal(evt.position);
            _tabPosition = new Vector2(
                Mathf.Clamp01(local.x / Mathf.Max(1f, _root.layout.width)),
                Mathf.Clamp01(local.y / Mathf.Max(1f, _root.layout.height)));
            Place();
            evt.StopPropagation();
        }

        private void OnTabPointerUp(PointerUpEvent evt)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_tab.HasPointerCapture(evt.pointerId)) _tab.ReleasePointer(evt.pointerId);
            if (_dragMoved) TabMoved?.Invoke(_tabPosition);
            evt.StopPropagation();
        }

        private VisualElement BuildOptions()
        {
            _options = new VisualElement { name = "ooc-column-options" };
            _options.AddToClassList("ooc-column__options");
            foreach ((OocColumnFilter channel, string tag, string suffix) in FilterChips)
            {
                OocColumnFilter each = channel;
                Button chip = Chip(() => FilterToggled?.Invoke(each), ChannelIcons[suffix], tag, $"Show or hide {tag} in this column");
                chip.AddToClassList("ooc-chip--" + suffix);
                _chips[channel] = chip;
                _options.Add(chip);
            }

            _alwaysShowChip = Chip(() => AlwaysShowToggled?.Invoke(), "pause", "Always show", "Keep recent lines up instead of letting them fade");
            _alwaysShowChip.AddToClassList("ooc-chip--setting");
            _options.Add(_alwaysShowChip);
            return _options;
        }

        // The panel's last line: key caps and what they do. Tab is the compose box's channel switch (not rebindable);
        // the write key follows the "OOC Chat" action and stays hidden until SetWriteKey names it.
        private VisualElement BuildHint()
        {
            _hint = new VisualElement { name = "ooc-column-hint", pickingMode = PickingMode.Ignore };
            _hint.AddToClassList("ooc-column__hint");
            _writeKey = Text(string.Empty, "ooc-column__key");
            _writeLabel = Text("write in OOC", "ooc-column__hint-text");
            _writeKey.style.display = DisplayStyle.None;
            _writeLabel.style.display = DisplayStyle.None;
            _hint.Add(_writeKey);
            _hint.Add(_writeLabel);
            _hint.Add(Text("Tab", "ooc-column__key"));
            _hint.Add(Text("switch channel", "ooc-column__hint-text"));
            return _hint;
        }

        private VisualElement BuildRow(OocChatMessage message, bool pinned)
        {
            VisualElement row = new() { pickingMode = PickingMode.Ignore };
            row.AddToClassList("ooc-line");
            row.AddToClassList(message.IsSystem ? "ooc-line--system" : "ooc-line--" + OocChatFormat.ClassSuffix(message.Channel));
            row.EnableInClassList("ooc-line--persistent", pinned);
            // Dismissed, an admin's message to you stays marked as yours in the history.
            row.EnableInClassList("ooc-line--direct", !pinned && message.Persistent);

            string tag = message.IsSystem ? "SERVER" : OocChatFormat.Tag(message);
            row.Add(Group("ooc-line__tag", Icon(IconFor(message, tag)), Text(tag, "ooc-line__tag-label")));
            VisualElement content = new() { pickingMode = PickingMode.Ignore };
            content.AddToClassList("ooc-line__content");
            string name = OocChatFormat.SenderName(message);
            if (name.Length > 0) content.Add(Text(name, "ooc-line__name"));
            content.Add(Text(message.Text, "ooc-line__text"));

            if (CanReply != null && CanReply(message))
            {
                content.Add(Group("ooc-line__reply", Icon("send"), Text("Click to reply", "ooc-line__reply-label")));
                row.pickingMode = PickingMode.Position;
                row.AddToClassList("ooc-line--replyable");
                // Clickable, as a Button uses: it holds the pointer from press to release, so the click lands even
                // if the panel redraws in between. The dismiss button's own Clickable takes its clicks first.
                row.AddManipulator(new Clickable(() => ReplyRequested?.Invoke(message)));
            }

            row.Add(content);

            if (pinned)
            {
                long id = message.Id;
                Button dismiss = new(() => DismissRequested?.Invoke(id)) { tooltip = "Dismiss" };
                dismiss.AddToClassList("ooc-line__dismiss");
                dismiss.Add(Icon("x"));
                row.Add(dismiss);
            }

            return row;
        }

        private static Label Text(string text, string className)
        {
            // Player-supplied text: never interpret rich-text tags.
            Label label = new(text) { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }

        private static string IconFor(OocChatMessage message, string tag) =>
            message.IsSystem ? "info"
            : message.Channel == OocChannel.Help ? (tag == "PM" ? "send" : "megaphone")
            : ChannelIcons.TryGetValue(OocChatFormat.ClassSuffix(message.Channel), out string icon) ? icon : "chat";

        private static VisualElement Icon(string name)
        {
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("ooc-icon");
            icon.AddToClassList("ooc-icon--" + name);
            return icon;
        }

        private static VisualElement Group(string className, params VisualElement[] children)
        {
            VisualElement group = new() { pickingMode = PickingMode.Ignore };
            group.AddToClassList(className);
            foreach (VisualElement child in children) group.Add(child);
            return group;
        }

        // A chip holds its icon and label as children: a Button's own text would draw over them.
        private static Button Chip(Action clicked, string icon, string label, string tooltip)
        {
            Button chip = new(clicked) { tooltip = tooltip };
            chip.AddToClassList("ooc-chip");
            chip.Add(Icon(icon));
            chip.Add(Text(label, "ooc-chip__label"));
            return chip;
        }
    }
}
