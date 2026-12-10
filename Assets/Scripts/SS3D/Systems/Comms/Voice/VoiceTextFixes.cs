using System.Text.RegularExpressions;

namespace SS3D.Systems.Comms.Voice
{
    /// <summary>Puts the game's spelling back into words the speech model always hears as everyday ones.</summary>
    public static class VoiceTextFixes
    {
        /// <summary>The longest chat line: the server cuts anything past it.</summary>
        public const int MaxLength = 256;

        private static readonly (Regex Heard, string Meant)[] Fixes =
        {
            (Word("cind(?:y|ie)"), "syndie"),
            (Word("telecoms"), "telecomms"),
            (Word("sent ?com|cent ?com"), "CentComm"),
            (Word("med ?bay|met bay"), "medbay"),
            (Word("disc"), "disk"),
        };

        public static string Apply(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            foreach ((Regex heard, string meant) in Fixes) text = heard.Replace(text, meant);

            return Fit(text.Trim());
        }

        /// <summary>Ends an over-long line at a whole word, with an ellipsis so the player sees it was cut.</summary>
        private static string Fit(string text)
        {
            if (text.Length <= MaxLength) return text;

            int end = text.LastIndexOf(' ', MaxLength - 1);
            return text.Substring(0, end > 0 ? end : MaxLength - 1).TrimEnd(' ', ',', '.') + "…";
        }

        private static Regex Word(string pattern) => new($@"\b(?:{pattern})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
