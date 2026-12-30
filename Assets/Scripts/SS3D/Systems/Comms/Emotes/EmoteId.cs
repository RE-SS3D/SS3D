namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>An emote as it crosses the network. The numbers are fixed: add at the end, never reuse one.</summary>
    public enum EmoteId : byte
    {
        None = 0,
        Wave = 1,
        Salute = 2,
        Bow = 3,
        Clap = 4,
        Nod = 5,
        Shake = 6,
        Shrug = 7,
        Smile = 8,
        Frown = 9,
        Laugh = 10,
        Sigh = 11,
        Cough = 12,
        Burp = 13,
        Gasp = 14,
        Groan = 15,
        Scream = 16,
    }
}
