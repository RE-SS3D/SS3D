using System.Text;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// /tg/'s drunk speech (<c>/datum/status_effect/speech/slurring/drunk</c>, <c>slurring_drunk_text.json</c>): letters slide into
    /// others, some double, and hiccups and burps break in, all more often the drunker. Pure, so tests can seed it.
    /// </summary>
    public static class SpeechSlur
    {
        /// <summary>
        /// Slurs <paramref name="text"/> for a speaker this <paramref name="drunk"/> (/tg/'s scale), kept within
        /// <paramref name="maxLength"/>. <paramref name="roll"/> returns 0–1 (defaults to Unity's Random).
        /// </summary>
        public static string Apply(string text, float drunk, int maxLength, System.Func<float> roll = null)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text;
            }

            roll ??= () => Random.value;
            float common = Mathf.Clamp((drunk * 0.8f) - 16f, 4f, 50f) / 100f;
            float uncommon = Mathf.Clamp((drunk * 0.3f) - 10f, 0f, 12f) / 100f;
            float doubled = Mathf.Clamp((drunk * 0.8f) - 8f, 2f, 50f) / 100f;
            var slurred = new StringBuilder(text.Length * 2);
            for (int i = 0; i < text.Length; i++)
            {
                char letter = text[i];
                bool startsWord = i == 0 || char.IsWhiteSpace(text[i - 1]);
                if (Slide(letter) is string slid && roll() < common)
                {
                    slurred.Append(char.IsUpper(letter) ? char.ToUpperInvariant(slid[0]) + slid.Substring(1) : slid);
                }
                else if (Noise(letter) is string noise && roll() < uncommon)
                {
                    slurred.Append(noise);
                }
                else
                {
                    slurred.Append(letter);
                    if (!startsWord && char.IsLetter(letter) && roll() < doubled)
                    {
                        slurred.Append(letter, roll() < 0.5f ? 1 : 2);
                    }
                }
            }

            return slurred.Length > maxLength ? slurred.ToString(0, maxLength) : slurred.ToString();
        }

        private static string Slide(char letter) => char.ToLowerInvariant(letter) switch
        {
            'o' => "u",
            's' => "ch",
            'a' => "ah",
            'u' => "oo",
            'c' => "k",
            _ => null,
        };

        private static string Noise(char letter) => letter switch
        {
            ' ' => "...huuuhhh...",
            '.' => "... *BURP*.",
            ',' => ", *hic* ",
            _ => null,
        };
    }
}
