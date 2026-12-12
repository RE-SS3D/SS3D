using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: one editable row's or action's server side. Built together with its row each time a kind builds, and looked
    /// up by <see cref="Key"/> when an edit arrives (Documents/architecture/2026-12_admin-inspector.md, Decision 7).
    /// Values travel as bool (toggle), int (choice index), float (number) or string (text).
    /// </summary>
    public sealed class InspectEdit
    {
        public string Key;
        public string Label;
        public InspectRowType Type;
        public float Min = float.MinValue;
        public float Max = float.MaxValue;
        public string[] Options;
        /// <summary>The current value, in the type <see cref="Type"/> sends. Null for an action.</summary>
        public Func<object> Read;
        public Action<object> Write;
        /// <summary>An action's work; returns the words for the log line (null when it did nothing) and, optionally, its undo.</summary>
        public Func<InspectDone> Run;
        /// <summary>A search's work, given the picked id and count (bounded by <see cref="TryTake"/>); returns as <see cref="Run"/>.</summary>
        public Func<InspectValue, InspectDone> RunWith;
        /// <summary>False for edits that can't be put back (a field without a way to read it back, say).</summary>
        public bool Undoable = true;

        public bool IsAction => Run != null || RunWith != null;

        public const int MaxTextLength = 128;

        /// <summary>
        /// The value an edit carries, checked and bounded for this row: false when it can't be used (a number that isn't
        /// finite, a choice out of range, text on a toggle). TECH_DEBT §1.19: the server bounds every client value.
        /// </summary>
        public bool TryTake(InspectValue value, out object taken)
        {
            taken = null;
            switch (Type)
            {
                case InspectRowType.Toggle:
                    taken = value.Bool;
                    return true;
                case InspectRowType.Choice:
                    if (Options == null || value.Int < 0 || value.Int >= Options.Length)
                    {
                        return false;
                    }

                    taken = value.Int;
                    return true;
                case InspectRowType.Number:
                    if (float.IsNaN(value.Float) || float.IsInfinity(value.Float))
                    {
                        return false;
                    }

                    taken = Mathf.Clamp(value.Float, Min, Max);
                    return true;
                case InspectRowType.Text:
                    string text = (value.Text ?? string.Empty).Trim();
                    if (text.Length > MaxTextLength)
                    {
                        text = text.Substring(0, MaxTextLength);
                    }

                    taken = text;
                    return true;
                case InspectRowType.Search:
                    string id = (value.Text ?? string.Empty).Trim();
                    if (id.Length == 0 || id.Length > MaxTextLength)
                    {
                        return false;
                    }

                    taken = new InspectValue { Text = id, Int = Mathf.Clamp(value.Int, (int)Min, (int)Max) };
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>How a value of this row reads in the log: on/off, the option's name, a number, the text.</summary>
        public string Describe(object value)
        {
            switch (value)
            {
                case null:
                    return "—";
                case bool b:
                    return b ? "on" : "off";
                case int i when Type == InspectRowType.Choice && Options != null && i >= 0 && i < Options.Length:
                    return Options[i];
                case float f:
                    return InspectFormat.Number(f);
                case string s:
                    return s.Length == 0 ? "—" : s;
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }
    }

    /// <summary>
    /// Server: what an inspector kind writes into. Collects the header, the sections and their rows for the snapshot, and
    /// the edit table behind the rows (<see cref="Edits"/>). Marks rows an admin changed this round from the log.
    /// </summary>
    public sealed class InspectBuilder
    {
        private readonly List<InspectSectionBuilder> _sections = new();
        private InspectSectionBuilder _foot;
        private readonly Dictionary<string, InspectEdit> _edits = new(StringComparer.Ordinal);
        private readonly AdminActionLog _log;

        public InspectBuilder(InspectTarget target, AdminActionLog log = null)
        {
            Target = target;
            _log = log;
        }

        public InspectTarget Target { get; }

        public string Name { get; private set; } = string.Empty;
        public string Subtitle { get; private set; } = string.Empty;
        public string Icon { get; private set; } = "cube";
        public string Category { get; private set; } = "access";
        public string Status { get; private set; } = string.Empty;
        public string StatusTone { get; private set; } = string.Empty;
        public string StatusIcon { get; private set; } = string.Empty;

        /// <summary>Total fields read before the caps (All fields).</summary>
        public int FieldCount { get; set; }

        public IReadOnlyDictionary<string, InspectEdit> Edits => _edits;

        public void Header(string name, string subtitle, string icon, string category)
        {
            Name = name ?? string.Empty;
            Subtitle = subtitle ?? string.Empty;
            Icon = icon ?? "cube";
            Category = category ?? "access";
        }

        /// <summary>The header's status chip: a few words, a tone (ok, warn, danger, info) and an icon, e.g. Bolted, warn, lock.</summary>
        public void SetStatus(string words, string tone, string icon = null)
        {
            Status = words ?? string.Empty;
            StatusTone = tone ?? string.Empty;
            StatusIcon = icon ?? string.Empty;
        }

        /// <summary>The footer's buttons, kept on every tab (All fields drops only the sections).</summary>
        public InspectSectionBuilder Foot => _foot ??= new InspectSectionBuilder(this, string.Empty, string.Empty, string.Empty);

        public InspectSectionBuilder Section(string title, string icon, string category)
        {
            InspectSectionBuilder section = new(this, title, icon, category);
            _sections.Add(section);
            return section;
        }

        /// <summary>Drops the sections built so far and keeps the header and edits: All fields replaces the kind's sections.</summary>
        public void ClearSections() => _sections.Clear();

        public bool TryGetEdit(string key, out InspectEdit edit) => _edits.TryGetValue(key ?? string.Empty, out edit);

        /// <summary>The log entry row <paramref name="key"/>'s undo arrow reverses, or 0 when it isn't edited.</summary>
        internal int UndoIdFor(string key) => _log == null ? 0 : _log.EditedEntryId(Target.LogKey, key);

        internal void Register(InspectEdit edit)
        {
            // The first row with a key wins; a kind that repeats one is a bug, and its second row stays read-only.
            if (!string.IsNullOrEmpty(edit.Key) && !_edits.ContainsKey(edit.Key))
            {
                _edits.Add(edit.Key, edit);
            }
        }

        public InspectSnapshot ToSnapshot(InspectTab tab, InspectLogLine[] log, int logCount)
        {
            InspectSection[] sections = new InspectSection[_sections.Count];
            for (int i = 0; i < sections.Length; i++)
            {
                sections[i] = _sections[i].ToSection();
            }

            return new InspectSnapshot
            {
                Target = Target,
                Tab = tab,
                Name = Name,
                Subtitle = Subtitle,
                Icon = Icon,
                Category = Category,
                Status = Status,
                StatusTone = StatusTone,
                StatusIcon = StatusIcon,
                Sections = sections,
                Foot = _foot != null ? _foot.ToSection().Rows : Array.Empty<InspectRow>(),
                Log = log ?? Array.Empty<InspectLogLine>(),
                FieldCount = FieldCount,
                LogCount = logCount,
            };
        }
    }

    /// <summary>Rows of one section. Each editable row registers its <see cref="InspectEdit"/> with the builder.</summary>
    public sealed class InspectSectionBuilder
    {
        private readonly InspectBuilder _owner;
        private readonly List<InspectRow> _rows = new();
        private readonly string _title;
        private readonly string _icon;
        private readonly string _category;

        internal InspectSectionBuilder(InspectBuilder owner, string title, string icon, string category)
        {
            _owner = owner;
            _title = title;
            _icon = icon;
            _category = category;
        }

        public int Count => _rows.Count;

        /// <summary>Rows the caps left out; shown as "n more".</summary>
        public int Omitted { get; set; }

        public InspectSectionBuilder Text(string label, string value, string hint = null) =>
            Add(new InspectRow { Type = InspectRowType.Text, Label = label, Value = value ?? string.Empty, Hint = hint });

        public InspectSectionBuilder Link(string label, string name, InspectTarget target, string hint = null) =>
            Add(new InspectRow { Type = InspectRowType.Link, Label = label, Value = name ?? string.Empty, Link = target, Hint = hint });

        /// <summary>A bar, <paramref name="tone"/> (ok, warn, danger, info) its fill.</summary>
        public InspectSectionBuilder Meter(string label, float fraction, string words, string tone = "ok") =>
            Add(new InspectRow { Type = InspectRowType.Meter, Label = label, Fraction = Mathf.Clamp01(fraction), Value = words ?? string.Empty, Tone = tone });

        /// <summary>Gives the value row just added a bar (the bible's damage rows): <paramref name="fraction"/> full, in <paramref name="tone"/>.</summary>
        public InspectSectionBuilder WithBar(float fraction, string tone)
        {
            if (_rows.Count > 0)
            {
                InspectRow row = _rows[^1];
                row.Fraction = Mathf.Clamp01(fraction);
                row.Tone = tone ?? string.Empty;
                _rows[^1] = row;
            }

            return this;
        }

        /// <summary>Gives the row just added an icon (<see cref="InspectRow.Icon"/>).</summary>
        public InspectSectionBuilder WithIcon(string icon)
        {
            if (_rows.Count > 0)
            {
                InspectRow row = _rows[^1];
                row.Icon = icon ?? string.Empty;
                _rows[^1] = row;
            }

            return this;
        }

        /// <summary>Moves the row just added to the front (the footer's Jump to, added last, shows first).</summary>
        public InspectSectionBuilder ToFront()
        {
            if (_rows.Count > 1)
            {
                InspectRow row = _rows[^1];
                _rows.RemoveAt(_rows.Count - 1);
                _rows.Insert(0, row);
            }

            return this;
        }

        /// <summary>Makes the action just added the one the section asks for (<see cref="InspectRowFlags.Primary"/>).</summary>
        public InspectSectionBuilder AsPrimary()
        {
            if (_rows.Count > 0)
            {
                InspectRow row = _rows[^1];
                row.Flags |= InspectRowFlags.Primary;
                _rows[^1] = row;
            }

            return this;
        }

        /// <summary>
        /// A worn slot (<see cref="InspectRowType.Cell"/> with the slot's name in Options): what is in it, which a click
        /// inspects, or empty. The client draws the item's own picture.
        /// </summary>
        public InspectSectionBuilder Slot(string slot, string itemName, InspectTarget target) =>
            Add(new InspectRow { Type = InspectRowType.Cell, Label = itemName ?? string.Empty, Link = target, Options = new string[] { slot ?? string.Empty } });

        public InspectSectionBuilder Toggle(string key, string label, bool value, Action<bool> set) =>
            Editable(new InspectRow { Type = InspectRowType.Toggle, Label = label, Value = value ? "1" : "0" },
                new InspectEdit { Key = key, Label = label, Type = InspectRowType.Toggle, Read = () => value, Write = v => set((bool)v) });

        public InspectSectionBuilder Number(string key, string label, float value, float min, float max, string unit, Action<float> set) =>
            Editable(new InspectRow { Type = InspectRowType.Number, Label = label, Value = InspectFormat.Number(value), Hint = unit, Min = min, Max = max },
                new InspectEdit { Key = key, Label = label, Type = InspectRowType.Number, Min = min, Max = max, Read = () => value, Write = v => set((float)v) });

        public InspectSectionBuilder Choice(string key, string label, string[] options, int index, Action<int> set) =>
            Editable(new InspectRow { Type = InspectRowType.Choice, Label = label, Value = index.ToString(CultureInfo.InvariantCulture), Options = options },
                new InspectEdit { Key = key, Label = label, Type = InspectRowType.Choice, Options = options, Read = () => index, Write = v => set((int)v) });

        public InspectSectionBuilder TextEdit(string key, string label, string value, Action<string> set) =>
            Editable(new InspectRow { Type = InspectRowType.Text, Label = label, Value = value ?? string.Empty },
                new InspectEdit { Key = key, Label = label, Type = InspectRowType.Text, Read = () => value ?? string.Empty, Write = v => set((string)v) });

        /// <summary>A button. <paramref name="run"/> returns the log line's words, or null when it did nothing.</summary>
        public InspectSectionBuilder Action(string key, string label, Func<string> run, bool danger = false, string disabledReason = null)
        {
            InspectRowFlags flags = (danger ? InspectRowFlags.Danger : 0) | (disabledReason != null ? InspectRowFlags.Disabled : 0);
            InspectRow row = new() { Type = InspectRowType.Action, Key = key, Label = label, Hint = disabledReason, Flags = flags };
            if (disabledReason != null)
            {
                return Add(row);
            }

            return Editable(row, new InspectEdit { Key = key, Label = label, Type = InspectRowType.Action, Run = () => run(), Undoable = false });
        }

        /// <summary>A button whose <paramref name="run"/> returns an undo with its words (the Log tab's arrow puts it back).</summary>
        public InspectSectionBuilder UndoableAction(string key, string label, Func<InspectDone> run, bool danger = false, string disabledReason = null)
        {
            InspectRowFlags flags = (danger ? InspectRowFlags.Danger : 0) | (disabledReason != null ? InspectRowFlags.Disabled : 0);
            InspectRow row = new() { Type = InspectRowType.Action, Key = key, Label = label, Hint = disabledReason, Flags = flags };
            return disabledReason != null
                ? Add(row)
                : Editable(row, new InspectEdit { Key = key, Label = label, Type = InspectRowType.Action, Run = run, Undoable = false });
        }

        /// <summary>
        /// A search of spawnable items (<see cref="InspectRowType.Search"/>). <paramref name="maxCount"/> over 1 adds a count.
        /// <paramref name="add"/> gets the picked item id, which it must check, and the count; it returns the log line's words.
        /// </summary>
        public InspectSectionBuilder Search(string key, string label, int maxCount, Func<string, int, InspectDone> add, string catalog = InspectCatalogs.Items)
        {
            int max = Math.Max(1, maxCount);
            InspectRow row = new() { Type = InspectRowType.Search, Label = label, Min = 1, Max = max, Hint = catalog };
            return Editable(row, new InspectEdit
            {
                Key = key, Label = label, Type = InspectRowType.Search, Min = 1, Max = max, Undoable = false,
                RunWith = picked => add(picked.Text, picked.Int),
            });
        }

        /// <summary>
        /// A thing held, as a cell that inspects <paramref name="target"/>. With <paramref name="remove"/> its × runs it (no
        /// confirm, no undo); <paramref name="itemId"/> lets the client find its name and icon.
        /// </summary>
        public InspectSectionBuilder Cell(string key, string name, int count, string itemId, InspectTarget target, Func<string> remove)
        {
            InspectRow row = new()
            {
                Type = InspectRowType.Cell, Label = name, Value = count > 1 ? count.ToString(CultureInfo.InvariantCulture) : string.Empty,
                Hint = itemId, Link = target,
            };
            if (remove == null)
            {
                return Add(row);
            }

            return Editable(row, new InspectEdit { Key = key, Label = name, Type = InspectRowType.Action, Run = () => remove(), Undoable = false });
        }

        /// <summary>
        /// A tag (<see cref="InspectRowType.Tag"/>) in <paramref name="tone"/> (ok, warn, danger, info); with
        /// <paramref name="remove"/> its × runs it, which may return an undo. Consecutive tags share a row.
        /// </summary>
        public InspectSectionBuilder Tag(string key, string label, string tone, Func<InspectDone> remove)
        {
            InspectRow row = new() { Type = InspectRowType.Tag, Label = label, Tone = tone };
            return remove == null
                ? Add(row)
                : Editable(row, new InspectEdit { Key = key, Label = string.Concat("Remove ", label), Type = InspectRowType.Action, Run = remove, Undoable = false });
        }

        /// <summary>
        /// One layer of a tile (<see cref="InspectRowType.Layer"/>): <paramref name="what"/> stands in <paramref name="slot"/>
        /// (empty: nothing, and the row offers +). <paramref name="swap"/> gets the id picked from <paramref name="catalog"/>,
        /// which it must check; <paramref name="remove"/> (null: no ×) runs on the key plus <see cref="InspectCatalogs.RemoveSuffix"/>.
        /// Either may return an undo.
        /// </summary>
        public InspectSectionBuilder Layer(string key, string slot, string what, InspectTarget target, string catalog,
            Func<string, InspectDone> swap, Func<InspectDone> remove)
        {
            InspectRow row = new() { Type = InspectRowType.Layer, Label = slot, Value = what, Hint = catalog, Link = target, Min = 1, Max = 1 };
            if (remove != null)
            {
                string removeKey = key + InspectCatalogs.RemoveSuffix;
                _owner.Register(new InspectEdit { Key = removeKey, Label = string.Concat("Remove ", what), Type = InspectRowType.Action, Run = remove, Undoable = false });
            }

            return Editable(row, new InspectEdit
            {
                Key = key, Label = slot, Type = InspectRowType.Search, Min = 1, Max = 1, Undoable = false,
                RunWith = picked => swap(picked.Text),
            });
        }

        /// <summary>A row and its edit as given (All fields builds its own); null <paramref name="edit"/> means read-only.</summary>
        public InspectSectionBuilder Raw(InspectRow row, InspectEdit edit)
        {
            return edit == null ? Add(row) : Editable(row, edit);
        }

        private InspectSectionBuilder Editable(InspectRow row, InspectEdit edit)
        {
            row.Key = edit.Key;
            row.UndoId = _owner.UndoIdFor(edit.Key);
            row.Flags |= (edit.IsAction ? 0 : InspectRowFlags.Editable) | (row.UndoId != 0 ? InspectRowFlags.Edited : 0);
            _owner.Register(edit);
            return Add(row);
        }

        private InspectSectionBuilder Add(InspectRow row)
        {
            row.Label ??= string.Empty;
            row.Value ??= string.Empty;
            row.Key ??= string.Empty;
            row.Hint ??= string.Empty;
            row.Options ??= Array.Empty<string>();
            row.Icon ??= string.Empty;
            row.Tone ??= string.Empty;
            _rows.Add(row);
            return this;
        }

        internal InspectSection ToSection() => new()
        {
            Title = _title ?? string.Empty,
            Icon = _icon ?? string.Empty,
            Category = _category ?? string.Empty,
            Rows = _rows.ToArray(),
            Omitted = Omitted,
        };
    }

    /// <summary>
    /// What an action did: the log line's words (null: nothing happened) and, when it can be put back, the undo, which returns
    /// the undo line's words or throws <see cref="InspectRefusedException"/>. A plain string converts to one without an undo.
    /// </summary>
    public readonly struct InspectDone
    {
        public InspectDone(string text, Func<string> undo = null)
        {
            Text = text;
            Undo = undo;
        }

        public string Text { get; }

        public Func<string> Undo { get; }

        public static implicit operator InspectDone(string text) => new(text);
    }

    /// <summary>How the inspector writes numbers and positions: invariant culture, at most three decimals.</summary>
    public static class InspectFormat
    {
        public static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        public static string Position(Vector3 p) =>
            string.Format(CultureInfo.InvariantCulture, "{0:0.##}, {1:0.##}, {2:0.##}", p.x, p.y, p.z);
    }
}
