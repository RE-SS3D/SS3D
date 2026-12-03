using System;
using System.Collections.Generic;
using System.Text;
using SS3D.Systems.Entities;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Server only: who changed a page and how, oldest first, for admins (the <c>paperlog</c> console command). Every
    /// change is logged: writing, drawing and stamping from the page window, quick stamps, printed forms, and a page
    /// loaded from a map save. Never sent to clients and never shown in game, so a page's writer stays anonymous to
    /// players. Kept for the round, up to <see cref="MaxEntries"/> lines a page.
    /// </summary>
    public sealed class CanvasEditLog
    {
        public const int MaxEntries = 100;

        public readonly struct Entry
        {
            public readonly DateTime Utc;

            /// <summary>The player's account, or null for the game itself (a printed form, a map load).</summary>
            public readonly string Ckey;

            /// <summary>The character they played, or null.</summary>
            public readonly string Character;

            public readonly string What;

            public Entry(DateTime utc, string ckey, string character, string what)
            {
                Utc = utc;
                Ckey = ckey;
                Character = character;
                What = what;
            }
        }

        private readonly List<Entry> _entries = new();

        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>A change by <paramref name="who"/> (null: the game).</summary>
        public void Add(Entity who, string what) => Add(CkeyOf(who), CharacterOf(who), what);

        public void Add(string ckey, string character, string what)
        {
            if (_entries.Count >= MaxEntries)
            {
                _entries.RemoveAt(0);
            }

            _entries.Add(new Entry(DateTime.UtcNow, ckey, character, what));
        }

        public void Clear() => _entries.Clear();

        public static string CkeyOf(Entity who) => who != null && who.Mind != null && who.Mind.player.Value != null ? who.Mind.player.Value.Ckey : null;

        public static string CharacterOf(Entity who) => who != null && who.Mind != null ? who.Mind.DisplayName : null;

        /// <summary>"wrote text and drew 3 lines on the front", "stamped APPROVED on the front".</summary>
        public static string Describe(IReadOnlyList<CanvasOp> added, int side)
        {
            int texts = 0;
            int lines = 0;
            List<string> stamps = new();
            PaperSettings settings = PaperSettings.Get();
            foreach (CanvasOp op in added)
            {
                switch (op.Kind)
                {
                    case CanvasOpKind.Text:
                        texts++;
                        break;
                    case CanvasOpKind.Stroke:
                    case CanvasOpKind.Line:
                        lines++;
                        break;
                    case CanvasOpKind.Stamp:
                        stamps.Add(settings != null && settings.TryGetStamp(op.Stamp, out PaperStampEntry stamp) ? stamp.Name : $"stamp {op.Stamp}");
                        break;
                }
            }

            List<string> parts = new();
            if (texts > 0)
            {
                parts.Add(texts == 1 ? "wrote a text box" : $"wrote {texts} text boxes");
            }

            if (lines > 0)
            {
                parts.Add(lines == 1 ? "drew a line" : $"drew {lines} lines");
            }

            if (stamps.Count > 0)
            {
                parts.Add("stamped " + string.Join(", ", stamps));
            }

            string done = parts.Count == 0 ? "changed nothing" : string.Join(" and ", parts);
            return $"{done} on {SideName(side)}";
        }

        public static string SideName(int side) => side switch
        {
            0 => "the front",
            1 => "the back",
            _ => $"side {side + 1}",
        };

        /// <summary>The log as lines for an admin, newest last.</summary>
        public string Format(string title)
        {
            StringBuilder text = new(title);
            if (_entries.Count == 0)
            {
                text.Append("\n  (no changes this round)");
                return text.ToString();
            }

            foreach (Entry entry in _entries)
            {
                string who = entry.Ckey == null && entry.Character == null
                    ? "the game"
                    : $"{entry.Character ?? "?"} ({entry.Ckey ?? "no account"})";
                text.Append($"\n  {entry.Utc:HH:mm:ss} UTC  {who}: {entry.What}");
            }

            return text.ToString();
        }
    }
}
