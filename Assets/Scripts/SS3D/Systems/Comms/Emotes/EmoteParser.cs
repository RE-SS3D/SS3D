using System;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>What a line starting with a star turned out to be.</summary>
    public enum EmoteDraft : byte
    {
        /// <summary>No star: an ordinary line.</summary>
        NotAnEmote,
        Emote,

        /// <summary><c>*help</c>, or a star alone: the player wants to see them all.</summary>
        Help,
        UnknownWord,
        ManyWords,
    }

    /// <summary>Reads <c>*wave</c> out of the compose box (/tg/'s <c>check_emote</c>). A closing star, as in <c>*wave*</c>, is fine.</summary>
    public static class EmoteParser
    {
        public const string HelpWord = "help";

        private const char Star = '*';

        /// <summary>The line is an emote, whether or not there is one by that word, so it is never said aloud.</summary>
        public static bool IsEmote(string text) => text != null && text.TrimStart().StartsWith(Star);

        /// <param name="text">The line, after any slash word that chose its channel.</param>
        /// <param name="emote">The emote it names, or null.</param>
        /// <param name="word">The word after the star, as typed.</param>
        public static EmoteDraft Parse(string text, out EmoteDefinition emote, out string word)
        {
            emote = null;
            word = string.Empty;
            if (!IsEmote(text))
            {
                return EmoteDraft.NotAnEmote;
            }

            word = text.Trim().Trim(Star).Trim();
            if (word.Length == 0 || string.Equals(word, HelpWord, StringComparison.OrdinalIgnoreCase))
            {
                return EmoteDraft.Help;
            }

            foreach (char each in word)
            {
                if (char.IsWhiteSpace(each))
                {
                    return EmoteDraft.ManyWords;
                }
            }

            return EmoteTable.TryFind(word, out emote) ? EmoteDraft.Emote : EmoteDraft.UnknownWord;
        }
    }
}
