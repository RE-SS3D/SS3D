namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// Whether a spawn marker is tagged to a crew job, an antagonist category or a creature.
    /// </summary>
    public enum SpawnPointKind : byte
    {
        Job = 0,
        Antagonist = 1,
        /// <summary>A server-run creature (npcs.md), which the marker itself brings to life.</summary>
        Creature = 2,
    }
}
