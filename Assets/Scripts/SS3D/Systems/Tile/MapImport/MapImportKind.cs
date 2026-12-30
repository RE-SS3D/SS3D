namespace SS3D.Systems.Tile.MapImport
{
    public enum MapImportKind
    {
        Skip = 0,
        Floor = 1,
        Wall = 2,
        Window = 3,
        Door = 4,
        Cable = 5,
        Pipe = 6,
        Disposal = 7,
        DisposalTerminal = 8,
        Vent = 9,
        Scrubber = 10,
        Apc = 11,
        Light = 12,
        Lattice = 13,
        Table = 14,
        Smes = 15,

        /// <summary>Anything else that stands on the floor (<c>FurnitureBase</c>): lockers, chairs, machines.</summary>
        Furniture = 16,

        /// <summary>Shares the tile with the furniture on it, on a layer of its own: firelocks, glass panes, tabletop machines.</summary>
        Overlay = 17,

        /// <summary>Hangs on the wall the atom faces: alarms, switches, posters.</summary>
        WallMount = 18,

        /// <summary>A loose item, on the table or the floor.</summary>
        Item = 19,

        /// <summary>A job's spawn marker; <c>so</c> names the role.</summary>
        SpawnPoint = 20,
    }
}
