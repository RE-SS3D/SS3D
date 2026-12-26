using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>
    /// What ran, oldest first: one block per line with its answer, green when it worked and red when it didn't. The last one
    /// sits on the line. Clicking a line puts it back to edit; its buttons run it again and copy the answer.
    /// </summary>
    internal sealed class DevConsoleLog
    {
        private const int MaxEntries = 200;

        /// <summary>How much of what is showing Page Up and Page Down move by.</summary>
        private const float PageShare = 0.8f;

        // A listed line (indented, then two or more spaces before its note) is two columns, so a long note wraps under itself.
        private static readonly Regex Listed = new(@"^ {2}(\S.*?) {2,}(\S.*)$", RegexOptions.Compiled);

        private readonly DevConsoleWords _words;
        private readonly ScrollView _scroll = new(ScrollViewMode.Vertical);
        private readonly Queue<Entry> _waiting = new();
        private Entry _answeredHere;
        private Entry _latest;
        private bool _isNew;
        private float _end;

        public DevConsoleLog(DevConsoleWords words)
        {
            _words = words;
            _scroll.name = "con-log";
            _scroll.AddToClassList("con-scroll");
            _scroll.AddToClassList("con-log");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => Follow());
            _scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => Follow());
        }

        /// <summary>A line was clicked, to edit it.</summary>
        public event Action<string> LinePicked;

        /// <summary>A line's Run again was clicked.</summary>
        public event Action<string> RunAgain;

        public VisualElement Root => _scroll;

        /// <summary>A line went off; its answer comes from the server, or is the next one here.</summary>
        public void AddLine(string line, IReadOnlyList<CommandMark> marks, bool answeredByServer)
        {
            Entry entry = new(line);
            entry.AddHead(_words.Paint(line, marks), () => LinePicked?.Invoke(line), () => RunAgain?.Invoke(line));
            Add(entry);
            if (answeredByServer)
            {
                _waiting.Enqueue(entry);
            }
            else
            {
                _answeredHere = entry;
            }
        }

        public void AddAnswer(string answer)
        {
            Entry entry = _answeredHere;
            _answeredHere = null;
            if (entry == null && !_waiting.TryDequeue(out entry))
            {
                entry = new Entry(null);
            }

            // New here, or cleared away while its answer was coming: what it did must still show.
            if (entry.Root.parent == null)
            {
                Add(entry);
            }

            entry.Answer(answer);
            _latest = entry;
        }

        /// <summary>
        /// Lines still waiting keep their place in the queue, so that each answer finds its own; it brings its line back.
        /// </summary>
        public void Clear()
        {
            _scroll.Clear();
            _latest = null;
        }

        public void Page(int direction) =>
            _scroll.scrollOffset += new Vector2(0f, direction * PageShare * _scroll.contentViewport.layout.height);

        private void Add(Entry entry)
        {
            _scroll.Add(entry.Root);
            _latest = entry;
            _isNew = true;
            if (_scroll.childCount > MaxEntries)
            {
                _scroll.RemoveAt(0);
            }
        }

        /// <summary>
        /// Keeps the latest entry in view as the log is laid out: its end, or its head when it is longer than the log. Only when
        /// it is new or the log is at its end: hovering an entry lays it out too, and must not move what is being read.
        /// </summary>
        private void Follow()
        {
            float view = _scroll.contentViewport.layout.height;
            float end = Mathf.Max(0f, _scroll.contentContainer.layout.height - view);
            bool atEnd = _scroll.scrollOffset.y >= Mathf.Min(_end, end) - 1f;
            _end = end;
            if (_latest == null || (!_isNew && !atEnd))
            {
                return;
            }

            _isNew = false;
            Rect entry = _latest.Root.layout;
            _scroll.scrollOffset = new Vector2(0f, entry.height > view ? Mathf.Min(entry.y, end) : end);
        }

        private sealed class Entry
        {
            private readonly VisualElement _answer = DevConsoleParts.Box("con-entry__answer");
            private string _text = string.Empty;

            public Entry(string line)
            {
                Root = DevConsoleParts.Box("con-entry");
                Root.pickingMode = PickingMode.Position;
                if (line != null)
                {
                    Root.AddToClassList("con-entry--waiting");
                    _answer.Add(DevConsoleParts.Text("…", "con-entry__text"));
                }

                Root.Add(_answer);
            }

            public VisualElement Root { get; }

            public void AddHead(string painted, Action pick, Action again)
            {
                Label line = DevConsoleParts.RichText("con-entry__line");
                line.text = painted;
                line.pickingMode = PickingMode.Position;
                line.AddManipulator(new Clickable(pick));
                Root.Insert(0, DevConsoleParts.Box("con-entry__head",
                    DevConsoleParts.Icon("chevron", "con-entry__mark"),
                    line,
                    DevConsoleParts.Filler(),
                    DevConsoleParts.Box("con-entry__acts",
                        DevConsoleParts.IconButton("refresh", "con-again", again),
                        DevConsoleParts.IconButton("copy", "con-copy", () => GUIUtility.systemCopyBuffer = _text)),
                    DevConsoleParts.Text(DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture), "con-entry__time")));
            }

            public void Answer(string answer)
            {
                bool failed = CommandResult.ReadsAsFailure(answer);
                _text = failed && answer.StartsWith(CommandResult.ErrorPrefix, StringComparison.Ordinal)
                    ? answer.Substring(CommandResult.ErrorPrefix.Length)
                    : answer ?? string.Empty;
                Root.RemoveFromClassList("con-entry--waiting");
                Root.EnableInClassList("con-entry--failed", failed);
                _answer.Clear();
                foreach (string line in _text.Split('\n'))
                {
                    _answer.Add(Line(line.TrimEnd('\r')));
                }
            }

            private static VisualElement Line(string text)
            {
                Match listed = Listed.Match(text);
                return listed.Success
                    ? DevConsoleParts.Box("con-cols", Selectable(listed.Groups[1].Value, "con-cols__name"), Selectable(listed.Groups[2].Value, "con-cols__note"))
                    : Selectable(text, "con-entry__text");
            }

            private static Label Selectable(string text, string cls)
            {
                Label label = DevConsoleParts.Text(text, cls);
                label.pickingMode = PickingMode.Position;
                label.selection.isSelectable = true;
                return label;
            }
        }
    }
}
