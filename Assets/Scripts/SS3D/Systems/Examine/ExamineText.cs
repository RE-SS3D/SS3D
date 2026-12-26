using System;
using SS3D.Localization;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Examine-table lookup that falls back to the English template, formatted with the same
    /// arguments, when the key is missing or the table has not loaded (EditMode, early frames).
    /// </summary>
    public static class ExamineText
    {
        private const string MissingPrefix = "[MISSING:";

        /// <summary>The share of its capacity below which a charge or a tank reads as low (examine.md §3).</summary>
        public const float LowFraction = 0.25f;

        private const string AmountTag = "<k=" + ExamineKeywordFormatter.Amount + ">";
        private const string LowTag = "<k=" + ExamineKeywordFormatter.Warn + ">";

        /// <summary><see cref="Get"/> for a line with an <c>amount</c> in it, which turns to the warning colour when <paramref name="isLow"/>.</summary>
        public static string GetAmount(string key, string englishTemplate, bool isLow, params object[] arguments)
        {
            string line = Get(key, englishTemplate, arguments);
            return isLow && line != null ? line.Replace(AmountTag, LowTag) : line;
        }

        /// <summary>An amount written straight into a line, in the warning colour when <paramref name="isLow"/>.</summary>
        public static string TagAmount(string amount, bool isLow) => (isLow ? LowTag : AmountTag) + amount + "</k>";

        /// <summary>Whether <paramref name="amount"/> of <paramref name="capacity"/> is empty or low.</summary>
        public static bool IsLow(float amount, float capacity) => amount <= 0f || amount < capacity * LowFraction;

        public static string Get(string key, string englishTemplate, params object[] arguments)
        {
            object[] args = arguments != null && arguments.Length > 0 ? arguments : null;
            string fallback = args == null || string.IsNullOrEmpty(englishTemplate)
                ? englishTemplate
                : string.Format(englishTemplate, args);

            string result = LocalizedTextService.GetFormattedString(
                ExamineCanonicalKeyGenerator.ExamineTableName, key, args, fallback);

            if (!string.IsNullOrEmpty(fallback)
                && (string.IsNullOrEmpty(result) || result.StartsWith(MissingPrefix, StringComparison.Ordinal)))
            {
                return fallback;
            }

            return result;
        }
    }
}
