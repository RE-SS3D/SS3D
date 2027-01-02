using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>Makes text safe to put in the log, and cuts the AI's lines to fit the radio.</summary>
    public static class StationAiText
    {
        /// <summary>What the AI hears someone called when the only name they have is their account's, which never leaves the server.</summary>
        public const string Unnamed = "Someone unnamed";

        /// <summary>
        /// One line, no control or invisible formatting characters, runs of spaces closed up, cut to
        /// <paramref name="maxLength"/>. Nobody can fake a second log entry with a line break.
        /// </summary>
        public static string OneLine(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            StringBuilder builder = new(Math.Min(text.Length, maxLength));
            foreach (char raw in text)
            {
                UnicodeCategory category = char.GetUnicodeCategory(raw);
                if (category == UnicodeCategory.Format) continue;
                char c = char.IsControl(raw) || char.IsWhiteSpace(raw) ? ' ' : raw;
                if (c == ' ' && (builder.Length == 0 || builder[^1] == ' ')) continue;
                if (builder.Length >= maxLength) break;
                builder.Append(c);
            }

            return builder.ToString().TrimEnd();
        }

        /// <summary>As someone said it, in quotes that they can't close.</summary>
        public static string Quote(string text, int maxLength) =>
            "\"" + OneLine(text, maxLength).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        /// <summary>
        /// The name to give the model. A character without a name goes by its account name, and character names always
        /// have two words (<c>CharacterNameRules</c>), so one word, or the account's own name, isn't passed on.
        /// </summary>
        public static string PublicName(string name, string account)
        {
            string clean = OneLine(name, 64);
            return clean.IndexOf(' ') < 0 || string.Equals(clean, account, StringComparison.OrdinalIgnoreCase) ? Unnamed : clean;
        }

        /// <summary>
        /// Cuts a long line, such as the AI reading out its laws, into radio messages of at most
        /// <paramref name="maxLength"/>, between sentences where it can. Null when it needs more than
        /// <paramref name="maxParts"/>.
        /// </summary>
        public static List<string> Split(string text, int maxLength, int maxParts)
        {
            List<string> parts = new();
            string rest = text.Trim();
            while (rest.Length > maxLength)
            {
                if (parts.Count + 1 >= maxParts) return null;
                int cut = CutBefore(rest, maxLength);
                parts.Add(rest.Substring(0, cut).TrimEnd());
                rest = rest.Substring(cut).TrimStart();
            }

            if (rest.Length > 0) parts.Add(rest);
            return parts;
        }

        private static int CutBefore(string text, int maxLength)
        {
            int word = -1;
            for (int i = maxLength; i > 0; i--)
            {
                if (text[i] != ' ') continue;
                if (text[i - 1] is '.' or '!' or '?' && i > maxLength / 3) return i;
                if (word < 0) word = i;
            }

            return word > 0 ? word : maxLength;
        }

        /// <summary>How long something lasts, in the words a person would use.</summary>
        public static string Lasting(double minutes) =>
            minutes < 1.5 ? "about a minute" : minutes > 120 ? "hours" : string.Format(CultureInfo.InvariantCulture, "about {0:0} minutes", minutes);

        /// <summary>The first few of a list, and how many more there are: in a blackout the whole of it would bury the rest.</summary>
        public static string Some(IReadOnlyList<string> all, int most = 10) =>
            all.Count <= most ? string.Join("; ", all) : string.Join("; ", all.Take(most - 1)) + $"; and {all.Count - most + 1} more";
    }
}
