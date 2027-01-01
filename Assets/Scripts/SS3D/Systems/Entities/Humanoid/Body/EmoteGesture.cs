namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>What a body does with itself for an emote (<see cref="HumanoidEmoteGesture"/>). Never sent: the emote is.</summary>
    public enum EmoteGesture : byte
    {
        None = 0,
        Wave = 1,
        Salute = 2,
        Clap = 3,
        Bow = 4,
        Nod = 5,
        Shake = 6,
        Shrug = 7,
    }
}
