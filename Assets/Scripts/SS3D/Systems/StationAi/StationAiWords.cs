using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// The words the AI never says, whatever it is talked into: a list that ships with the game
    /// (<c>Resources/StationAi/BlockedWords.txt</c>) and a server owner's own (<c>Config/station-ai-blocked-words.txt</c>).
    /// Whole words only, so a harmless word that holds one passes; plurals, accents and digits for letters are seen through.
    /// </summary>
    public sealed class StationAiWords
    {
        public const string FileName = "station-ai-blocked-words.txt";

        private readonly HashSet<string> _blocked = new();

        /// <param name="lines">One word a line; a line that starts with # is a remark.</param>
        public StationAiWords(IEnumerable<string> lines)
        {
            foreach (string line in lines)
            {
                if (line.TrimStart().StartsWith("#", StringComparison.Ordinal)) continue;
                foreach (string word in Words(line)) _blocked.Add(word);
            }
        }

        public bool Allows(string text)
        {
            foreach (string word in Words(text))
            {
                if (_blocked.Contains(word)) return false;
                // Only after a hiss does a plural take "es": "spices" isn't the plural of a slur.
                if (word.Length > 3 && word.EndsWith("es", StringComparison.Ordinal) && "sxzh".IndexOf(word[^3]) >= 0
                    && _blocked.Contains(word.Substring(0, word.Length - 2))) return false;
                if (word.EndsWith("s", StringComparison.Ordinal) && _blocked.Contains(word.Substring(0, word.Length - 1))) return false;
            }

            return true;
        }

        private static IEnumerable<string> Words(string text)
        {
            StringBuilder word = new();
            foreach (char c in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
            {
                if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                char plain = c switch
                {
                    '0' => 'o',
                    '1' or '!' => 'i',
                    '3' => 'e',
                    '4' or '@' => 'a',
                    '5' or '$' => 's',
                    '7' => 't',
                    _ => char.ToLowerInvariant(c),
                };
                if (char.IsLetter(plain))
                {
                    // "Ow!" isn't "owi": a mark only stands for a letter inside a word.
                    word.Append(c == '!' ? '!' : plain);
                    continue;
                }

                if (word.Length > 0) yield return Finish(word);
            }

            if (word.Length > 0) yield return Finish(word);
        }

        private static string Finish(StringBuilder word)
        {
            string result = word.ToString().Trim('!').Replace('!', 'i');
            word.Clear();
            return result;
        }
    }
}
