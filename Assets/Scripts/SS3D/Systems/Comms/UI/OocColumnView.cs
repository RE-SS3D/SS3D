using System;
using System.Collections.Generic;
using SS3D.Systems.Inputs;
using SS3D.Systems.Settings;
using SS3D.UI.Shell.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The chat column on the HUD layer (comms.md §7): draws what <see cref="OocColumnModel"/> collects, the
    /// out-of-character channels and, recalled, what the player heard and saw done.
    /// Lines stack from a small CHAT tab, the one piece always on screen, toward the middle of the screen: above the tab
    /// on the lower half, below it on the upper half, against the tab's outer side. New and recalled lines grow the same
    /// way, so nothing under the pointer jumps. Hovering the tab or a showing line opens the panel: a frame a little
    /// apart from the tab, flush with the screen's edge where the tab is docked, with the write key and the channel
    /// chips on its top line and a field to write in at its foot (its channel picked from a menu, or Tab). The tab drags
    /// anywhere (it snaps to a side edge it comes near) and double-clicks back home; the open panel's far edge drags to
    /// resize it and double-clicks back to its full height. The rest of the screen stays the world's.
    /// </summary>
    public sealed class OocColumnView
    {
        private const float TabWidth = 40f;
        private const float TabHeight = 56f;
        private const float DragThreshold = 4f;
        private const float EdgeGap = 8f;
        private const float EdgeSnap = 24f;
        private const float MinBodyHeight = 120f;
        private const float Line = 2f;
        private const float BodyRadius = 8f;
        private const float TabRadius = 6f;
        private const float TabGap = 6f;

        // The open panel's width (OocColumn.uss), for what above it it must stay under.
        private const float PanelWidth = 472f;

        // What the body's padding takes from the lines, and the chips and the field with their gaps when open (OocColumn.uss).
        private const float BodyPadding = 16f;
        private const float OpenExtras = 61f;

        private static readonly (OocColumnFilter Channel, string Tag, string Suffix)[] FilterChips =
        {
            (OocColumnFilter.Ooc, "OOC", "ooc"),
            (OocColumnFilter.Looc, "LOOC", "looc"),
            (OocColumnFilter.Dead, "DEAD", "dead"),
            (OocColumnFilter.Admin, "ADMIN", "admin"),
            (OocColumnFilter.Local, "LOCAL", "local"),
            (OocColumnFilter.Radio, "RADIO", "radio"),
            (OocColumnFilter.Action, "ACTION", "action"),
        };

        // The bible card's icon per channel (white sprites, tinted by the line's --tone in OocColumn.uss).
        private static readonly Dictionary<string, string> ChannelIcons = new()
        {
            ["ooc"] = "chat", ["looc"] = "users", ["dead"] = "ghost", ["admin"] = "badge", ["action"] = "hand",
            ["local"] = "speech", ["radio"] = "radio",
        };

        private readonly StyleSheet _styleSheet;
        private readonly Dictionary<long, VisualElement> _rows = new();
        private readonly List<long> _order = new();
        private readonly Dictionary<OocColumnFilter, Button> _chips = new();
        private VisualElement _root;
        private VisualElement _panel;
        private VisualElement _body;
        private VisualElement _lines;
        private VisualElement _top;
        private VisualElement _grip;
        private VisualElement _tab;
        private VisualElement _compose;
        private Button _channelButton;
        private VisualElement _channelIcon;
        private Label _channelLabel;
        private VisualElement _channelMenu;
        private TextField _field;
        private readonly List<OocChannel> _channels = new();
        private readonly InputTextEntryScope _textEntry = new();
        private OocChannel _channel = OocChannel.Ooc;
        private bool _channelsGhost;
        private bool _channelsAdmin;
        private bool _channelsSet;
        private bool _composing;
        private Label _empty;
        private bool _open;
        private bool _hovered;
        private Vector2 _tabPosition = PlayerDisplaySettings.DefaultOocColumnTabPosition;
        private float _heightFraction;
        private bool _lowerHalf = true;
        private bool _dragging;
        private bool _dragMoved;
        private Vector2 _dragStart;
        private bool _resizing;
        private float _resizeStartY;
        private float _resizeStartHeight;
        private float _shownHeight;
        private HudFrame _frame;

        // How far the frame's move (off the vitals, say) takes the tab down, in the column's own pixels; up is negative.
        private float _moveY;

        /// <summary>
        /// The pointer is over the tab, a line or the open panel, or is dragging the tab or the panel's edge, or the player
        /// is writing in the panel's field or picking its channel.
        /// </summary>
        public bool Hovered => _hovered || _dragging || _resizing || _composing || IsMenuOpen;

        private bool IsMenuOpen => _channelMenu != null && _channelMenu.style.display == DisplayStyle.Flex;

        /// <summary>The height the lines have at the panel's present size, in the column's own pixels.</summary>
        public float LinesRoom => Mathf.Max(0f, _shownHeight - BodyPadding - (_open ? OpenExtras : 0f));

        /// <summary>Whether a line offers "Click to reply"; set by the controller, which knows who the player is.</summary>
        public Func<OocChatMessage, bool> CanReply { get; set; }

        /// <summary>The player dismissed a pinned line.</summary>
        public event Action<long> DismissRequested;

        /// <summary>The player clicked a line that offers a reply.</summary>
        public event Action<OocChatMessage> ReplyRequested;

        /// <summary>A channel chip was clicked: show that channel in the column, or hide it.</summary>
        public event Action<OocColumnFilter> FilterToggled;

        /// <summary>The tab was dropped somewhere new (or double-clicked home): its centre as a fraction of the screen.</summary>
        public event Action<Vector2> TabMoved;

        /// <summary>The panel's far edge was dropped (or double-clicked back): its height as a fraction of the screen, 0 for full.</summary>
        public event Action<float> HeightChanged;

        /// <summary>The player sent a line from the panel's field: the channel picked there and the text, trimmed.</summary>
        public event Action<OocChannel, string> Submitted;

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

            // Top to bottom: the write key and channel chips, then the lines. Always this order: the upper half of the
            // screen turns only the lines' own order (OocColumn.uss), so the newest stays next to the tab.
            _body.Add(BuildTop());

            _lines = new VisualElement { name = "ooc-column-lines", pickingMode = PickingMode.Ignore };
            _lines.AddToClassList("ooc-column__lines");
            _body.Add(_lines);

            _empty = Text("Nothing here yet.", "ooc-column__empty");
            _body.Add(_empty);
            _body.Add(BuildCompose());
            _body.Add(BuildGrip());

            _panel.Add(_body);
            _panel.Add(BuildTab());
            _root.Add(_panel);

            // Scaled as one surface (HudSettings OOC column), so the tab's saved place still maps to the same spot. The
            // tab moves up off the vitals and the other static HUD elements when they meet (HudLayout).
            _frame = HudFrame.Screen(layerRoot, HudElement.OocColumn, HudPush.Up);
            _frame.Footprint = _tab;
            _frame.Moved += OnFrameMoved;
            HudLayout.Changed += Place;
            _frame.Add(_root);
            _open = false;
            _top.style.display = DisplayStyle.None;
            _compose.style.display = DisplayStyle.None;
        }

        public void Detach()
        {
            if (_frame != null) _frame.Moved -= OnFrameMoved;
            HudLayout.Changed -= Place;
            _frame = null;
            _moveY = 0f;
            _textEntry.Exit();
            _composing = false;
            _root?.RemoveFromHierarchy();
            _root = null;
            _panel = null;
            _body = null;
            _lines = null;
            _top = null;
            _grip = null;
            _tab = null;
            _compose = null;
            _channelButton = null;
            _channelIcon = null;
            _channelLabel = null;
            _channelMenu = null;
            _field = null;
            _channelsSet = false;
            _empty = null;
            _rows.Clear();
            _order.Clear();
            _chips.Clear();
            _hovered = false;
            _dragging = false;
            _resizing = false;
        }

        public void SetShown(bool shown)
        {
            if (_root == null) return;
            _root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (shown) return;
            _hovered = false;
            // Hidden under the Escape menu or on death: the field lets the keyboard go.
            CloseMenu();
            _field?.Blur();
            _textEntry.Exit();
            _composing = false;
        }

        /// <summary>Open: the panel shows its history frame joined to the tab, the channel filters on top.</summary>
        public void SetOpen(bool open)
        {
            if (_panel == null || _open == open) return;
            _open = open;
            _panel.EnableInClassList("ooc-column__panel--open", open);
            _top.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _compose.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (!open) CloseMenu();
            Place();
        }

        /// <summary>The saved tab position (its centre, as a fraction of the screen); ignored mid-drag.</summary>
        public void SetTabPosition(Vector2 position)
        {
            if (_dragging || position == _tabPosition) return;
            _tabPosition = position;
            Place();
        }

        /// <summary>The saved panel height (a fraction of the screen, 0 for all the room there is); ignored mid-drag.</summary>
        public void SetHeight(float fraction)
        {
            if (_resizing || Mathf.Approximately(fraction, _heightFraction)) return;
            _heightFraction = fraction;
            Place();
        }

        /// <summary>
        /// Which channels the field can write in (<see cref="ComposeTargets.OocTargets"/>): a ghost's dead chat, LOOC for
        /// the living, AHELP or, for an admin, ADMIN. Rebuilt only when that changes; a channel no longer there falls back
        /// to the first.
        /// </summary>
        public void SetComposeChannels(bool ghost, bool admin)
        {
            if (_channelMenu == null || (_channelsSet && ghost == _channelsGhost && admin == _channelsAdmin)) return;
            _channelsSet = true;
            _channelsGhost = ghost;
            _channelsAdmin = admin;
            ComposeTargets.OocTargets(ghost, admin, _channels);
            _channelMenu.Clear();
            foreach (OocChannel channel in _channels)
            {
                OocChannel each = channel;
                string tag = OocChatFormat.Tag(channel);
                Button option = new(() => PickChannel(each)) { tooltip = Placeholder(channel), userData = channel };
                option.AddToClassList("ooc-compose__option");
                option.AddToClassList("ooc-chip--" + OocChatFormat.ClassSuffix(channel));
                option.Add(Icon(ChannelIcon(channel)));
                option.Add(Text(tag, "ooc-chip__label"));
                _channelMenu.Add(option);
            }

            ShowChannel(_channels.Contains(_channel) ? _channel : _channels[0]);
        }

        /// <summary>Marks each chip on (shown) or off (filtered out); the ADMIN chip only for admins.</summary>
        public void SetOptions(OocColumnFilter hidden, bool admin)
        {
            if (_top == null) return;
            foreach (KeyValuePair<OocColumnFilter, Button> chip in _chips)
            {
                chip.Value.EnableInClassList("ooc-chip--off", (hidden & chip.Key) != 0);
                if (chip.Key == OocColumnFilter.Admin)
                    chip.Value.style.display = admin ? DisplayStyle.Flex : DisplayStyle.None;
            }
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
            // Closed with nothing to show, the body goes, so its padding blocks no world clicks over the tab.
            _body.style.display = _open || shown.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            _empty.style.display = _open && shown.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // A pinned line and the same message as history are drawn differently, so they're different rows.
        private static long RowKey(OocColumnModel.Shown line) => line.Pinned ? -line.Message.Id : line.Message.Id;

        // From the panel's bottom (column pixels) up to the lowest HUD element over its span, the alerts say.
        private float RoomUnderHud(float left, float bottom)
        {
            if (_root?.panel == null) return float.PositiveInfinity;
            Vector2 leftBottom = _root.LocalToWorld(new Vector2(left, bottom));
            Vector2 right = _root.LocalToWorld(new Vector2(left + PanelWidth, bottom));
            float limit = HudLayout.TopLimit(_frame, leftBottom.x, right.x, leftBottom.y);
            if (float.IsNegativeInfinity(limit)) return float.PositiveInfinity;
            return bottom - _root.WorldToLocal(new Vector2(leftBottom.x, limit)).y;
        }

        // The frame moved the tab (off the vitals, say): the open panel fits the room from where it's drawn now.
        private void OnFrameMoved(Vector2 move)
        {
            float scale = _frame != null ? _frame.resolvedStyle.scale.value.y : 1f;
            float moveY = move.y / (scale > 0.0001f && !float.IsNaN(scale) ? scale : 1f);
            if (Mathf.Approximately(moveY, _moveY)) return;
            _moveY = moveY;
            Place();
        }

        /// <summary>
        /// Puts the tab at its place and the lines against it, toward the middle of the screen: above it on the lower
        /// half, below it on the upper half, lined up with its outer side (the screen's edge when docked). The open
        /// panel takes the saved height, or all the room up to the screen's edge from where the tab is drawn: on a short
        /// screen the tab moves up off the vitals (<see cref="HudLayout"/>), and the panel shrinks to stay on screen.
        /// Growing up, it also stops under the HUD above it, the alert chips in the top right (owner, 2026-12-16).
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
            _lowerHalf = y >= height / 2f;

            _root.EnableInClassList("ooc-column--left", !rightSide);
            // Against its side of the screen the tab is a pull-tab, open on the edge; anywhere else it's framed all round.
            bool docked = rightSide ? x + (TabWidth / 2f) >= width - 1f : x - (TabWidth / 2f) <= 1f;
            _root.EnableInClassList("ooc-column--floating", !docked);
            _root.EnableInClassList("ooc-column--top", !_lowerHalf);
            _panel.style.flexDirection = _lowerHalf ? FlexDirection.Column : FlexDirection.ColumnReverse;
            _panel.style.alignItems = rightSide ? Align.FlexEnd : Align.FlexStart;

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

            float room;
            float drawnY = y + _moveY;
            if (_lowerHalf)
            {
                _panel.style.bottom = height - (y + (TabHeight / 2f));
                _panel.style.top = StyleKeyword.Auto;
                room = drawnY - (TabHeight / 2f) - TabGap - EdgeGap;
                float panelLeft = rightSide ? x + (TabWidth / 2f) - PanelWidth : x - (TabWidth / 2f);
                room = Mathf.Min(room, RoomUnderHud(panelLeft, y - (TabHeight / 2f) - TabGap));
            }
            else
            {
                _panel.style.top = y - (TabHeight / 2f);
                _panel.style.bottom = StyleKeyword.Auto;
                room = height - (drawnY + (TabHeight / 2f)) - TabGap - EdgeGap;
            }

            room = Mathf.Max(MinBodyHeight, room);
            float chosen = _heightFraction > 0f ? Mathf.Clamp(_heightFraction * height, MinBodyHeight, room) : room;
            _shownHeight = chosen;
            _body.style.maxHeight = chosen;
            _body.style.height = _open && _heightFraction > 0f ? chosen : StyleKeyword.Auto;
            ApplyEdges(rightSide, _lowerHalf, docked);
        }

        /// <summary>
        /// The frame's and the tab's lines and corners, which follow where the tab is. Docked, neither has a line or round
        /// corners on the screen's edge, so the panel sits flush with it as the tab does; a small gap keeps the panel off
        /// the tab (owner, 2026-12-16: the tab stays its own button).
        /// </summary>
        private void ApplyEdges(bool rightSide, bool lowerHalf, bool docked)
        {
            float outer = docked ? 0f : Line;

            IStyle body = _body.style;
            body.borderLeftWidth = rightSide ? Line : outer;
            body.borderRightWidth = rightSide ? outer : Line;
            body.marginBottom = lowerHalf ? TabGap : 0f;
            body.marginTop = lowerHalf ? 0f : TabGap;
            float bodyOuter = docked ? 0f : BodyRadius;
            SetCorners(body, rightSide, lowerHalf, bodyOuter, bodyOuter, BodyRadius, BodyRadius);

            IStyle tab = _tab.style;
            tab.borderLeftWidth = rightSide ? Line : outer;
            tab.borderRightWidth = rightSide ? outer : Line;
            float tabOuter = docked ? 0f : TabRadius;
            SetCorners(tab, rightSide, lowerHalf, tabOuter, tabOuter, TabRadius, TabRadius);
        }

        /// <summary>
        /// Sets four corner radii by role: on the outer side the corner on the near side and the far one, then the inner
        /// side's two. Near is the bottom when <paramref name="nearIsBottom"/>, else the top.
        /// </summary>
        private static void SetCorners(IStyle style, bool rightSide, bool nearIsBottom, float outerNear, float outerFar, float innerNear, float innerFar)
        {
            float topOuter = nearIsBottom ? outerFar : outerNear;
            float bottomOuter = nearIsBottom ? outerNear : outerFar;
            float topInner = nearIsBottom ? innerFar : innerNear;
            float bottomInner = nearIsBottom ? innerNear : innerFar;
            style.borderTopRightRadius = rightSide ? topOuter : topInner;
            style.borderBottomRightRadius = rightSide ? bottomOuter : bottomInner;
            style.borderTopLeftRadius = rightSide ? topInner : topOuter;
            style.borderBottomLeftRadius = rightSide ? bottomInner : bottomOuter;
        }

        private VisualElement BuildTab()
        {
            _tab = new VisualElement { name = "ooc-column-tab", tooltip = "Chat, and what happened around you. Drag to move; double-click to put it back." };
            _tab.AddToClassList("ooc-column__tab");
            _tab.Add(Icon("chat"));
            _tab.Add(Text("CHAT", "ooc-column__tab-label"));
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
            float width = Mathf.Max(1f, _root.layout.width);
            float x = Mathf.Clamp01(local.x / width);
            // Near a side edge it docks there, as a pull tab.
            if (local.x - (TabWidth / 2f) <= EdgeSnap) x = 0f;
            else if (local.x + (TabWidth / 2f) >= width - EdgeSnap) x = 1f;
            _tabPosition = new Vector2(x, Mathf.Clamp01(local.y / Mathf.Max(1f, _root.layout.height)));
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

        // The open panel's far edge (its top on the lower half): drag to make the panel shorter or taller.
        private VisualElement BuildGrip()
        {
            _grip = new VisualElement { name = "ooc-column-grip", tooltip = "Drag to resize; double-click for full height" };
            _grip.AddToClassList("ooc-column__grip");
            VisualElement bar = new() { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("ooc-column__grip-bar");
            _grip.Add(bar);
            _grip.RegisterCallback<PointerDownEvent>(OnGripPointerDown);
            _grip.RegisterCallback<PointerMoveEvent>(OnGripPointerMove);
            _grip.RegisterCallback<PointerUpEvent>(OnGripPointerUp);
            _grip.RegisterCallback<PointerCaptureOutEvent>(_ => _resizing = false);
            return _grip;
        }

        private void OnGripPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0) return;
            evt.StopPropagation();
            if (evt.clickCount >= 2)
            {
                _heightFraction = 0f;
                Place();
                HeightChanged?.Invoke(0f);
                return;
            }

            _resizing = true;
            _resizeStartY = _root.WorldToLocal(evt.position).y;
            _resizeStartHeight = _body.layout.height;
            _grip.CapturePointer(evt.pointerId);
        }

        private void OnGripPointerMove(PointerMoveEvent evt)
        {
            if (!_resizing || !_grip.HasPointerCapture(evt.pointerId)) return;
            float y = _root.WorldToLocal(evt.position).y;
            float grown = _lowerHalf ? _resizeStartY - y : y - _resizeStartY;
            _heightFraction = Mathf.Max(MinBodyHeight, _resizeStartHeight + grown) / Mathf.Max(1f, _root.layout.height);
            Place();
            evt.StopPropagation();
        }

        private void OnGripPointerUp(PointerUpEvent evt)
        {
            if (!_resizing) return;
            _resizing = false;
            if (_grip.HasPointerCapture(evt.pointerId)) _grip.ReleasePointer(evt.pointerId);
            // Saved as what it shows: a drag past the room there is keeps the room, not the overshoot.
            _heightFraction = _shownHeight / Mathf.Max(1f, _root.layout.height);
            HeightChanged?.Invoke(_heightFraction);
            evt.StopPropagation();
        }

        // The open panel's top line: the channel chips, on the outer side.
        private VisualElement BuildTop()
        {
            _top = new VisualElement { name = "ooc-column-top" };
            _top.AddToClassList("ooc-column__top");

            VisualElement chips = new() { name = "ooc-column-options" };
            chips.AddToClassList("ooc-column__options");
            foreach ((OocColumnFilter channel, string tag, string suffix) in FilterChips)
            {
                OocColumnFilter each = channel;
                Button chip = Chip(() => FilterToggled?.Invoke(each), ChannelIcons[suffix], tag, $"Show or hide {tag} in this column");
                chip.AddToClassList("ooc-chip--" + suffix);
                _chips[channel] = chip;
                chips.Add(chip);
            }

            _top.Add(chips);
            return _top;
        }

        // The open panel's foot: the channel (a menu of the ones this player can write in) and the field. Enter sends and
        // lets go of the keyboard, Escape lets go and keeps the draft, Tab steps the channel as the compose box's does.
        private VisualElement BuildCompose()
        {
            _compose = new VisualElement { name = "ooc-compose" };
            _compose.AddToClassList("ooc-compose");

            _channelButton = new Button(ToggleMenu) { tooltip = "Pick the channel (Tab)" };
            _channelButton.AddToClassList("ooc-compose__channel");
            _channelIcon = Icon("chat");
            _channelLabel = Text("OOC", "ooc-chip__label");
            VisualElement caret = Icon("caret");
            caret.AddToClassList("ooc-compose__caret");
            _channelButton.Add(_channelIcon);
            _channelButton.Add(_channelLabel);
            _channelButton.Add(caret);
            _compose.Add(_channelButton);

            _field = new TextField { maxLength = OocChatRules.MaxLength, value = string.Empty };
            _field.AddToClassList("ooc-compose__field");
            _field.RegisterCallback<FocusInEvent>(_ =>
            {
                _composing = true;
                CloseMenu();
                // The editor's HUD preview has no input system to hold.
                if (UnityEngine.Application.isPlaying) _textEntry.Enter();
            });
            _field.RegisterCallback<FocusOutEvent>(_ =>
            {
                _composing = false;
                _textEntry.Exit();
            });
            _field.RegisterCallback<KeyDownEvent>(OnFieldKeyDown, TrickleDown.TrickleDown);
            _field.RegisterCallback<NavigationMoveEvent>(OnFieldNavigationMove, TrickleDown.TrickleDown);
            _compose.Add(_field);

            _channelMenu = new VisualElement { name = "ooc-compose-menu" };
            _channelMenu.AddToClassList("ooc-compose__menu");
            _channelMenu.style.display = DisplayStyle.None;
            _compose.Add(_channelMenu);
            SetComposeChannels(false, false);
            return _compose;
        }

        private void OnFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.Tab || evt.character == '\t')
            {
                ComposeKeys.Suppress(evt);
                StepChannel(evt.shiftKey ? -1 : 1);
                return;
            }

            if (evt.keyCode is KeyCode.Return or KeyCode.KeypadEnter || evt.character is '\n' or '\r')
            {
                ComposeKeys.Suppress(evt);
                string text = (_field.value ?? string.Empty).Trim();
                if (text.Length > 0) Submitted?.Invoke(_channel, text);
                _field.value = string.Empty;
                _field.Blur();
                return;
            }

            if (evt.keyCode == KeyCode.Escape)
            {
                ComposeKeys.Suppress(evt);
                _field.Blur();
            }
        }

        // UI Toolkit sends Tab and Shift+Tab as focus moves, not always as a key.
        private void OnFieldNavigationMove(NavigationMoveEvent evt)
        {
            if (evt.direction is not (NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous)) return;
            ComposeKeys.Suppress(evt);
            StepChannel(evt.direction == NavigationMoveEvent.Direction.Next ? 1 : -1);
        }

        private void StepChannel(int delta)
        {
            if (_channels.Count == 0) return;
            int index = Mathf.Max(0, _channels.IndexOf(_channel));
            ShowChannel(_channels[((index + delta) % _channels.Count + _channels.Count) % _channels.Count]);
        }

        private void ToggleMenu()
        {
            if (IsMenuOpen)
            {
                CloseMenu();
                return;
            }

            foreach (VisualElement option in _channelMenu.Children())
                option.EnableInClassList("ooc-compose__option--current", option.userData is OocChannel each && each == _channel);
            _channelMenu.style.display = DisplayStyle.Flex;
        }

        private void CloseMenu()
        {
            if (_channelMenu != null) _channelMenu.style.display = DisplayStyle.None;
        }

        private void PickChannel(OocChannel channel)
        {
            ShowChannel(channel);
            CloseMenu();
            _field.Focus();
        }

        // The channel button wears the channel's tag and wash; the field says where a line goes before it's sent.
        private void ShowChannel(OocChannel channel)
        {
            _channel = channel;
            foreach (OocChannel each in _channels)
                _channelButton.EnableInClassList("ooc-chip--" + OocChatFormat.ClassSuffix(each), each == channel);
            _channelIcon.ClearClassList();
            _channelIcon.AddToClassList("ooc-icon");
            _channelIcon.AddToClassList("ooc-icon--" + ChannelIcon(channel));
            _channelLabel.text = OocChatFormat.Tag(channel);
            _field.textEdition.placeholder = Placeholder(channel);
        }

        private static string Placeholder(OocChannel channel) => channel switch
        {
            OocChannel.Looc => "Write in LOOC, to the people near you",
            OocChannel.Dead => "Write in dead chat",
            OocChannel.Admin => "Write in admin chat",
            OocChannel.Help => "Ask the admins for help",
            _ => "Write in OOC",
        };

        private static string ChannelIcon(OocChannel channel) => channel == OocChannel.Help
            ? "megaphone"
            : ChannelIcons.TryGetValue(OocChatFormat.ClassSuffix(channel), out string icon) ? icon : "chat";

        private VisualElement BuildRow(OocChatMessage message, bool pinned)
        {
            VisualElement row = new() { pickingMode = PickingMode.Ignore };
            row.AddToClassList("ooc-line");
            row.AddToClassList(message.IsSystem ? "ooc-line--system" : "ooc-line--" + OocChatFormat.ClassSuffix(message.Channel));
            row.EnableInClassList("ooc-line--persistent", pinned);
            // Dismissed, an admin's message to you stays marked as yours in the history.
            row.EnableInClassList("ooc-line--direct", !pinned && message.Persistent);

            // What someone did names them in its words: its icon and one line, so a busy room leaves space for the talk.
            if (message.Channel == OocChannel.Action)
            {
                row.Add(Icon(ChannelIcons["action"]));
                row.Add(Text(message.Text, "ooc-line__text"));
                return row;
            }

            // The channel and who said it on one line, the words under them.
            VisualElement content = new() { pickingMode = PickingMode.Ignore };
            content.AddToClassList("ooc-line__content");
            string tag = message.IsSystem ? "SERVER" : OocChatFormat.Tag(message);
            VisualElement icon = Icon(IconFor(message, tag));
            Label tagLabel = Text(tag, "ooc-line__tag-label");
            if (message.Channel == OocChannel.Radio)
            {
                CommsFeedView.TintLine(row, icon, message.RadioColour);
                CommsFeedView.TintText(tagLabel, CommsFeedView.AsText(message.RadioColour));
            }

            VisualElement header = Group("ooc-line__header", Group("ooc-line__tag", icon, tagLabel));
            string name = OocChatFormat.SenderName(message);
            if (name.Length > 0) header.Add(Text(name, "ooc-line__name"));
            content.Add(header);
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
