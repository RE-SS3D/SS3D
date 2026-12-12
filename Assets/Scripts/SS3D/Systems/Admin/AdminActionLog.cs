using System;
using System.Collections.Generic;
using SS3D.Logging;

namespace SS3D.Systems.Admin
{
    /// <summary>
    /// Server: what admins did this round (admin-tools.md §1: who, what, to whom, when), shared by console commands and the
    /// admin inspector. Each line also goes to the server log as an <c>AdminAction</c> line. An edit keeps the value it
    /// replaced, so the inspector can put it back (Documents/architecture/2026-12_admin-inspector.md, Decision 8).
    /// Cleared when a new round starts. Not persisted.
    /// </summary>
    public sealed class AdminActionLog
    {
        /// <summary>Lines kept per round; the oldest go first.</summary>
        public const int MaxEntries = 2000;

        private readonly List<AdminLogEntry> _entries = new();
        private readonly Func<DateTime> _clock;
        private int _nextId = 1;

        public AdminActionLog(Func<DateTime> clock = null)
        {
            _clock = clock ?? (() => DateTime.Now);
        }

        public IReadOnlyList<AdminLogEntry> Entries => _entries;

        /// <summary>A console command an admin ran. Never undoable.</summary>
        public AdminLogEntry RecordCommand(string admin, string commandLine, string targets)
        {
            WriteCommand(admin, commandLine, targets);
            return Add(new AdminLogEntry
            {
                Admin = admin,
                TargetKey = "-",
                TargetName = targets,
                Text = "ran " + commandLine,
            });
        }

        /// <summary>
        /// An inspector change of row <paramref name="key"/> on a target. <paramref name="undoable"/> with
        /// <paramref name="oldValue"/> lets <see cref="TryUndo"/> set it back.
        /// </summary>
        public AdminLogEntry RecordEdit(string admin, string targetKey, string targetName, string key, string label,
            string oldText, string newText, object oldValue, bool undoable)
        {
            string text = oldText == null ? $"{label}: {newText}" : $"{label}: {oldText} → {newText}";
            Write(admin, text, targetName);
            return Add(new AdminLogEntry
            {
                Admin = admin,
                TargetKey = targetKey,
                TargetName = targetName,
                Key = key,
                Text = text,
                OldValue = oldValue,
                Undoable = undoable,
            });
        }

        /// <summary>
        /// An inspector action (gib, delete, spawn, a layer swap). With <paramref name="undo"/> it can be undone: the undo is
        /// kept as its old value, and returns the undo line's words.
        /// </summary>
        public AdminLogEntry RecordAction(string admin, string targetKey, string targetName, string key, string text, Func<string> undo = null)
        {
            Write(admin, text, targetName);
            return Add(new AdminLogEntry
            {
                Admin = admin,
                TargetKey = targetKey,
                TargetName = targetName,
                Key = key,
                Text = text,
                OldValue = undo,
                Undoable = undo != null,
            });
        }

        public bool TryGet(int id, out AdminLogEntry entry)
        {
            entry = _entries.Find(e => e.Id == id);
            return entry != null;
        }

        /// <summary>
        /// True when <paramref name="entry"/> can still be undone: it kept its old value, it wasn't undone already, and every
        /// later change to the same row on the same target was undone first. Undo works as a stack per row.
        /// </summary>
        public bool CanUndo(AdminLogEntry entry)
        {
            if (entry == null || !entry.Undoable || entry.Undone)
            {
                return false;
            }

            AdminLogEntry latest = LatestFor(entry.TargetKey, entry.Key);
            return latest == entry;
        }

        /// <summary>
        /// Marks <paramref name="entry"/> undone and records the undo as its own line, which can't be undone. The caller
        /// sets the old value back first and passes the words it now reads.
        /// </summary>
        public bool TryUndo(AdminLogEntry entry, string admin, string label, string fromText, string toText) =>
            TryUndoAction(entry, admin, $"Undid {label}: {fromText} → {toText}");

        /// <summary>As <see cref="TryUndo"/>, for an action's undo, whose line the caller words.</summary>
        public bool TryUndoAction(AdminLogEntry entry, string admin, string text)
        {
            if (!CanUndo(entry))
            {
                return false;
            }

            entry.Undone = true;
            Write(admin, text, entry.TargetName);
            Add(new AdminLogEntry
            {
                Admin = admin,
                TargetKey = entry.TargetKey,
                TargetName = entry.TargetName,
                Key = entry.Key,
                Text = text,
                UndoOf = entry.Id,
            });
            return true;
        }

        /// <summary>True when an admin changed row <paramref name="key"/> on the target and hasn't undone it (the row's dot).</summary>
        public bool IsEdited(string targetKey, string key) => EditedEntryId(targetKey, key) != 0;

        /// <summary>The entry an undo of row <paramref name="key"/> reverses (its undo arrow), or 0 when the row isn't edited.</summary>
        public int EditedEntryId(string targetKey, string key)
        {
            AdminLogEntry latest = LatestFor(targetKey, key);
            return latest != null && latest.Undoable && !latest.Undone ? latest.Id : 0;
        }

        /// <summary>The target's lines, newest first.</summary>
        public List<AdminLogEntry> For(string targetKey)
        {
            List<AdminLogEntry> lines = new();
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetKey == targetKey)
                {
                    lines.Add(_entries[i]);
                }
            }

            return lines;
        }

        public void Clear()
        {
            _entries.Clear();
        }

        private AdminLogEntry LatestFor(string targetKey, string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            // The newest change to the row still in effect: undo lines and undone changes are skipped.
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                AdminLogEntry e = _entries[i];
                if (e.TargetKey == targetKey && e.Key == key && e.UndoOf == 0 && !e.Undone)
                {
                    return e;
                }
            }

            return null;
        }

        private AdminLogEntry Add(AdminLogEntry entry)
        {
            entry.Id = _nextId++;
            entry.Time = _clock();
            _entries.Add(entry);
            if (_entries.Count > MaxEntries)
            {
                _entries.RemoveAt(0);
            }

            return entry;
        }

        /// <summary>The server log's line for a console command, also written when no round log exists (a bare console test).</summary>
        public static void WriteCommand(string admin, string commandLine, string targets)
        {
            Log.Information(typeof(AdminActionLog), "AdminAction {admin} ran \"{line}\" targeting {targets}", Logs.ServerOnly,
                admin, commandLine, targets);
        }

        private static void Write(string admin, string text, string targetName)
        {
            Log.Information(typeof(AdminActionLog), "AdminAction {admin} {what} on {target}", Logs.ServerOnly, admin, text, targetName);
        }
    }

    /// <summary>One line of <see cref="AdminActionLog"/>.</summary>
    public sealed class AdminLogEntry
    {
        public int Id;
        public DateTime Time;
        public string Admin;
        /// <summary>The inspector target's log key (<c>o:123</c>), or <c>-</c> for a console command.</summary>
        public string TargetKey;
        public string TargetName;
        /// <summary>The inspector row changed; empty for a console command.</summary>
        public string Key;
        public string Text;
        /// <summary>The value an edit replaced, for undo.</summary>
        public object OldValue;
        public bool Undoable;
        public bool Undone;
        /// <summary>For an undo line, the id of the line it undid; 0 otherwise.</summary>
        public int UndoOf;
    }
}
