namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>Why an emote doesn't go out. The server sends its own to the player who tried; the last two never leave the client.</summary>
    public enum EmoteRefusal : byte
    {
        None = 0,

        /// <summary>Dead, unconscious or in cardiac arrest.</summary>
        Unconscious = 1,

        /// <summary>In critical, where only a gasp comes out.</summary>
        Critical = 2,

        /// <summary>It needs hands, and they are cuffed or held.</summary>
        HandsBound = 3,

        /// <summary>It needs hands, and the body has none.</summary>
        NoHands = 4,

        TooSoon = 5,

        /// <summary>No emote by that word.</summary>
        Unknown = 6,

        /// <summary>More than one word after the star.</summary>
        ManyWords = 7,
    }
}
