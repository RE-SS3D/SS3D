using SS3D.Systems.Assembly;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// Forwarding aliases to <see cref="AssemblyNames"/> for construction rules and examine lookups.
    /// </summary>
    public static class ConstructionNames
    {
        // Tile objects
        public const string Plenum = AssemblyNames.Plenum;
        public const string FloorTurf = AssemblyNames.FloorTurf;
        public const string ReinforcedFloor = AssemblyNames.ReinforcedFloor;
        public const string Girder = AssemblyNames.Girder;
        public const string GirderPlated = AssemblyNames.GirderPlated;
        public const string Wall = AssemblyNames.Wall;
        public const string Window = AssemblyNames.Window;
        public const string AssemblyFrame = AssemblyNames.AssemblyFrame;

        // Items
        public const string SteelSheetItem = AssemblyNames.SteelSheet;
        public const string GlassSheetItem = AssemblyNames.GlassSheet;
        public const string FloorTileItem = AssemblyNames.FloorTileItem;
        public const string SteelRodItem = AssemblyNames.SteelRod;
        public const string WelderItem = AssemblyNames.WelderItem;
        public const string CrowbarItem = AssemblyNames.CrowbarItem;
    }
}
