using System.Text.RegularExpressions;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// A port of /tg/'s stutter (<c>/datum/status_effect/speech/stutter</c>): most words get their first sound
    /// repeated ("p-p-power"), now and then three or four times. Pure, so tests can seed it.
    /// </summary>
    public static class SpeechStutter
    {
        /// <summary>/tg/ stutter_prob: the chance a word stutters at all.</summary>
        public const float WordChance = 0.75f;

        // /tg/'s regex: any leading punctuation, then the sound to repeat (a consonant digraph like "th", "qu", or one
        // letter that isn't a vowel, "h" or a digit... /tg/ lets vowels through on the single-letter branch), then the rest.
        private static readonly Regex Word = new(@"^([\s""'()\[\]{}.!?,:;_`~-]*\b)([^aeoiuh\d]h|qu|[^\d])(.*)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Stutters <paramref name="text"/>. <paramref name="roll"/> returns 0–1 (defaults to Unity's Random).</summary>
        public static string Apply(string text, System.Func<float> roll = null)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            roll ??= () => UnityEngine.Random.value;
            string[] words = text.Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                if (roll() >= WordChance)
                {
                    continue;
                }

                Match match = Word.Match(words[i]);
                if (match.Success)
                {
                    words[i] = match.Groups[1].Value + Repeat(match.Groups[2].Value, roll) + match.Groups[3].Value;
                }
            }

            return string.Join(" ", words);
        }

        /// <summary>/tg/ stutter_char: 10% four times, else 20% three times, else 90% twice, else as it was.</summary>
        private static string Repeat(string sound, System.Func<float> roll)
        {
            if (roll() < 0.1f)
            {
                return $"{sound}-{sound}-{sound}-{sound}";
            }

            if (roll() < 0.2f)
            {
                return $"{sound}-{sound}-{sound}";
            }

            if (roll() < 0.9f)
            {
                return $"{sound}-{sound}";
            }

            return sound;
        }
    }
}
