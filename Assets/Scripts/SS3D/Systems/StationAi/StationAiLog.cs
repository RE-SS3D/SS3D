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

        private readonly List<string> _entries = new();
        /// <summary>The account each entry quotes, beside <see cref="_entries"/>; null for none. Never written out.</summary>
        private readonly List<string> _quoted = new();
        private readonly HashSet<string> _quotedInSummary = new();
        private string _summary = string.Empty;

        /// <summary>Characters in the whole log.</summary>
        public int Length { get; private set; }

        public int Count => _entries.Count;

        /// <summary>The newest entry, for the server's own record.</summary>
        public string Last => _entries.Count > 0 ? _entries[^1] : string.Empty;

        /// <param name="who">The speaker and their job, already checked (<see cref="StationAiText.PublicName"/>).</param>
        /// <param name="account">Whose words they are, for <see cref="Forget"/>; null for a machine's.</param>
        public void Heard(double seconds, string channel, string who, string text, string account = null) =>
            Add(seconds, $"{channel} | {who}: {StationAiText.Quote(text, MaxTextLength)}", account);

        public void Said(double seconds, string channel, string name, string text) =>
            Add(seconds, $"{channel} | {name} (you): {StationAiText.Quote(text, StationAiText.OneLine(text, int.MaxValue).Length)}");

        /// <summary>A fact from the server: an announcement, a line that wasn't sent, changed laws.</summary>
        public void Note(double seconds, string source, string text, string account = null) => Add(seconds, $"{source} | {text}", account);

        /// <summary>Takes out every line <paramref name="account"/> said, and the summary if it covers any: they don't want them sent again.</summary>
        public void Forget(string account)
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (_quoted[i] != account) continue;
                Length -= _entries[i].Length + 1;
                _entries.RemoveAt(i);
                _quoted.RemoveAt(i);
            }

            if (!_quotedInSummary.Contains(account)) return;
            _quotedInSummary.Clear();
            _summary = string.Empty;
        }

        /// <summary>The log as the model reads it.</summary>
        public string Write()
        {
            StringBuilder builder = new(Length + _summary.Length + 128);
            if (_summary.Length > 0)
                builder.Append("Your own notes on what came before. What people claimed is still only a claim.\n").Append(_summary).Append('\n');
            foreach (string entry in _entries) builder.Append(entry).Append('\n');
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
                taken += _entries[count].Length + 1;
                builder.Append(_entries[count++]).Append('\n');
            }

            return builder.ToString();
        }

        /// <summary>Puts a summary in the place of the oldest <paramref name="count"/> entries and of the summary before.</summary>
        public void ReplaceOldest(int count, string summary)
        {
            count = Math.Min(count, _entries.Count);
            for (int i = 0; i < count; i++) Length -= _entries[i].Length + 1;
            foreach (string account in _quoted.GetRange(0, count))
                if (account != null) _quotedInSummary.Add(account);
            _entries.RemoveRange(0, count);
            _quoted.RemoveRange(0, count);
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

        private void Add(double seconds, string text, string account = null)
        {
            string entry = $"[{Clock(seconds)}] {text}";
            _entries.Add(entry);
            _quoted.Add(account);
            Length += entry.Length + 1;
        }
    }
}
