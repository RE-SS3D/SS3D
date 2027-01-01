using System.Globalization;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// The words of emotes: English here, a translation from the examine table when it has the key. The keys are not in the
    /// table yet, so every line is the English one.
    /// </summary>
    public static class EmoteText
    {
        private const string KeyPrefix = "emote.";

        /// <summary>What others read after the name: "waves."</summary>
        public static string Line(EmoteDefinition emote) => ExamineText.Get(KeyPrefix + emote.Word, emote.Line);

        /// <summary>The name of whoever is only heard.</summary>
        public static string Someone() => ExamineText.Get(KeyPrefix + "someone", "Someone");

        /// <summary>The petal of one emote: its word, since that is what a player can type.</summary>
        public static string Petal(EmoteDefinition emote) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(emote.Word);

        public static string Group(EmoteGroup group) => group.ToString();

        /// <summary>Why nothing went out, for the player who tried. <paramref name="word"/> is what they typed, for an unknown one.</summary>
        public static string Refusal(EmoteRefusal refusal, string word = null) => refusal switch
        {
            EmoteRefusal.Unconscious => ExamineText.Get(KeyPrefix + "refused_unconscious", "You can't do that while unconscious."),
            EmoteRefusal.Critical => ExamineText.Get(KeyPrefix + "refused_critical", "You are too badly hurt to do that."),
            EmoteRefusal.HandsBound => ExamineText.Get(KeyPrefix + "refused_hands_bound", "Your hands aren't free."),
            EmoteRefusal.NoHands => ExamineText.Get(KeyPrefix + "refused_no_hands", "You have no hands to do that with."),
            EmoteRefusal.TooSoon => ExamineText.Get(KeyPrefix + "refused_too_soon", "Give it a moment first."),
            EmoteRefusal.Unknown => ExamineText.Get(KeyPrefix + "refused_unknown", "There is no emote *{0}. Type *help to see them all.", word),
            EmoteRefusal.ManyWords => ExamineText.Get(KeyPrefix + "refused_many_words", "An emote is one word, like *wave."),
            _ => string.Empty,
        };
    }
}
