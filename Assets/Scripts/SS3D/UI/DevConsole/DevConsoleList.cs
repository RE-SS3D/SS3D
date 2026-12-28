using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>The suggestions, hanging under the panel so they never cover the log. Its rows are kept and reused.</summary>
    internal sealed class DevConsoleList
    {
        /// <summary>Nobody reads further: typing one more letter is quicker.</summary>
        private const int MaxRows = 60;

        private readonly DevConsoleWords _words;
        private readonly ScrollView _scroll = new(ScrollViewMode.Vertical);
        private readonly List<Row> _rows = new();
        private IReadOnlyList<CommandSuggestion> _items = Array.Empty<CommandSuggestion>();

        public DevConsoleList(DevConsoleWords words)
        {
            _words = words;
            _scroll.name = "con-list";
            _scroll.AddToClassList("con-scroll");
            _scroll.AddToClassList("con-list");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        public event Action<CommandSuggestion> Clicked;

        public VisualElement Root => _scroll;

        public bool IsOpen => _items.Count > 0;

        /// <summary>How many rows there are to go through.</summary>
        public int Count => Mathf.Min(_items.Count, MaxRows);

        public void Hide() => Show(Array.Empty<CommandSuggestion>());

        public void Show(IReadOnlyList<CommandSuggestion> items)
        {
            _items = items;
            _scroll.EnableInClassList("con-list--open", IsOpen);
            for (int i = 0; i < Count; i++)
            {
                if (i == _rows.Count)
                {
                    AddRow();
                }

                _rows[i].Show(items[i], _words);
            }

            for (int i = Count; i < _rows.Count; i++)
            {
                _rows[i].Hide();
            }

            Pick(-1);
        }

        /// <summary>Lights a row: the one Enter takes, or at -1 the first, which Tab does.</summary>
        public void Pick(int picked)
        {
            for (int i = 0; i < Count; i++)
            {
                _rows[i].Light(i == picked, picked < 0 && i == 0);
            }

            if (!IsOpen)
            {
                return;
            }

            VisualElement row = _rows[Mathf.Max(0, picked)].Root;
            _scroll.schedule.Execute(() => _scroll.ScrollTo(row));
        }

        /// <summary>A command's modes on one line.</summary>
        public static string Modes(Command command) => string.Join(" | ", command.Subcommands.Select(mode => mode.Name));

        private void AddRow()
        {
            int index = _rows.Count;
            Row row = new();
            row.Root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0 && index < Count)
                {
                    Clicked?.Invoke(_items[index]);
                }
            });
            _rows.Add(row);
            _scroll.Add(row.Root);
        }

        private sealed class Row
        {
            private readonly VisualElement _icon = DevConsoleParts.Box("con-icon");
            private readonly Label _name = DevConsoleParts.RichText("con-row__name");
            private readonly Label _arguments = DevConsoleParts.Text(string.Empty, "con-row__args");
            private readonly Label _note = DevConsoleParts.Text(string.Empty, "con-row__note");
            private readonly Label _key = DevConsoleParts.Key(string.Empty);
            private string _iconClass;

            public Row()
            {
                Root = DevConsoleParts.Box("con-row", _icon, _name, _arguments, DevConsoleParts.Filler(), _note, _key);
                Root.pickingMode = PickingMode.Position;
            }

            public VisualElement Root { get; }

            public void Show(CommandSuggestion item, DevConsoleWords words)
            {
                Root.RemoveFromClassList("con-row--gone");
                _icon.RemoveFromClassList(_iconClass);
                _iconClass = "con-icon--" + item.Icon;
                _icon.AddToClassList(_iconClass);
                _name.text = words.Light(item.Value, item.Match.Letters);
                _arguments.text = ArgumentsOf(item);
                _note.text = item.Note ?? string.Empty;
            }

            public void Hide() => Root.AddToClassList("con-row--gone");

            public void Light(bool picked, bool first)
            {
                Root.EnableInClassList("con-row--picked", picked);
                Root.EnableInClassList("con-row--first", first);
                _key.text = picked ? "Enter" : "Tab";
            }

            private static string ArgumentsOf(CommandSuggestion item)
            {
                if (item.Command is { HasSubcommands: true })
                {
                    return Modes(item.Command);
                }

                IReadOnlyList<CommandParameter> parameters = item.Command?.Parameters ?? item.Mode?.Parameters;
                return parameters != null ? string.Join(" ", parameters.Select(DevConsoleParts.Argument)) : string.Empty;
            }
        }
    }
}
