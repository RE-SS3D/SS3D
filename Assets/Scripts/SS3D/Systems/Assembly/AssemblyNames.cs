using SS3D.Systems.Construction;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Catalog names (<c>GenericObjectSo.NameString</c>) used by assembly recipes so code compiles
    /// before asset codegen runs.
    /// </summary>
    public static class AssemblyNames
    {
        // Tile / machine objects
        public const string AssemblyFrame = ConstructionNames.AssemblyFrame;
        public const string PowerCellCharger = "PowerCellCharger";
        public const string Microwave = "Microwave";

        // Circuit boards
        public const string CellChargerBoard = "CircuitBoardCellCharger";
        public const string MicrowaveBoard = "CircuitBoardMicrowave";

        // Parts and materials
        public const string ElectricalCable = "ElectricalCable";
        public const string GlassSheet = ConstructionNames.GlassSheetItem;
        public const string SteelSheet = ConstructionNames.SteelSheetItem;
        public const string Capacitor = "Capacitor";
        public const string MicroLaser = "MicroLaser";
        public const string MatterBin = "MatterBin";

        // Hand-crafted spear chain
        public const string SteelRod = "SteelRod";
        public const string WiredRod = "WiredRod";
        public const string GlassShard = "GlassShard";
        public const string MakeshiftSpear = "MakeshiftSpear";

        /// <summary>Human-readable singular name for examine and radial text.</summary>
        public static string DisplayName(string assetName, int count = 1)
        {
            return assetName switch
            {
                ElectricalCable => "cable",
                GlassSheet => count == 1 ? "glass sheet" : "glass sheets",
                SteelSheet => count == 1 ? "steel sheet" : "steel sheets",
                Capacitor => count == 1 ? "capacitor" : "capacitors",
                MicroLaser => count == 1 ? "micro laser" : "micro lasers",
                MatterBin => count == 1 ? "matter bin" : "matter bins",
                CellChargerBoard => "cell charger circuit board",
                MicrowaveBoard => "microwave circuit board",
                PowerCellCharger => "cell charger",
                Microwave => "microwave",
                SteelRod => "steel rod",
                WiredRod => "wired rod",
                GlassShard => "glass shard",
                MakeshiftSpear => "makeshift spear",
                AssemblyFrame => "machine frame",
                _ => assetName ?? string.Empty,
            };
        }

        /// <summary>Formats a required part count, e.g. "1 capacitor", "2 cable", "2 glass sheets".</summary>
        public static string FormatCount(string assetName, int count) => $"{count} {DisplayName(assetName, count)}";
    }
}
