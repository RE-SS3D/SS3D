namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// Which panel shell a dual-grid wall's quarter wears on one of its faces (<see cref="DualGridWallKit"/> panels). The
    /// wall panelling gameplay (<c>WallPanels</c>) maps its kinds here: every metal shade to <see cref="Steel"/>, wood to
    /// <see cref="Wood"/>. Two bits each in a panel key (<see cref="DualGridPanelKey"/>).
    /// </summary>
    public enum DualGridPanelStyle : byte
    {
        None = 0,
        Steel = 1,
        Wood = 2,
    }

    /// <summary>
    /// A dual-grid wall's panels: for each corner quarter (corner 0 lowest, 4 bits each), the style on the half that faces
    /// the quarter's north (low 2 bits) and east side (high 2 bits).
    /// </summary>
    public static class DualGridPanelKey
    {
        public static ushort With(ushort key, int corner, DualGridPanelStyle north, DualGridPanelStyle east) =>
            (ushort)(key | (((int)north | ((int)east << 2)) << (4 * corner)));

        public static DualGridPanelStyle North(ushort key, int corner) => (DualGridPanelStyle)((key >> (4 * corner)) & 0x3);

        public static DualGridPanelStyle East(ushort key, int corner) => (DualGridPanelStyle)((key >> ((4 * corner) + 2)) & 0x3);
    }
}
