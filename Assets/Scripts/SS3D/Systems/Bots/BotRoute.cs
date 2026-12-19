namespace SS3D.Systems.Bots
{
    /// <summary>Whether a bot can get somewhere.</summary>
    public enum BotRoute : byte
    {
        Open = 0,
        None = 1,

        /// <summary>No path search was left this think; ask again at the next one.</summary>
        NotYet = 2,
    }
}
