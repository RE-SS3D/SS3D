using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Abilities
{
    /// <summary>
    /// The ghost jump picker (<c>observer.md</c> §3; UI bible <c>ghost-jump</c>): a non-modal list under the bar, grouped
    /// as the server sent it, with a search over name and job. The search takes keys only once clicked (no autofocus);
    /// while it has focus, gameplay input is off. Escape leaves the field first. Also draws the one-line result after a
    /// pick, where the picker was.
    /// </summary>
    public sealed class GhostJumpPickerView
    {
        private const float LineSeconds = 2f;
        public const string JumpTitle = "Jump to a player";
        public const string FollowTitle = "Follow a player";

        private readonly VisualElement _host;
        private readonly InputTextEntryScope _textEntry = new();
        private VisualElement _panel;
        private VisualElement _list;
        private TextField _field;
        private Label _placeholder;
        private VisualElement _search;
        private VisualElement _line;
        private Label _title;
        private string _titleText = JumpTitle;
        private float _lineUntil;
        private IReadOnlyList<GhostRosterEntry> _roster = Array.Empty<GhostRosterEntry>();

        public GhostJumpPickerView(VisualElement host) => _host = host;

        /// <summary>A row was clicked: jump to this object.</summary>
        public event Action<int> Picked;

        /// <summary>The close button was clicked, or Escape pressed outside the field.</summary>
        public event Action CloseRequested;

        public bool IsShown => _panel != null && _panel.parent != null;

        /// <summary>The search field has focus (typing goes there, not to the ghost).</summary>
        public bool SearchFocused { get; private set; }

        /// <summary>The frame Escape last left the search field; that press must not also close the picker.</summary>
        public int EscapeBlurFrame { get; private set; } = -1;

        /// <summary>The rows on screen after the search, for automation.</summary>
        public int VisibleRowCount { get; private set; }

        /// <summary>
        /// The picker's heading: it lists the same players for a jump and for a follow (/tg/'s orbit menu), and says which a
        /// pick does.
        /// </summary>
        public void SetTitle(string title)
        {
            _titleText = string.IsNullOrEmpty(title) ? JumpTitle : title;
            if (_title != null)
                _title.text = _titleText;
        }

        /// <summary>Opens the picker with <paramref name="roster"/> (the server's order), or refreshes it.</summary>
        public void Show(IReadOnlyList<GhostRosterEntry> roster)
        {
            _roster = roster ?? Array.Empty<GhostRosterEntry>();
            EnsurePanel();
            HideLine();
            if (_panel.parent == null)
                _host.Add(_panel);
            RebuildList();
        }

        public void Hide()
        {
            Blur();
            _panel?.RemoveFromHierarchy();
            if (_field != null)
                _field.SetValueWithoutNotify(string.Empty);
            UpdatePlaceholder();
        }

        /// <summary>Leaves the search field; true when it had focus.</summary>
        public bool Blur()
        {
            if (!SearchFocused)
                return false;

            _field?.Blur();
            SetFocused(false);
            return true;
        }

        /// <summary>Automation: types into the search field as the player would.</summary>
        public void SetSearch(string text)
        {
            EnsurePanel();
            _field.value = text ?? string.Empty;
        }

        /// <summary>Shows the result of a pick for a moment, in the picker's place.</summary>
        public void ShowLine(string text, bool ok)
        {
            Hide();
            HideLine();
            _line = new VisualElement { name = "ghost-jump-line", pickingMode = PickingMode.Ignore };
            _line.AddToClassList("ghost-jump-line");
            _line.EnableInClassList("ghost-jump-line--warn", !ok);
            VisualElement icon = Icon("ghost-jump-line__icon", ok ? "icon-teleport" : "icon-warn");
            _line.Add(icon);
            _line.Add(new Label(text) { name = "ghost-jump-line-text", pickingMode = PickingMode.Ignore });
            _host.Add(_line);
            _lineUntil = Time.unscaledTime + LineSeconds;
        }

        /// <summary>The line currently shown, or null; for automation.</summary>
        public string LineText => _line?.Q<Label>("ghost-jump-line-text")?.text;

        /// <summary>Call every frame: takes the result line away after a moment.</summary>
        public void Tick()
        {
            if (_line != null && Time.unscaledTime >= _lineUntil)
                HideLine();
        }

        public void Dispose()
        {
            Hide();
            HideLine();
            _textEntry.Exit();
        }

        private void HideLine()
        {
            _line?.RemoveFromHierarchy();
            _line = null;
        }

        private void SetFocused(bool focused)
        {
            SearchFocused = focused;
            _search?.EnableInClassList("ghost-jump__search--focus", focused);
            if (focused) _textEntry.Enter();
            else _textEntry.Exit();
        }

        private void EnsurePanel()
        {
            if (_panel != null)
                return;

            _panel = new VisualElement { name = "ghost-jump", pickingMode = PickingMode.Position };
            _panel.AddToClassList("ghost-jump");

            VisualElement head = Row("ghost-jump__head");
            head.Add(Icon("ghost-jump__icon", null));
            VisualElement titles = new() { pickingMode = PickingMode.Ignore };
            titles.AddToClassList("ghost-jump__titles");
            _title = Text(_titleText, "ghost-jump__title");
            titles.Add(_title);
            titles.Add(Text("You keep flying while this is open", "ghost-jump__sub"));
            head.Add(titles);
            Button close = new(() => CloseRequested?.Invoke()) { name = "ghost-jump-close", text = string.Empty };
            close.AddToClassList("ghost-jump__close");
            close.Add(Icon("ghost-jump__close-icon", null));
            head.Add(close);
            _panel.Add(head);

            _search = Row("ghost-jump__search");
            _search.pickingMode = PickingMode.Position;
            _search.Add(Icon("ghost-jump__search-icon", null));
            _field = new TextField { name = "ghost-jump-search" };
            _field.AddToClassList("ghost-jump__field");
            _field.RegisterCallback<FocusInEvent>(_ => SetFocused(true));
            _field.RegisterCallback<FocusOutEvent>(_ => SetFocused(false));
            _field.RegisterCallback<KeyDownEvent>(OnFieldKeyDown, TrickleDown.TrickleDown);
            _field.RegisterValueChangedCallback(_ =>
            {
                UpdatePlaceholder();
                RebuildList();
            });
            _search.Add(_field);
            _placeholder = Text("Name or job", "ghost-jump__placeholder");
            _search.Add(_placeholder);
            _panel.Add(_search);

            _list = new ScrollView(ScrollViewMode.Vertical) { name = "ghost-jump-list" };
            _list.AddToClassList("ghost-jump__list");
            _panel.Add(_list);

            VisualElement hint = Row("ghost-jump__hint");
            hint.Add(Key("J"));
            hint.Add(Text("or", "ghost-jump__hint-gap"));
            hint.Add(Key("Esc"));
            hint.Add(Text("close", null));
            VisualElement fill = new() { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("ghost-jump__hint-fill");
            hint.Add(fill);
            hint.Add(Text("Click a name to go there", null));
            _panel.Add(hint);
        }

        private void OnFieldKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Escape)
                return;

            Blur();
            EscapeBlurFrame = Time.frameCount;
            evt.StopPropagation();
        }

        private void UpdatePlaceholder()
        {
            if (_placeholder != null)
                _placeholder.style.display = string.IsNullOrEmpty(_field?.value) ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void RebuildList()
        {
            if (_list == null)
                return;

            _list.Clear();
            VisibleRowCount = 0;
            string query = _field?.value;
            int i = 0;
            while (i < _roster.Count)
            {
                GhostRosterGroup group = _roster[i].Group;
                List<GhostRosterEntry> rows = new();
                for (; i < _roster.Count && _roster[i].Group == group; i++)
                {
                    if (GhostJumpRules.Matches(_roster[i], query))
                        rows.Add(_roster[i]);
                }

                if (rows.Count > 0)
                    _list.Add(BuildGroup(group, rows));
                VisibleRowCount += rows.Count;
            }

            if (_roster.Count == 0)
            {
                VisualElement empty = new() { name = "ghost-jump-empty", pickingMode = PickingMode.Ignore };
                empty.AddToClassList("ghost-jump__empty");
                empty.Add(Icon("ghost-jump__empty-icon", "icon-ghost"));
                empty.Add(Text(GhostJumpRules.EmptyRosterLine, null));
                _list.Add(empty);
            }
        }

        private VisualElement BuildGroup(GhostRosterGroup group, List<GhostRosterEntry> rows)
        {
            VisualElement box = new() { name = $"ghost-jump-group-{group}", pickingMode = PickingMode.Ignore };
            box.AddToClassList("ghost-jump__group");
            box.EnableInClassList("ghost-jump__group--danger", group == GhostRosterGroup.Antagonists);
            VisualElement head = Row("ghost-jump__grouphead");
            head.Add(Icon("ghost-jump__groupicon", GroupIcon(group)));
            head.Add(Text(GroupTitle(group), "ghost-jump__grouptitle"));
            head.Add(Text(rows.Count.ToString(), "ghost-jump__count"));
            box.Add(head);
            foreach (GhostRosterEntry entry in rows)
                box.Add(BuildRow(entry));
            return box;
        }

        private VisualElement BuildRow(GhostRosterEntry entry)
        {
            VisualElement row = Row("ghost-jump__row");
            row.name = $"ghost-jump-row-{entry.ObjectId}";
            row.pickingMode = PickingMode.Position;
            row.EnableInClassList("ghost-jump__row--account", entry.Observer);
            if (entry.Department != Department.None)
                row.AddToClassList("dept--" + entry.Department.ToString().ToLowerInvariant());

            VisualElement edge = new() { pickingMode = PickingMode.Ignore };
            edge.AddToClassList("ghost-jump__edge");
            row.Add(edge);
            VisualElement who = new() { pickingMode = PickingMode.Ignore };
            who.AddToClassList("ghost-jump__who");
            who.Add(Text(entry.Name, "ghost-jump__name"));
            who.Add(Text(entry.Observer ? "Observer" : string.IsNullOrEmpty(entry.Job) ? "No job" : entry.Job, "ghost-jump__job"));
            row.Add(who);

            (string icon, string text, string tone) = Status(entry);
            VisualElement tag = Row("ghost-jump__tag");
            if (tone != null) tag.AddToClassList("ghost-jump__tag--" + tone);
            tag.Add(Icon("ghost-jump__tagicon", icon));
            tag.Add(Text(text, null));
            row.Add(tag);

            int id = entry.ObjectId;
            row.RegisterCallback<ClickEvent>(_ => Picked?.Invoke(id));
            return row;
        }

        private static (string Icon, string Text, string Tone) Status(GhostRosterEntry entry)
        {
            if (entry.Antagonist && entry.Group == GhostRosterGroup.Antagonists) return ("icon-bomb", "Operative", "danger");
            return entry.Group switch
            {
                GhostRosterGroup.Alive => ("icon-heart", "Alive", "ok"),
                GhostRosterGroup.Dead => ("icon-skull", "Dead", "danger"),
                _ => ("icon-ghost", "Ghost", null),
            };
        }

        private static string GroupIcon(GhostRosterGroup group) => group switch
        {
            GhostRosterGroup.Antagonists => "icon-bomb",
            GhostRosterGroup.Alive => "icon-heart",
            GhostRosterGroup.Dead => "icon-skull",
            _ => "icon-ghost",
        };

        private static string GroupTitle(GhostRosterGroup group) => group switch
        {
            GhostRosterGroup.Antagonists => "Antagonists",
            GhostRosterGroup.Alive => "Alive",
            GhostRosterGroup.Dead => "Dead",
            _ => "Ghosts",
        };

        private static VisualElement Row(string cls)
        {
            VisualElement row = new() { pickingMode = PickingMode.Ignore };
            row.AddToClassList(cls);
            return row;
        }

        private static VisualElement Icon(string cls, string iconClass)
        {
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList(cls);
            if (iconClass != null) icon.AddToClassList(iconClass);
            return icon;
        }

        private static Label Text(string text, string cls)
        {
            Label label = new(text) { pickingMode = PickingMode.Ignore };
            if (cls != null) label.AddToClassList(cls);
            return label;
        }

        private static VisualElement Key(string text)
        {
            VisualElement key = Row("ghost-jump__key");
            key.Add(Text(text, null));
            return key;
        }
    }
}
