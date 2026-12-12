namespace SS3D.Systems.Navigation
{
    /// <summary>How a mover gets about, which decides the tiles it can use (npcs.md §4).</summary>
    public enum NavMode
    {
        /// <summary>Flies or swims: crosses floor, open doors and space, never walls or closed doors (space carp).</summary>
        Flyer = 0,

        /// <summary>Needs a floor under it as well. Defined for later walking NPCs; nothing uses it yet.</summary>
        Walker = 1,
    }
}
