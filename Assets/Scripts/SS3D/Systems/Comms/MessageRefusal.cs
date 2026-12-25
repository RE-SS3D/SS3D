namespace SS3D.Systems.Comms
{
    /// <summary>Why the last message didn't go.</summary>
    public enum MessageRefusal : byte
    {
        None = 0,
        NoSignal = 1,

        /// <summary>No device with that person's card has a signal.</summary>
        NotReached = 2,

        /// <summary>The one before it was sent under a second ago.</summary>
        TooSoon = 3,
    }
}
