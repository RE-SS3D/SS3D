namespace SS3D.Systems.Navigation
{
    /// <summary>How a mover gets about, which decides the tiles it can use (npcs.md §4).</summary>
    public enum NavMode
    {
        /// <summary>Flies or swims: crosses floor, open doors and space, never walls or closed doors (space carp).</summary>
        Flyer = 0,

        /// <summary>
        /// Needs a floor under it, and goes round solid furniture (<c>TileOccupancy.BlocksWalker</c>): Ian, rats. Never
        /// through space or an empty window frame.
        /// </summary>
        Walker = 1,

        /// <summary>
        /// As a walker, but it fills its tile: it goes round tables and seats too (<c>TileOccupancy.BlocksRoller</c>), and
        /// over only what lies flat on the floor. A MULEbot.
        /// </summary>
        Roller = 2,
    }
}
