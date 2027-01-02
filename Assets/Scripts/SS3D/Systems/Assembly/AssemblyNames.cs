using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// Catalog names (<c>GenericObjectSo.NameString</c>) used by assembly and construction recipes so code
    /// compiles before asset codegen runs.
    /// </summary>
    public static class AssemblyNames
    {
        // Structural & tile objects
        public const string Plenum = "Plenum";
        public const string FloorTurf = "TileGrey";
        public const string ReinforcedFloor = "TileReinforced";
        public const string Girder = "SteelGirder";
        public const string GirderPlated = "SteelGirderPlated";
        public const string Wall = "SteelWall";
        public const string Window = "SteelWindow";
        public const string WindowFrame = WindowFrameRules.Frame;
        public const string WindowFrameReinforced = WindowFrameRules.FrameReinforced;

        // Machine frame & machines
        public const string AssemblyFrame = "AssemblyFrame";
        public const string PowerCellCharger = "PowerCellCharger";
        public const string Microwave = "Microwave";
        public const string JukeboxBlueGreen = "JukeboxBlueGreen";
        public const string PacManGenerator = "PacManGenerator";
        public const string CargoPad = "CargoPad";
        public const string Emitter = "Emitter";
        public const string Smes = "SMES";
        public const string TeslaCoil = "TeslaCoil";
        public const string GroundingRod = "GroundingRod";
        public const string Gibber = "Gibber";
        public const string Blender = "Blender";
        public const string BoozeDispenser = "TableBoozeDispenser";
        public const string SodaDispenser = "TableSodaDispenser";
        public const string ChemicalDispenser = "ChemicalDispenser";
        public const string ChemicalHeater = "ChemicalHeater";
        public const string ChemMaster = "ChemMaster";
        public const string Photocopier = "Photocopier";
        public const string BountyPad = "BountyPad";
        public const string Cryotube = "Cryotube";
        public const string Sleeper = "SleeperBed";

        // Circuit boards
        public const string CellChargerBoard = "CircuitBoardCellCharger";
        public const string MicrowaveBoard = "CircuitBoardMicrowave";
        public const string JukeboxBoard = "CircuitBoardJukebox";
        public const string PacManGeneratorBoard = "CircuitBoardPacManGenerator";
        public const string CargoPadBoard = "CircuitBoardCargoPad";
        public const string EmitterBoard = "CircuitBoardEmitter";
        public const string SmesBoard = "CircuitBoardSMES";
        public const string TeslaCoilBoard = "CircuitBoardTeslaCoil";
        public const string GroundingRodBoard = "CircuitBoardGroundingRod";
        public const string GibberBoard = "CircuitBoardGibber";
        public const string BlenderBoard = "CircuitBoardBlender";
        public const string BoozeDispenserBoard = "CircuitBoardBoozeDispenser";
        public const string SodaDispenserBoard = "CircuitBoardSodaDispenser";
        public const string ChemicalDispenserBoard = "CircuitBoardChemicalDispenser";
        public const string ChemicalHeaterBoard = "CircuitBoardChemicalHeater";
        public const string ChemMasterBoard = "CircuitBoardChemMaster";
        public const string PhotocopierBoard = "CircuitBoardPhotocopier";
        public const string BountyPadBoard = "CircuitBoardBountyPad";
        public const string CryotubeBoard = "CircuitBoardCryotube";
        public const string SleeperBoard = "CircuitBoardSleeper";

        // Furniture
        public const string TableFrameSteel = "TableFrameSteel";
        public const string TableSteel = "TableSteel";
        public const string TableGlass = "TableGlass";
        public const string TableFrameWood = "TableFrameWood";
        public const string TableWood = "TableWood";
        public const string TablePoker = "TablePoker";
        public const string OfficeChair = "OfficeChair";
        public const string OfficeChairBlue = "OfficeChairBlue";
        public const string OfficeChairGrey = "OfficeChairGrey";
        public const string Locker = "Locker";
        public const string DinnerBooth = "DinnerBooth";

        // Trash room machines and glass
        public const string ConveyorBelt = "ConveyorBelt";
        public const string ConveyorLever = "ConveyorLever";
        public const string DoorButton = "DoorButton";
        public const string GlassPane = GlassPaneRules.AssetName;

        // Tools, parts and materials
        public const string WelderItem = "Welder";
        public const string CrowbarItem = "Crowbar";
        public const string WrenchItem = "Wrench";
        public const string HatchetItem = "Hatchet";
        public const string FloorTileItem = "FloorTile";
        public const string FloorTileWood = "FloorTileWood";
        public const string FloorTileCarpet = "FloorTileCarpet";
        public const string ElectricalCable = "ElectricalCable";

        /// <summary>The cable tile a length of <see cref="ElectricalCable"/> is laid as.</summary>
        public const string CableTile = "Cables";
        public const string GlassSheet = "GlassSheet";
        public const string GlassReinforcedSheet = "GlassReinforcedSheet";
        public const string SteelSheet = "SteelSheet";
        public const string SteelReinforcedSheet = "SteelReinforcedSheet";
        public const string WoodLog = "WoodLog";
        public const string WoodPlank = "WoodPlank";
        public const string Beaker = "Beaker";
        public const string Capacitor = "Capacitor";
        public const string MicroLaser = "MicroLaser";
        public const string MatterBin = "MatterBin";
        public const string ScanningModule = "ScanningModule";
        public const string Manipulator = "Manipulator";
        public const string PowerCell = "PowerCell";
        public const string Megacell = "Megacell";
        public const string RapidPartExchangeDevice = "RapidPartExchangeDevice";

        // Hand-crafted spear chain
        public const string SteelRod = "SteelRod";
        public const string WiredRod = "WiredRod";
        public const string GlassShard = "GlassShard";
        public const string MakeshiftSpear = "MakeshiftSpear";

        // The Cleanbot and its parts (bots.md §4). The bot itself is no item.
        public const string Bucket = "Bucket";
        public const string ProximitySensor = "ProximitySensor";
        public const string RobotArm = "RobotArm";
        public const string Cleanbot = "Cleanbot";

        /// <summary>Human-readable singular/plural name for examine and radial text.</summary>
        public static string DisplayName(string assetName, int count = 1)
        {
            // Machine parts and cells take their name from their prefab (StockPart), so board and machine examine agree.
            if (StockPartCatalog.IsStockPart(assetName))
            {
                return StockPartCatalog.DisplayName(assetName, count);
            }

            return assetName switch
            {
                ElectricalCable => "cable",
                GlassSheet => count == 1 ? "glass sheet" : "glass sheets",
                GlassReinforcedSheet => count == 1 ? "reinforced glass sheet" : "reinforced glass sheets",
                Beaker => count == 1 ? "beaker" : "beakers",
                SteelSheet => count == 1 ? "steel sheet" : "steel sheets",
                SteelReinforcedSheet => count == 1 ? "reinforced steel sheet" : "reinforced steel sheets",
                WoodLog => count == 1 ? "wood log" : "wood logs",
                WoodPlank => count == 1 ? "wood plank" : "wood planks",
                FloorTileItem => count == 1 ? "floor tile" : "floor tiles",
                FloorTileWood => count == 1 ? "wood floor tile" : "wood floor tiles",
                FloorTileCarpet => count == 1 ? "carpet tile" : "carpet tiles",
                CellChargerBoard => "cell charger circuit board",
                MicrowaveBoard => "microwave circuit board",
                JukeboxBoard => "jukebox circuit board",
                PacManGeneratorBoard => "PACMAN generator circuit board",
                CargoPadBoard => "cargo pad circuit board",
                EmitterBoard => "emitter circuit board",
                SmesBoard => "SMES circuit board",
                TeslaCoilBoard => "tesla coil circuit board",
                GroundingRodBoard => "grounding rod circuit board",
                GibberBoard => "gibber circuit board",
                BlenderBoard => "blender circuit board",
                BoozeDispenserBoard => "booze dispenser circuit board",
                SodaDispenserBoard => "soda dispenser circuit board",
                ChemicalDispenserBoard => "chem dispenser circuit board",
                ChemicalHeaterBoard => "chemical heater circuit board",
                ChemMasterBoard => "ChemMaster circuit board",
                PhotocopierBoard => "photocopier circuit board",
                BountyPadBoard => "civilian bounty pad circuit board",
                CryotubeBoard => "cryotube circuit board",
                SleeperBoard => "sleeper circuit board",
                PowerCellCharger => "cell charger",
                Microwave => "microwave",
                JukeboxBlueGreen => "jukebox",
                PacManGenerator => "PACMAN generator",
                CargoPad => "cargo pad",
                Emitter => "emitter",
                Smes => "SMES",
                TeslaCoil => "tesla coil",
                GroundingRod => "grounding rod",
                Gibber => "gibber",
                Blender => "blender",
                BoozeDispenser => "booze dispenser",
                SodaDispenser => "soda dispenser",
                ChemicalDispenser => "chem dispenser",
                ChemicalHeater => "chemical heater",
                ChemMaster => "ChemMaster",
                Photocopier => "photocopier",
                BountyPad => "civilian bounty pad",
                Cryotube => "cryotube",
                Sleeper => "sleeper",
                TableFrameSteel => "steel table frame",
                TableSteel => "steel table",
                TableGlass => "glass table",
                TableFrameWood => "wood table frame",
                TableWood => "wooden table",
                TablePoker => "poker table",
                OfficeChair => "office chair",
                OfficeChairBlue => "blue office chair",
                OfficeChairGrey => "grey office chair",
                Locker => "locker",
                DinnerBooth => "dinner booth",
                SteelRod => count == 1 ? "steel rod" : "steel rods",
                WiredRod => "wired rod",
                GlassShard => "glass shard",
                MakeshiftSpear => "makeshift spear",
                ProximitySensor => "proximity sensor",
                RobotArm => "robot arm",
                AssemblyFrame => "machine frame",
                _ => assetName ?? string.Empty,
            };
        }

        /// <summary>Formats a required part count, e.g. "1 capacitor", "2 cable", "2 glass sheets".</summary>
        public static string FormatCount(string assetName, int count) => $"{count} {DisplayName(assetName, count)}";
    }
}
