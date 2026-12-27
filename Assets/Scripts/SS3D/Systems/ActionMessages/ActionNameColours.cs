using System;
using System.Text;
using System.Text.RegularExpressions;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>
    /// The colours of the names in an action line: whoever acts in amber and whatever it is aimed at in cyan, both light
    /// enough to read over the feed's dark rows and apart from each other and from the line's grey. Names are
    /// player-authored, so they go in as rich text only after their angle brackets are taken out: a character called
    /// <c>&lt;size=90&gt;</c> must not restyle the row.
    /// </summary>
    public static class ActionNameColours
    {
        public const string ActorHex = "#FFC857";
        public const string TargetHex = "#6FD3F0";

        private static readonly Regex OurMarkup = new("</?(color(=#[0-9A-Fa-f]{6,8})?|i)>", RegexOptions.Compiled);
        private static readonly Regex NameSpans = new("(<color=#[0-9A-Fa-f]{6,8}>[^<]*</color>)", RegexOptions.Compiled);

        /// <summary>The acting character's name, coloured.</summary>
        public static string Actor(string name) => Wrap(name, ActorHex);

        /// <summary>The name of what the line is aimed at, coloured.</summary>
        public static string Target(string name) => Wrap(name, TargetHex);

        /// <summary>A word a player may have written, safe to put in rich text: its angle brackets are taken out.</summary>
        public static string Plain(string word) =>
            string.IsNullOrEmpty(word) ? string.Empty : word.Replace("<", string.Empty).Replace(">", string.Empty);

        /// <summary>
        /// The words between the coloured names in italics (the owner, 2026-12-05: italic for "is pointing at", names as
        /// they are): each stretch of text outside a name is wrapped from its first letter to its last, so the spaces
        /// around the names and the closing full stop stay upright. A stretch with no letter in it is left alone.
        /// </summary>
        public static string ItalicAround(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return line;
            }

            StringBuilder result = new(line.Length + 16);
            foreach (string part in NameSpans.Split(line))
            {
                int first = IndexOfWordCharacter(part, fromEnd: false);
                if (part.StartsWith("<color=", StringComparison.Ordinal) || first < 0)
                {
                    result.Append(part);
                    continue;
                }

                int last = IndexOfWordCharacter(part, fromEnd: true);
                result.Append(part, 0, first).Append("<i>").Append(part, first, last - first + 1).Append("</i>")
                    .Append(part, last + 1, part.Length - last - 1);
            }

            return result.ToString();
        }

        /// <summary>The text with the colour and italic tags this class adds taken out: the line as plain text.</summary>
        public static string Strip(string text) => string.IsNullOrEmpty(text) ? text : OurMarkup.Replace(text, string.Empty);

        private static int IndexOfWordCharacter(string text, bool fromEnd)
        {
            for (int i = 0; i < text.Length; i++)
            {
                int index = fromEnd ? text.Length - 1 - i : i;
                if (char.IsLetterOrDigit(text[index]))
                {
                    return index;
                }
            }

            return -1;
        }

        private static string Wrap(string name, string hex)
        {
            string plain = Plain(name);
            return plain.Length == 0 ? string.Empty : $"<color={hex}>{plain}</color>";
        }
    }
}
