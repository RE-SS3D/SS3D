using System;
using System.Collections.Generic;
using SS3D.Logging;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Server: the inspector without the network. Builds a tab's snapshot, applies an edit or an action by row key, and
    /// undoes a logged edit (Documents/architecture/2026-12_admin-inspector.md, Decisions 6–8). The subsystem checks who
    /// asks and how often, then calls this; tests call it directly.
    /// </summary>
    public sealed class InspectorEngine
    {
        /// <summary>Log lines a snapshot carries, newest first.</summary>
        public const int MaxLogLines = 50;

        public InspectorEngine(AdminActionLog log)
        {
            Log = log ?? new AdminActionLog();
        }

        public AdminActionLog Log { get; }

        public InspectSnapshot Snapshot(InspectSubject subject, InspectTab tab)
        {
            InspectBuilder builder = BuildOverview(subject);
            if (tab == InspectTab.Fields)
            {
                builder.ClearSections();
                InspectorFieldReader.Build(subject.Root, builder);
            }

            List<AdminLogEntry> lines = Log.For(subject.Target.LogKey);
            InspectLogLine[] log = tab == InspectTab.Log ? LogLines(lines) : Array.Empty<InspectLogLine>();
            return builder.ToSnapshot(tab, log, lines.Count);
        }

        /// <summary>
        /// Applies <paramref name="value"/> to row <paramref name="key"/>, or runs it when it is an action, and logs it. False
        /// with a refusal when the row doesn't exist (a stale key), the value can't be used, or the setter failed.
        /// </summary>
        public bool TryEdit(InspectSubject subject, string key, InspectValue value, out InspectRefusal refusal, out string detail)
        {
            InspectBuilder builder = BuildAll(subject);
            if (!builder.TryGetEdit(key, out InspectEdit edit))
            {
                return Refuse(InspectRefusal.NoSuchRow, "That row is gone; the panel was out of date", out refusal, out detail);
            }

            string targetKey = subject.Target.LogKey;
            if (edit.IsAction)
            {
                object picked = null;
                if (edit.RunWith != null && !edit.TryTake(value, out picked))
                {
                    return Refuse(InspectRefusal.BadValue, "That can't be used for " + edit.Label, out refusal, out detail);
                }

                InspectDone done;
                try
                {
                    done = edit.RunWith != null ? edit.RunWith((InspectValue)picked) : edit.Run();
                }
                catch (InspectRefusedException e)
                {
                    return Refuse(InspectRefusal.Failed, e.Message, out refusal, out detail);
                }
                catch (Exception e)
                {
                    LogFailure(edit, e);
                    return Refuse(InspectRefusal.Failed, edit.Label + " failed", out refusal, out detail);
                }

                if (done.Text == null)
                {
                    return Refuse(InspectRefusal.Failed, edit.Label + " did nothing", out refusal, out detail);
                }

                Log.RecordAction(subject.Admin, targetKey, builder.Name, key, done.Text, done.Undo);
                return Accept(out refusal, out detail);
            }

            if (!edit.TryTake(value, out object taken))
            {
                return Refuse(InspectRefusal.BadValue, "That value can't be used for " + edit.Label, out refusal, out detail);
            }

            object old = edit.Read();
            try
            {
                edit.Write(taken);
            }
            catch (InspectRefusedException e)
            {
                return Refuse(InspectRefusal.Failed, e.Message, out refusal, out detail);
            }
            catch (Exception e)
            {
                LogFailure(edit, e);
                return Refuse(InspectRefusal.Failed, edit.Label + " couldn't be set", out refusal, out detail);
            }

            Log.RecordEdit(subject.Admin, targetKey, builder.Name, key, edit.Label, edit.Describe(old), edit.Describe(taken), old, edit.Undoable);
            return Accept(out refusal, out detail);
        }

        /// <summary>Puts back the value log line <paramref name="entryId"/> replaced, through the same setter, and logs the undo.</summary>
        public bool TryUndo(InspectSubject subject, int entryId, out InspectRefusal refusal, out string detail)
        {
            if (!Log.TryGet(entryId, out AdminLogEntry entry) || entry.TargetKey != subject.Target.LogKey || !Log.CanUndo(entry))
            {
                return Refuse(InspectRefusal.CannotUndo, "That change can't be undone", out refusal, out detail);
            }

            if (entry.OldValue is Func<string> undo)
            {
                return TryUndoAction(entry, undo, subject.Admin, out refusal, out detail);
            }

            InspectBuilder builder = BuildAll(subject);
            if (!builder.TryGetEdit(entry.Key, out InspectEdit edit) || edit.IsAction)
            {
                return Refuse(InspectRefusal.CannotUndo, "That row is gone", out refusal, out detail);
            }

            object current = edit.Read();
            try
            {
                edit.Write(entry.OldValue);
            }
            catch (Exception e)
            {
                LogFailure(edit, e);
                return Refuse(InspectRefusal.Failed, "Undo failed", out refusal, out detail);
            }

            Log.TryUndo(entry, subject.Admin, edit.Label, edit.Describe(current), edit.Describe(entry.OldValue));
            return Accept(out refusal, out detail);
        }

        /// <summary>An action's own undo: it needs no row, since what it did may have taken its row away (a removed layer).</summary>
        private bool TryUndoAction(AdminLogEntry entry, Func<string> undo, string admin, out InspectRefusal refusal, out string detail)
        {
            string done;
            try
            {
                done = undo();
            }
            catch (InspectRefusedException e)
            {
                return Refuse(InspectRefusal.Failed, e.Message, out refusal, out detail);
            }
            catch (Exception e)
            {
                SS3D.Logging.Log.Warning(typeof(InspectorEngine), "Inspector undo of {key} threw {error}", Logs.ServerOnly, entry.Key, e);
                return Refuse(InspectRefusal.Failed, "Undo failed", out refusal, out detail);
            }

            Log.TryUndoAction(entry, admin, string.Concat("Undid ", entry.Text, ": ", done));
            return Accept(out refusal, out detail);
        }

        /// <summary>A hash of everything the client draws, so the live tick sends only what changed.</summary>
        public static int Signature(InspectSnapshot s)
        {
            HashCode hash = new();
            hash.Add(s.Target);
            hash.Add(s.Tab);
            hash.Add(s.Name);
            hash.Add(s.Subtitle);
            hash.Add(s.Icon);
            hash.Add(s.Category);
            hash.Add(s.Status);
            hash.Add(s.StatusTone);
            hash.Add(s.StatusIcon);
            hash.Add(s.FieldCount);
            hash.Add(s.LogCount);
            foreach (InspectSection section in s.Sections ?? Array.Empty<InspectSection>())
            {
                hash.Add(section.Title);
                hash.Add(section.Icon);
                hash.Add(section.Category);
                hash.Add(section.Omitted);
                AddRows(ref hash, section.Rows);
            }

            // The footer's enabled states change too (Jump to once the admin is a ghost).
            AddRows(ref hash, s.Foot);
            foreach (InspectLogLine line in s.Log ?? Array.Empty<InspectLogLine>())
            {
                hash.Add(line.Id);
                hash.Add(line.Undo);
            }

            return hash.ToHashCode();
        }

        private static void AddRows(ref HashCode hash, InspectRow[] rows)
        {
            hash.Add(rows?.Length ?? -1);
            foreach (InspectRow row in rows ?? Array.Empty<InspectRow>())
            {
                hash.Add(row.Type);
                hash.Add(row.Key);
                hash.Add(row.Label);
                hash.Add(row.Value);
                hash.Add(row.Hint);
                hash.Add(row.Min);
                hash.Add(row.Max);
                hash.Add(row.Fraction);
                hash.Add(row.Flags);
                hash.Add(row.UndoId);
                hash.Add(row.Link);
                hash.Add(row.Icon);
                hash.Add(row.Tone);
                hash.Add(row.Options?.Length ?? -1);
                foreach (string option in row.Options ?? Array.Empty<string>())
                {
                    hash.Add(option);
                }
            }
        }

        private InspectBuilder BuildOverview(InspectSubject subject)
        {
            InspectBuilder builder = new(subject.Target, Log);
            IInspectorKind kind = InspectorKinds.For(subject);
            kind?.Build(subject, builder);
            return builder;
        }

        /// <summary>Overview's rows and every field's, so any key the client can see resolves.</summary>
        private InspectBuilder BuildAll(InspectSubject subject)
        {
            InspectBuilder builder = BuildOverview(subject);
            InspectorFieldReader.Build(subject.Root, builder);
            return builder;
        }

        private InspectLogLine[] LogLines(List<AdminLogEntry> lines)
        {
            int count = Math.Min(lines.Count, MaxLogLines);
            InspectLogLine[] result = new InspectLogLine[count];
            for (int i = 0; i < count; i++)
            {
                AdminLogEntry entry = lines[i];
                result[i] = new InspectLogLine
                {
                    Id = entry.Id,
                    Time = entry.Time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                    Admin = entry.Admin ?? string.Empty,
                    Text = entry.Text ?? string.Empty,
                    Undo = entry.Undone ? InspectUndoState.Undone : Log.CanUndo(entry) ? InspectUndoState.Available : InspectUndoState.None,
                };
            }

            return result;
        }

        private static void LogFailure(InspectEdit edit, Exception e)
        {
            Exception cause = e is System.Reflection.TargetInvocationException { InnerException: not null } wrapped ? wrapped.InnerException : e;
            SS3D.Logging.Log.Warning(typeof(InspectorEngine), "Inspector {key} threw {error}", Logs.ServerOnly, edit.Key, cause);
        }

        private static bool Refuse(InspectRefusal reason, string words, out InspectRefusal refusal, out string detail)
        {
            refusal = reason;
            detail = words;
            return false;
        }

        private static bool Accept(out InspectRefusal refusal, out string detail)
        {
            refusal = default;
            detail = string.Empty;
            return true;
        }
    }
}
