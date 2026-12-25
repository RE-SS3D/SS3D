using System.Collections.Generic;
using System.Text;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Turns examine keyword markup into UI Toolkit rich text (examine.md §3). Localized strings wrap a
    /// word in <c>&lt;k=good&gt;</c>, <c>&lt;k=warn&gt;</c>, <c>&lt;k=danger&gt;</c> or
    /// <c>&lt;k=dept:&lt;id&gt;&gt;</c>, or a kind of fact (<c>amount</c>, <c>size:</c>, <c>temp:</c>, <c>colour:</c>), and close it with <c>&lt;/k&gt;</c>. A known tag becomes a
    /// <c>&lt;color&gt;</c> span; an unknown or malformed one is dropped and the word stays plain, so the
    /// word always carries the meaning on its own. Other rich-text tags pass through untouched.
    /// </summary>
    public static class ExamineKeywordFormatter
    {
        public const string Good = "good";
        public const string Warn = "warn";
        public const string Danger = "danger";
        public const string DepartmentPrefix = "dept:";

        /// <summary>How much of something there is: a count, a share, a reading.</summary>
        public const string Amount = "amount";

        /// <summary>A liquid's colour, written in it: <c>colour:</c> and the last part of its string-table key.</summary>
        public const string ColourPrefix = "colour:";

        private const string OpenPrefix = "<k=";
        private const string Close = "</k>";

        // Mirrors --ui-ok, --ui-warn and --ui-danger in ui-tokens.uss. Rich text cannot read USS
        // variables; ExamineKeywordFormatterTests fails if these drift from the token file.
        public const string GoodColor = "#5cd67a";
        public const string WarnColor = "#ffbc40";
        public const string DangerColor = "#f2584a";

        /// <summary>
        /// The tags that name what a word is rather than how good it is (examine.md §3), with the colours of
        /// ui-tokens.uss, except the two browns, which have no token.
        /// </summary>
        private static readonly Dictionary<string, string> KindColors = new()
        {
            [Amount] = "#56b2ff", // --ui-info

            ["size:tiny"] = "#60ccec", // --ui-cat-atmos
            ["size:small"] = "#48cebe", // --ui-code-teal
            ["size:normal"] = "#f2f2f0", // --ui-text
            ["size:bulky"] = "#f09e5a", // --ui-cat-trade
            ["size:huge"] = "#ba80f0", // --ui-code-violet

            ["temp:frozen"] = "#8ea0ff", // --ui-cat-access
            ["temp:cold"] = "#56b2ff", // --ui-info
            ["temp:cool"] = "#78c4ec", // --ui-cat-upper
            ["temp:warm"] = "#ecc454", // --ui-code-amber
            ["temp:hot"] = "#f09e5a", // --ui-cat-trade

            ["colour:clear"] = "#f2f2f0", // --ui-text
            ["colour:murky"] = "#a89478",
            ["colour:brown"] = "#b5804c",
            ["colour:red"] = "#eb6252", // --ui-tool-delete
            ["colour:orange"] = "#f09e5a", // --ui-cat-trade
            ["colour:yellow"] = "#ffcc3c", // --ui-cat-power
            ["colour:green"] = "#5cd67a", // --ui-ok
            ["colour:blue"] = "#56b2ff", // --ui-info
            ["colour:purple"] = "#ba80f0", // --ui-code-violet

            [DepartmentPrefix + "command"] = "#70a0ff", // --ui-dept-*, as in the lobby
            [DepartmentPrefix + "security"] = "#ff6888",
            [DepartmentPrefix + "engineering"] = "#ffcc3c",
            [DepartmentPrefix + "medical"] = "#38d6de",
            [DepartmentPrefix + "science"] = "#be7cff",
            [DepartmentPrefix + "cargo"] = "#de9c60",
            [DepartmentPrefix + "service"] = "#68e088",
            [DepartmentPrefix + "civilian"] = "#e2dac6",
        };

        /// <summary>True if <paramref name="tag"/> is a tag the formatter knows (dept tags with any id).</summary>
        public static bool IsKnownTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }

            return tag == Good
                || tag == Warn
                || tag == Danger
                || KindColors.ContainsKey(tag)
                || (tag.StartsWith(DepartmentPrefix) && tag.Length > DepartmentPrefix.Length);
        }

        /// <summary>Every tag name in <paramref name="text"/>, in order, for audits.</summary>
        public static IEnumerable<string> EnumerateTags(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                yield break;
            }

            int index = 0;
            while ((index = text.IndexOf(OpenPrefix, index, System.StringComparison.Ordinal)) >= 0)
            {
                int end = text.IndexOf('>', index + OpenPrefix.Length);
                if (end < 0)
                {
                    yield break;
                }

                yield return text.Substring(index + OpenPrefix.Length, end - index - OpenPrefix.Length);
                index = end + 1;
            }
        }

        /// <summary>Markup → rich text with colour spans.</summary>
        public static string Format(string text) => Rewrite(text, colorize: true);

        /// <summary>Markup → plain text with keyword tags removed (for logs and tests).</summary>
        public static string StripTags(string text) => Rewrite(text, colorize: false);

        private static string Rewrite(string text, bool colorize)
        {
            if (string.IsNullOrEmpty(text)
                || (text.IndexOf(OpenPrefix, System.StringComparison.Ordinal) < 0
                    && text.IndexOf(Close, System.StringComparison.Ordinal) < 0))
            {
                return text ?? string.Empty;
            }

            StringBuilder builder = new(text.Length + 32);
            // One entry per open tag: whether it emitted a <color> span that its close must end.
            Stack<bool> open = new();
            int i = 0;
            while (i < text.Length)
            {
                if (string.CompareOrdinal(text, i, OpenPrefix, 0, OpenPrefix.Length) == 0)
                {
                    int end = text.IndexOf('>', i + OpenPrefix.Length);
                    if (end > 0)
                    {
                        string tag = text.Substring(i + OpenPrefix.Length, end - i - OpenPrefix.Length);
                        string color = colorize ? ResolveColor(tag) : null;
                        if (color != null)
                        {
                            builder.Append("<color=").Append(color).Append('>');
                        }

                        open.Push(color != null);
                        i = end + 1;
                        continue;
                    }
                }

                if (string.CompareOrdinal(text, i, Close, 0, Close.Length) == 0)
                {
                    if (open.Count > 0 && open.Pop())
                    {
                        builder.Append("</color>");
                    }

                    i += Close.Length;
                    continue;
                }

                builder.Append(text[i]);
                i++;
            }

            while (open.Count > 0)
            {
                if (open.Pop())
                {
                    builder.Append("</color>");
                }
            }

            return builder.ToString();
        }

        private static string ResolveColor(string tag)
        {
            switch (tag)
            {
                case Good:
                    return GoodColor;
                case Warn:
                    return WarnColor;
                case Danger:
                    return DangerColor;
            }

            return tag != null && KindColors.TryGetValue(tag, out string color) ? color : null;
        }
    }
}
