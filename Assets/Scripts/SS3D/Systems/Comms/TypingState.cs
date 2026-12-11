namespace SS3D.Systems.Comms
{
    /// <summary>
    /// What the others see over the head of someone writing a line (comms.md §5). It goes over the network as one byte, so
    /// keep the numbers; the server takes only the values named here.
    /// </summary>
    public enum TypingState : byte
    {
        None = 0,

        /// <summary>Writing a line that will appear over their head.</summary>
        Typing = 1,

        /// <summary>The compose box is open, but nothing has been typed for a while.</summary>
        Paused = 2,

        /// <summary>Writing to a radio channel or an announcement: no bubble will follow.</summary>
        RadioTyping = 3,

        RadioPaused = 4,
    }
}
