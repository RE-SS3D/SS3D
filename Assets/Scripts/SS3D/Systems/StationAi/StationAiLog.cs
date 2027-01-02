using System;
using System.Collections.Generic;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// What the AI knows has happened: what it heard, what it said, what went wrong. It only grows, so the service's cache
    /// covers it, until its oldest part is replaced by a summary. The server writes who spoke and where; what they said is
    /// quoted, and is never more than one entry.
    /// </summary>
    public sealed class StationAiLog
    {
        private const int MaxTextLength = 300;

        private readonly List<Entry> _entries = new();
        /// <summary>Accounts with words in a part that was summarised or dropped.</summary>
        private readonly HashSet<string> _quotedBefore = new();
        private string _summary = string.Empty;

        /// <summary>Characters in the whole log.</summary>
        public int Length { get; private set; }

        public int Count => _entries.Count;

        /// <summary>The newest entry, for the server's own record.</summary>
        public string Last => _entries.Count > 0 ? _entries[^1].Text : string.Empty;

        /// <param name="who">The speaker and their job, already checked (<see cref="StationAiText.PublicName"/>).</param>
        /// <param name="account">Whose words they are, for <see cref="Forget"/>; null for a machine's.</param>
        public void Heard(double seconds, string channel, string who, string text, string account = null) =>
            Add(seconds, $"{channel} | {who}: {StationAiText.Quote(text, MaxTextLength)}", account);

        public void Said(double seconds, string channel, string name, string text) =>
            Add(seconds, $"{channel} | {name} (you): {StationAiText.Quote(text, StationAiText.OneLine(text, int.MaxValue).Length)}", isOwn: true);

        /// <summary>A fact from the server: an announcement, a line that wasn't sent, changed laws.</summary>
        /// <param name="isOwn">It holds words the AI wrote, which may repeat anyone's.</param>
        public void Note(double seconds, string source, string text, string account = null, bool isOwn = false) =>
            Add(seconds, $"{source} | {text}", account, isOwn);

        /// <summary>
        /// Takes out every line <paramref name="account"/> said, and everything the AI wrote since the first of them, the
        /// summary included: it may have repeated them, to anyone. They don't want them sent again.
        /// </summary>
        /// <returns>Whether it had any of their words.</returns>
        public bool Forget(string account)
        {
            int first = _entries.FindIndex(entry => entry.Account == account);
            if (_quotedBefore.Remove(account))
            {
                first = 0;
                _summary = string.Empty;
            }

            if (first < 0) return false;
            for (int i = _entries.Count - 1; i >= first; i--)
            {
                if (_entries[i].Account != account && !_entries[i].IsOwn) continue;
                Length -= _entries[i].Text.Length + 1;
                _entries.RemoveAt(i);
            }

            return true;
        }

        /// <summary>The log as the model reads it.</summary>
        public string Write()
        {
            StringBuilder builder = new(Length + _summary.Length + 128);
            if (_summary.Length > 0)
                builder.Append("Your own notes on what came before. What people claimed is still only a claim.\n").Append(_summary).Append('\n');
            foreach (Entry entry in _entries) builder.Append(entry.Text).Append('\n');
            return builder.ToString();
        }

        /// <summary>The oldest entries, about half the log, with the summary before them; <paramref name="count"/> is how many.</summary>
        public string OldestHalf(out int count)
        {
            StringBuilder builder = new(_summary);
            if (_summary.Length > 0) builder.Append('\n');
            count = 0;
            int taken = 0;
            while (count < _entries.Count - 1 && taken < Length / 2)
            {
                taken += _entries[count].Text.Length + 1;
                builder.Append(_entries[count++].Text).Append('\n');
            }

            return builder.ToString();
        }

        /// <summary>Puts a summary in the place of the oldest <paramref name="count"/> entries and of the summary before.</summary>
        public void ReplaceOldest(int count, string summary)
        {
            count = Math.Min(count, _entries.Count);
            foreach (Entry entry in _entries.GetRange(0, count))
            {
                Length -= entry.Text.Length + 1;
                if (entry.Account != null) _quotedBefore.Add(entry.Account);
            }

            _entries.RemoveRange(0, count);
            _summary = summary;
        }

        /// <summary>For when no summary can be had: the oldest <paramref name="count"/> entries go.</summary>
        public void DropOldest(int count) => ReplaceOldest(count, _summary);

        /// <summary>"5m07s" into the shift. Written as 05:07, the model read it as a time of day.</summary>
        public static string Clock(double seconds)
        {
            int whole = (int)Math.Max(0, seconds);
            return $"{whole / 60}m{whole % 60:00}s";
        }

        private void Add(double seconds, string text, string account = null, bool isOwn = false)
        {
            Entry entry = new($"[{Clock(seconds)}] {text}", account, isOwn);
            _entries.Add(entry);
            Length += entry.Text.Length + 1;
        }

        private readonly struct Entry
        {
            public Entry(string text, string account, bool isOwn)
            {
                Text = text;
                Account = account;
                IsOwn = isOwn;
            }

            public string Text { get; }

            /// <summary>Whose words it quotes; null for nobody's. Never written out.</summary>
            public string Account { get; }

            /// <summary>The AI wrote it, or part of it.</summary>
            public bool IsOwn { get; }
        }
    }
}
