#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Audio.Editor
{
    /// <summary>
    /// Domain aggregator for audio content (tier B). Gives item prefabs a <see cref="NoisyCollision"/>
    /// of the right material. A new item goes in <see cref="Materials"/>, or in
    /// <see cref="SilentItems"/> if it's soft, or <c>ItemPrefabs_MatchTheRecipeLists</c> fails.
    /// A prefab variant takes the entry of the nearest base that has one.
    /// </summary>
    public static class AudioContentPrefabRecipes
    {
        private const string ItemsFolder = "Assets/Content/WorldObjects/Items";

        private static readonly Dictionary<string, ItemCollisionMaterial> Materials = new()
        {
            { "Crowbar", ItemCollisionMaterial.Metal },
            { "C4", ItemCollisionMaterial.Plastic },
            { "X4", ItemCollisionMaterial.Plastic },
            { "SyndicateMiniBomb", ItemCollisionMaterial.Metal },
            { "SyndicateBomb", ItemCollisionMaterial.Metal },
            { "SyndicateBombBeacon", ItemCollisionMaterial.Plastic },
            { "OperativeUplink", ItemCollisionMaterial.Plastic },
            { "Paper", ItemCollisionMaterial.Plastic },
            { "PenBlack", ItemCollisionMaterial.Plastic },
            { "PenBlue", ItemCollisionMaterial.Plastic },
            { "PenRed", ItemCollisionMaterial.Plastic },
            { "PaperBundle", ItemCollisionMaterial.Plastic },
            { "PaperBin", ItemCollisionMaterial.Plastic },
            { "Clipboard", ItemCollisionMaterial.Wood },
            { "Stamp", ItemCollisionMaterial.Plastic },
            { "StampAccepted", ItemCollisionMaterial.Plastic },
            { "StampDenied", ItemCollisionMaterial.Plastic },
            { "StampCaptain", ItemCollisionMaterial.Plastic },
            { "StampCE", ItemCollisionMaterial.Plastic },
            { "StampCentcom", ItemCollisionMaterial.Plastic },
            { "StampClown", ItemCollisionMaterial.Plastic },
            { "StampCMO", ItemCollisionMaterial.Plastic },
            { "StampHOP", ItemCollisionMaterial.Plastic },
            { "StampHOS", ItemCollisionMaterial.Plastic },
            { "StampMime", ItemCollisionMaterial.Plastic },
            { "StampQM", ItemCollisionMaterial.Plastic },
            { "StampRD", ItemCollisionMaterial.Plastic },
            { "StampSyndicate", ItemCollisionMaterial.Plastic },
            { "StampWarden", ItemCollisionMaterial.Plastic },
            { "FlashlightBlue", ItemCollisionMaterial.Metal },
            { "FloorTile", ItemCollisionMaterial.Metal },
            { "FloorTileGreyDark", ItemCollisionMaterial.Metal },
            { "FloorTileWhite", ItemCollisionMaterial.Metal },
            { "FloorTileKitchen", ItemCollisionMaterial.Metal },
            { "FloorTileBar", ItemCollisionMaterial.Metal },
            { "FloorTileWood", ItemCollisionMaterial.Wood },
            { "FloorTileCarpet", ItemCollisionMaterial.Wood },
            { "FloorTileCarpetGrimy", ItemCollisionMaterial.Wood },
            { "FloorTilePlating", ItemCollisionMaterial.Metal },
            { "FloorTileLight", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleBlack", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleBlue", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleGrey", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleGreyDark", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleOrange", ItemCollisionMaterial.Metal },
            { "FloorTileShuttlePurple", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleRed", ItemCollisionMaterial.Metal },
            { "FloorTileShuttleWhite", ItemCollisionMaterial.Metal },
            { "Hatchet", ItemCollisionMaterial.Metal },
            { "Cultivator", ItemCollisionMaterial.Metal },
            { "Spade", ItemCollisionMaterial.Metal },
            { "Secateurs", ItemCollisionMaterial.Metal },
            { "GeneShears", ItemCollisionMaterial.Metal },
            { "PlantAnalyzer", ItemCollisionMaterial.Plastic },
            { "KitchenKnife", ItemCollisionMaterial.Metal },
            { "BoxCutter", ItemCollisionMaterial.Metal },
            { "M4", ItemCollisionMaterial.Metal },
            { "M16A1", ItemCollisionMaterial.Metal },
            { "IonRifle", ItemCollisionMaterial.Metal },
            { "LaserRifle", ItemCollisionMaterial.Metal },
            { "Taser", ItemCollisionMaterial.Metal },
            { "C20R", ItemCollisionMaterial.Metal },
            { "DoubleBarrelShotgun", ItemCollisionMaterial.Metal },
            { "ShotgunShell", ItemCollisionMaterial.Plastic },
            { "ShotgunShellSpent", ItemCollisionMaterial.Plastic },
            { "Stechkin", ItemCollisionMaterial.Metal },
            { "SecurityPistol", ItemCollisionMaterial.Metal },
            { "Flamethrower", ItemCollisionMaterial.Metal },
            { "StunBaton", ItemCollisionMaterial.Metal },
            { "TelescopicBatonBronze", ItemCollisionMaterial.Metal },
            { "Handcuffs", ItemCollisionMaterial.Metal },
            { "PortableDefibrillator", ItemCollisionMaterial.Plastic },
            { "Capacitor", ItemCollisionMaterial.Metal },
            { "MatterBin", ItemCollisionMaterial.Metal },
            { "MicroLaser", ItemCollisionMaterial.Metal },
            { "AdvancedCapacitor", ItemCollisionMaterial.Metal },
            { "SuperCapacitor", ItemCollisionMaterial.Metal },
            { "QuadraticCapacitor", ItemCollisionMaterial.Metal },
            { "ScanningModule", ItemCollisionMaterial.Metal },
            { "AdvancedScanningModule", ItemCollisionMaterial.Metal },
            { "PhasicScanningModule", ItemCollisionMaterial.Metal },
            { "TriphasicScanningModule", ItemCollisionMaterial.Metal },
            { "NanoManipulator", ItemCollisionMaterial.Metal },
            { "PicoManipulator", ItemCollisionMaterial.Metal },
            { "FemtoManipulator", ItemCollisionMaterial.Metal },
            { "HighPowerMicroLaser", ItemCollisionMaterial.Metal },
            { "UltraHighPowerMicroLaser", ItemCollisionMaterial.Metal },
            { "QuadUltraHighPowerMicroLaser", ItemCollisionMaterial.Metal },
            { "AdvancedMatterBin", ItemCollisionMaterial.Metal },
            { "SuperMatterBin", ItemCollisionMaterial.Metal },
            { "BluespaceMatterBin", ItemCollisionMaterial.Metal },
            { "RapidPartExchangeDevice", ItemCollisionMaterial.Plastic },
            { "Manipulator", ItemCollisionMaterial.Metal },
            { "MakeshiftSpear", ItemCollisionMaterial.Metal },
            { "Multitool", ItemCollisionMaterial.Metal },
            { "PowerCell", ItemCollisionMaterial.Metal },
            { "ScrewdriverBlue", ItemCollisionMaterial.Metal },
            { "SteelReinforcedSheet", ItemCollisionMaterial.Metal },
            { "SteelRod", ItemCollisionMaterial.Metal },
            { "WiredRod", ItemCollisionMaterial.Metal },
            { "SteelSheet", ItemCollisionMaterial.Metal },
            { "PlasmaSheet", ItemCollisionMaterial.Metal },
            { "SilverSheet", ItemCollisionMaterial.Metal },
            { "GoldSheet", ItemCollisionMaterial.Metal },
            { "TitaniumSheet", ItemCollisionMaterial.Metal },
            { "UraniumSheet", ItemCollisionMaterial.Metal },
            { "BluespaceCrystalSheet", ItemCollisionMaterial.Metal },
            { "DiamondSheet", ItemCollisionMaterial.Metal },
            { "StockBlock", ItemCollisionMaterial.Metal },
            { "Welder", ItemCollisionMaterial.Metal },
            { "ZippoLighter", ItemCollisionMaterial.Metal },
            { "Wirecutters", ItemCollisionMaterial.Metal },
            { "Wrench", ItemCollisionMaterial.Metal },
            { "EmergencyOxygenTank", ItemCollisionMaterial.Metal },
            { "OxygenTank", ItemCollisionMaterial.HeavyMetal },
            { "PlasmaTank", ItemCollisionMaterial.HeavyMetal },
            { "SyndicateMagboots", ItemCollisionMaterial.Metal },
            { "AtmosMagboots", ItemCollisionMaterial.Metal },
            { "EngineerMagboots", ItemCollisionMaterial.Metal },
            { "MedicalMagboots", ItemCollisionMaterial.Metal },
            { "ToolboxBlue", ItemCollisionMaterial.HeavyMetal },
            { "FireExtinguisher", ItemCollisionMaterial.HeavyMetal },
            { "SodaCanGeneric", ItemCollisionMaterial.Can },
            { "WoodLog", ItemCollisionMaterial.Wood },
            { "WoodPlank", ItemCollisionMaterial.Wood },
            { "BikeHorn", ItemCollisionMaterial.Plastic },
            { "Boombox", ItemCollisionMaterial.Plastic },
            { "CircuitBoardCargoPad", ItemCollisionMaterial.Plastic },
            { "CircuitBoardCellCharger", ItemCollisionMaterial.Plastic },
            { "CircuitBoardJukebox", ItemCollisionMaterial.Plastic },
            { "CircuitBoardMicrowave", ItemCollisionMaterial.Plastic },
            { "CircuitBoardPacManGenerator", ItemCollisionMaterial.Plastic },
            { "CircuitBoardEmitter", ItemCollisionMaterial.Plastic },
            { "CircuitBoardSMES", ItemCollisionMaterial.Plastic },
            { "CircuitBoardTeslaCoil", ItemCollisionMaterial.Plastic },
            { "CircuitBoardGroundingRod", ItemCollisionMaterial.Plastic },
            { "CircuitBoardGibber", ItemCollisionMaterial.Plastic },
            { "CircuitBoardBlender", ItemCollisionMaterial.Plastic },
            { "CircuitBoardBoozeDispenser", ItemCollisionMaterial.Plastic },
            { "CircuitBoardSodaDispenser", ItemCollisionMaterial.Plastic },
            { "CircuitBoardChemicalDispenser", ItemCollisionMaterial.Plastic },
            { "CircuitBoardChemicalHeater", ItemCollisionMaterial.Plastic },
            { "CircuitBoardChemMaster", ItemCollisionMaterial.Plastic },
            { "CircuitBoardPhotocopier", ItemCollisionMaterial.Plastic },
            { "CircuitBoardBountyPad", ItemCollisionMaterial.Plastic },
            { "CircuitBoardCryotube", ItemCollisionMaterial.Plastic },
            { "CircuitBoardSleeper", ItemCollisionMaterial.Plastic },
            { "ElectricalCable", ItemCollisionMaterial.Plastic },
            { "ElectricalWire", ItemCollisionMaterial.Plastic },
            { "FacewearGasMask", ItemCollisionMaterial.Plastic },
            { "Headset", ItemCollisionMaterial.Plastic },
            { "HealthScanner", ItemCollisionMaterial.Plastic },
            { "GeigerCounter", ItemCollisionMaterial.Plastic },
            { "TRayScanner", ItemCollisionMaterial.Plastic },
            { "GasAnalyzer", ItemCollisionMaterial.Plastic },
            { "Pinpointer", ItemCollisionMaterial.Plastic },
            { "EpinephrineMedipen", ItemCollisionMaterial.Plastic },
            { "SurvivalBox", ItemCollisionMaterial.Plastic },
            { "OrderCase", ItemCollisionMaterial.Plastic },
            { "TrashBag", ItemCollisionMaterial.Plastic },
            { "PlantBag", ItemCollisionMaterial.Plastic },
            { "IDCard", ItemCollisionMaterial.Plastic },
            { "Medkit", ItemCollisionMaterial.Plastic },
            { "NuclearAuthenticationDisk", ItemCollisionMaterial.Plastic },
            { "DataDisk", ItemCollisionMaterial.Plastic },
            { "CargoCoupon", ItemCollisionMaterial.Plastic },
            { "MailEnvelope", ItemCollisionMaterial.Plastic },
            { "MailLetter", ItemCollisionMaterial.Plastic },
            { "SpaceCash", ItemCollisionMaterial.Plastic },
            { "DataDiskCargo", ItemCollisionMaterial.Plastic },
            { "DataDiskChiefEngineer", ItemCollisionMaterial.Plastic },
            { "PDA", ItemCollisionMaterial.Plastic },
            { "SecurityIDCard", ItemCollisionMaterial.Plastic },
            { "SecurityPDA", ItemCollisionMaterial.Plastic },
            { "Sunglasses", ItemCollisionMaterial.Plastic },
            { "GlassesSecurityHud", ItemCollisionMaterial.Plastic },
            { "GogglesMeson", ItemCollisionMaterial.Plastic },
            { "HardHatYellow", ItemCollisionMaterial.Plastic },
            { "HelmetSecurity", ItemCollisionMaterial.Plastic },
            { "WeldingMask", ItemCollisionMaterial.Plastic },
            { "GlassReinforcedSheet", ItemCollisionMaterial.Glass },
            { "GlassShard", ItemCollisionMaterial.Glass },
            { "LightBulb", ItemCollisionMaterial.Glass },
            { "LightBulbBroken", ItemCollisionMaterial.Glass },
            { "LightTube", ItemCollisionMaterial.Glass },
            { "LightTubeBroken", ItemCollisionMaterial.Glass },
            { "GlassSheet", ItemCollisionMaterial.Glass },
            { "Mug", ItemCollisionMaterial.Glass },
            { "RobustCoffee", ItemCollisionMaterial.Plastic },
            { "ChateauDeBatonPremiumCognac", ItemCollisionMaterial.Glass },
            { "OriginalFrenchWine", ItemCollisionMaterial.Glass },
            { "DoublebeardBeardedSpecialWine", ItemCollisionMaterial.Glass },
            { "Tequilla", ItemCollisionMaterial.Glass },
            { "TanguskaTripleDistilled", ItemCollisionMaterial.Glass },
            { "RobertRobustsCoffeeLiqueur", ItemCollisionMaterial.Glass },
            { "MagmAle", ItemCollisionMaterial.Glass },
            { "SpaceBeer", ItemCollisionMaterial.Glass },
            { "Beaker", ItemCollisionMaterial.Glass },
            { "BeakerLarge", ItemCollisionMaterial.Glass },
            { "DrinkingGlass", ItemCollisionMaterial.Glass },
            { "Dropper", ItemCollisionMaterial.Glass },
            { "Syringe", ItemCollisionMaterial.Plastic },
            { "ReagentBottle", ItemCollisionMaterial.Glass },
            { "BottleEZNutriment", ItemCollisionMaterial.Glass },
            { "BottleLeft4Zed", ItemCollisionMaterial.Glass },
            { "BottleRobustHarvest", ItemCollisionMaterial.Glass },
            { "BottleWeedKiller", ItemCollisionMaterial.Glass },
            { "BottlePestKiller", ItemCollisionMaterial.Glass },
            { "Pill", ItemCollisionMaterial.Plastic },
            { "PillBottle", ItemCollisionMaterial.Plastic },
            { "CocktailShaker", ItemCollisionMaterial.Metal },
            { "Mop", ItemCollisionMaterial.Plastic },
            // The janitor's other things.
            { "PushBroom", ItemCollisionMaterial.Plastic },
            { "SpaceCleaner", ItemCollisionMaterial.Plastic },
            { "WetFloorSign", ItemCollisionMaterial.Plastic },
            { "LightReplacer", ItemCollisionMaterial.Metal },
            { "CleanerGrenade", ItemCollisionMaterial.Metal },
            { "Flashbang", ItemCollisionMaterial.Metal },
            { "LightBoxBulbs", ItemCollisionMaterial.Plastic },
            { "LightBoxTubes", ItemCollisionMaterial.Plastic },
            { "LightBoxMixed", ItemCollisionMaterial.Plastic },
            { "Bucket", ItemCollisionMaterial.Metal },
            { "WaterJug", ItemCollisionMaterial.Glass },
            { "JanicartKey", ItemCollisionMaterial.Metal },
            { "JanicartBuffer", ItemCollisionMaterial.Metal },
            { "JanicartVacuum", ItemCollisionMaterial.Metal },
            // Cleanbot parts (CleanbotRecipe): the arm is metal, the sensor a small plastic part.
            { "RobotArm", ItemCollisionMaterial.Metal },
            { "ProximitySensor", ItemCollisionMaterial.Plastic },
            // Disposals: the tagger, and the wrapper with the parcels it makes.
            { "DestinationTagger", ItemCollisionMaterial.Plastic },
            { "HandLabeler", ItemCollisionMaterial.Plastic },
            { "BountyCube", ItemCollisionMaterial.Plastic },
            { "HandLabelerRefill", ItemCollisionMaterial.Plastic },
            { "TonerCartridge", ItemCollisionMaterial.Plastic },
            { "UniversalScanner", ItemCollisionMaterial.Plastic },
            { "PackageWrapper", ItemCollisionMaterial.Plastic },
            { "Parcel", ItemCollisionMaterial.Plastic },
            { "ParcelSmall", ItemCollisionMaterial.Plastic },
            { "ParcelBulky", ItemCollisionMaterial.Plastic },
            { "ParcelHuge", ItemCollisionMaterial.Plastic },
            { "DisposalConstruct", ItemCollisionMaterial.Plastic },
            { "CardboardTube", ItemCollisionMaterial.Plastic },
            { "RapidPipeDispenser", ItemCollisionMaterial.Plastic },
            // Loose pipe lengths (PipeItemRecipe).
            { "PipeItemSupply", ItemCollisionMaterial.Metal },
            { "PipeItemWaste", ItemCollisionMaterial.Metal },
            { "PipeItemMixed", ItemCollisionMaterial.Metal },
            { "PipeItemHeatExchange", ItemCollisionMaterial.Metal },
            { "PipeItemSurface", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceBlue", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceCyan", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceGreen", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceOrange", ItemCollisionMaterial.Metal },
            { "PipeItemSurfacePurple", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceRed", ItemCollisionMaterial.Metal },
            { "PipeItemSurfaceYellow", ItemCollisionMaterial.Metal },
        };

        private static readonly HashSet<string> SilentItems = new()
        {
            "Backpack", "BrutePatch", "BurnPatch", "DonkPocket", "Doodad", "GloveInsulated", "JumpsuitGrey",
            "MedicalPatch", "Gauze", "Poster", "ShoeHiTops", "ShoeJackboots", "SyndicateHardsuit", "SyndicateHardsuitHelmet",
            "AtmosHardsuit", "AtmosHardsuitHelmet", "EngineerHardsuit", "EngineerHardsuitHelmet", "MedicalHardsuit", "MedicalHardsuitHelmet",
            "Toolbelt", "MedicalBelt", "TruckerCap",
            // Job clothing (ClothingImportSetup); its hard hats, helmets and glasses are Plastic above.
            "ArmorVestSecurity", "ArmorVestSyndicate", "BackpackCommand", "BackpackMedical", "BackpackSecurity", "CapCaptain",
            "CapSecurity", "GloveSyndicate", "JumpsuitCaptain", "JumpsuitMedical", "JumpsuitSyndicate", "LabCoat",
            "ShoeSyndicateBoots", "ShoeWorkBoots",
            // Supermatter content (SupermatterContentPrefabRecipes): the radiation suit and hood, and the ash a dusted body leaves.
            "RadiationSuit", "RadiationHood", "AshPile",
            // Soft fruit (BananaPrefabSetup): its landing squish comes from Slippery, not a collision sound.
            "Banana", "BananaPeel",
            // Food, its bags and its card boxes: soft, or too light to hear.
            "Apple", "Cherry", "Lemon", "Lime", "Orange", "Pumpkin",
            "Baguette", "BreadLoaf", "BreadSlice", "DoughRound", "DoughFlat", "Tortilla",
            "ChocolateChipCookie", "BoneloafRaw", "BoneloafCooked", "DrumstickRaw", "DrumstickCooked", "Egg",
            "EggCarton", "BurgerPattyRaw", "BurgerPattyCooked", "SteakRaw", "SteakCooked", "SteakRawBone", "SteakCookedBone",
            "BoneloafBone", "DrumstickBone",
            "PopcornBucket", "SpaceFriesBucket", "FourNoRaisins",
            "Chips", "ChocolateBar", "Popcorn", "SpaceFries", "SpaceTwinkie", "Potato",
            // Produce, its seed packets and a cut graft (botany.md).
            "Wheat", "Meatwheat", "Carrot", "Parsnip", "Cabbage", "WhiteBeet", "RedBeet", "Onion", "RedOnion", "Garlic",
            "Watermelon", "Holymelon", "Mimana", "CoffeeBean", "Glowshroom", "Glowcap", "Shadowshroom", "PlumpHelmet",
            "Reishi", "AmbrosiaVulgaris", "AmbrosiaDeus", "AmbrosiaGaia", "Cannabis", "Lifeweed", "Deathweed", "OmegaWeed",
            "SeedsWheat", "SeedsMeatwheat", "SeedsPotato", "SeedsCarrot", "SeedsParsnip", "SeedsCabbage", "SeedsWhiteBeet",
            "SeedsRedBeet", "SeedsOnion", "SeedsRedOnion", "SeedsGarlic", "SeedsWatermelon", "SeedsHolymelon",
            "SeedsBanana", "SeedsMimana", "SeedsCoffeeBean", "SeedsGlowshroom", "SeedsGlowcap", "SeedsShadowshroom",
            "SeedsPlumpHelmet", "SeedsReishi", "SeedsAmbrosiaVulgaris", "SeedsAmbrosiaDeus", "SeedsAmbrosiaGaia",
            "SeedsCannabis", "SeedsLifeweed", "SeedsDeathweed", "SeedsOmegaWeed", "PlantGraft",
            // A dead rat (RatPrefabRecipe) is soft: it lands with no sound.
            "DeadRatGrey", "DeadRatBrown",
            // Smokes weigh nothing.
            "Cigar", "CigarButt", "Cigarette", "CigaretteButt", "CigarettePack",
            "SyndicateCigarette", "SyndicateCigarettePack",
            // Rubber.
            "ShoeGaloshes",
            // The janitor's clothes and belt.
            "JumpsuitJanitor", "BiosuitJanitor", "BiosuitJanitorHood", "Janibelt",
        };

        private static readonly Dictionary<string, AmbientLoopKind> MachineLoops = new()
        {
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Vent/Vent.prefab", AmbientLoopKind.Vent },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Scrubber/Scrubber.prefab", AmbientLoopKind.Scrubber },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Scrubber/ScrubberIntake.prefab", AmbientLoopKind.Scrubber },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/GasPump/GasPump.prefab", AmbientLoopKind.GasPump },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosPumpVolume.prefab", AmbientLoopKind.GasPump },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosFilterL.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosFilterL2.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosFilterR.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosFilterR2.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosMixerL.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/Devices/AtmosMixerR.prefab", AmbientLoopKind.GasFilter },
            { "Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab", AmbientLoopKind.Smes },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorBoozeOMat.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorGetmore.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorJaniDrobe.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorMegaSeed.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorRobustSoftdrinks.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorSecTech.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorYouTool.prefab", AmbientLoopKind.Vendor },
            { "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab", AmbientLoopKind.Apc },
            { "Assets/Content/WorldObjects/Structures/WallMounts/AirAlarm.prefab", AmbientLoopKind.AirAlarm },
            { "Assets/Content/WorldObjects/Structures/WallMounts/FireAlarm.prefab", AmbientLoopKind.FireAlarm },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterAir.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterCarbonDioxide.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterGeneric.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterNitrogen.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterOxygen.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterPlasma.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/LargeTankAir.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/LargeTankOxygen.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/LargeTankPlasma.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/OxygenTank.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/EmergencyOxygenTank.prefab", AmbientLoopKind.GasLeak },
            { "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/PlasmaTank.prefab", AmbientLoopKind.GasLeak },
        };

        [MenuItem("SS3D/Audio/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            int items = SetupItemCollisions();
            int machines = SetupMachineLoops();
            EditorUtility.DisplayDialog("Audio Content Prefab Recipes", $"Item prefabs updated: {items}. Machine prefabs updated: {machines}.", "OK");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Audio.Editor.AudioContentPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            Debug.Log($"[AudioContentPrefabRecipes] items={SetupItemCollisions()} machines={SetupMachineLoops()}");
            if (UnityEngine.Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        /// <summary>Gives each listed item its material. Returns how many prefabs changed.</summary>
        public static int SetupItemCollisions()
        {
            int updated = 0;
            foreach (string path in FindItemPrefabs())
            {
                if (Materials.TryGetValue(Path.GetFileNameWithoutExtension(path), out ItemCollisionMaterial material)
                    && SetMaterial(path, material))
                {
                    updated++;
                }
            }

            return updated;
        }

        /// <summary>Gives each listed machine its loop. Returns how many prefabs changed.</summary>
        public static int SetupMachineLoops()
        {
            int updated = 0;
            foreach (KeyValuePair<string, AmbientLoopKind> machine in MachineLoops)
            {
                if (SetLoop(machine.Key, machine.Value))
                {
                    updated++;
                }
            }

            return updated;
        }

        /// <summary>Describes each machine prefab that doesn't match <see cref="MachineLoops"/>.</summary>
        public static List<string> FindMachineLoopDrift()
        {
            var drift = new List<string>();
            foreach (KeyValuePair<string, AmbientLoopKind> machine in MachineLoops)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(machine.Key);
                if (prefab == null)
                {
                    drift.Add($"{machine.Key} doesn't exist");
                    continue;
                }

                AmbientLoopSource source = prefab.GetComponent<AmbientLoopSource>();
                if (source == null || source.Kind != machine.Value)
                {
                    drift.Add($"{prefab.name} should have a {machine.Value} loop; run the audio prefab recipes");
                }

                if (prefab.GetComponentInChildren<IAmbientLoopState>(true) == null)
                {
                    drift.Add($"{prefab.name} has nothing that says when its loop runs");
                }
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                // Pipes are too many to carry a source each: RupturablePipe adds one while it strains or leaks.
                if (prefab.GetComponentInChildren<IAmbientLoopState>(true) is not (null or RupturablePipe) && !IsListedMachine(prefab)
                    && !IsWiredItem(prefab))
                {
                    drift.Add($"{prefab.name} can run a loop but isn't in {nameof(MachineLoops)}");
                }
            }

            return drift;
        }

        /// <summary>An item whose own prefab has the loop: a new item is wired there and joins no list.</summary>
        private static bool IsWiredItem(GameObject prefab) =>
            prefab.TryGetComponent(out Item _) && prefab.TryGetComponent(out AmbientLoopSource _);

        /// <summary>The prefab or its nearest base is in <see cref="MachineLoops"/>.</summary>
        private static bool IsListedMachine(GameObject prefab)
        {
            for (GameObject current = prefab; current != null; current = PrefabUtility.GetCorrespondingObjectFromSource(current))
            {
                if (MachineLoops.ContainsKey(AssetDatabase.GetAssetPath(current)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Describes each item prefab that doesn't match the lists above.</summary>
        public static List<string> FindDrift()
        {
            var drift = new List<string>();
            foreach (string path in FindItemPrefabs())
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                NoisyCollision noisy = prefab.GetComponent<NoisyCollision>();
                string listedAs = FindListedName(prefab);
                if (listedAs == null)
                {
                    drift.Add($"{prefab.name} is in neither list in {nameof(AudioContentPrefabRecipes)}");
                }
                else if (SilentItems.Contains(listedAs))
                {
                    if (noisy != null)
                    {
                        drift.Add($"{prefab.name} is silent but has {nameof(NoisyCollision)}");
                    }
                }
                else if (noisy == null || noisy.Material != Materials[listedAs])
                {
                    drift.Add($"{prefab.name} should be {Materials[listedAs]}; run the audio prefab recipes");
                }
            }

            return drift;
        }

        /// <summary>The prefab's name, or its nearest base's, in either list. Null if neither has it.</summary>
        private static string FindListedName(GameObject prefab)
        {
            for (GameObject current = prefab; current != null; current = PrefabUtility.GetCorrespondingObjectFromSource(current))
            {
                if (Materials.ContainsKey(current.name) || SilentItems.Contains(current.name))
                {
                    return current.name;
                }
            }

            return null;
        }

        private static IEnumerable<string> FindItemPrefabs()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ItemsFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<Item>() != null)
                {
                    yield return path;
                }
            }
        }

        private static bool SetLoop(string path, AmbientLoopKind kind)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out AmbientLoopSource source))
                {
                    source = root.AddComponent<AmbientLoopSource>();
                }
                else if (source.Kind == kind)
                {
                    return false;
                }

                var serialized = new SerializedObject(source);
                serialized.FindProperty("_kind").enumValueIndex = (int)kind;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool SetMaterial(string path, ItemCollisionMaterial material)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out NoisyCollision noisy))
                {
                    noisy = root.AddComponent<NoisyCollision>();
                }
                else if (noisy.Material == material)
                {
                    return false;
                }

                var serialized = new SerializedObject(noisy);
                serialized.FindProperty("_material").enumValueIndex = (int)material;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
