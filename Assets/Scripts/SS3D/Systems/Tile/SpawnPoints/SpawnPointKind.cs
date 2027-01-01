namespace SS3D.Systems.Tile.SpawnPoints
{
    /// <summary>
    /// What an authored map marker is: a crew job, antagonist or creature spawn, a patrol or delivery beacon, an evac dock or a cargo dock.
    /// </summary>
    public enum SpawnPointKind : byte
    {
        Job = 0,
        Antagonist = 1,
        /// <summary>A server-run creature (npcs.md), which the marker itself brings to life.</summary>
        Creature = 2,
        /// <summary>A stop on a bot's patrol (bots.md §3, /tg/ <c>navbeacon</c>). Nothing spawns there.</summary>
        PatrolBeacon = 3,
        /// <summary>The airlock the emergency shuttle docks at (round-end.md §2); it faces out of the station. Nothing spawns there.</summary>
        EvacDock = 4,
        /// <summary>A place MULEbots deliver to (bots.md, /tg/ <c>navbeacon</c> with <c>delivery</c>); it faces where the load is put down.</summary>
        DeliveryBeacon = 5,
        /// <summary>The airlock the cargo shuttle docks at (cargo.md §2); it faces out of the station. Nothing spawns there.</summary>
        CargoDock = 6,
    }
}
