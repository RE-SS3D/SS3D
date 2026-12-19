namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// What an authored map marker is: a crew job, antagonist or creature spawn, or a patrol beacon.
    /// </summary>
    public enum SpawnPointKind : byte
    {
        Job = 0,
        Antagonist = 1,
        /// <summary>A server-run creature (npcs.md), which the marker itself brings to life.</summary>
        Creature = 2,
        /// <summary>A stop on a bot's patrol (bots.md §3, /tg/ <c>navbeacon</c>). Nothing spawns there.</summary>
        PatrolBeacon = 3,
    }
}
