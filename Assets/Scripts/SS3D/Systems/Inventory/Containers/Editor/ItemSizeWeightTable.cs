#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Single source of truth for item size tier and weight (plans/item-size-weight-balance.plan.md).
    /// Edit this table, not the prefabs: <see cref="ItemSizeWeightRecipe"/> reapplies it on every run
    /// and <c>ItemSizeWeightTableTests</c> fails when a prefab drifts. Weight is roughly kilograms,
    /// always a multiple of 0.1 (the storage panel shows one decimal), and is per unit for stacks.
    /// Tiers follow Documents/design/inventory-storage.md §4.
    /// </summary>
    public static class ItemSizeWeightTable
    {
        public const string ItemsRoot = "Assets/Content/WorldObjects/Items/";

        public readonly struct Entry
        {
            public readonly string Path;
            public readonly SizeClass Size;
            public readonly float Weight;
            public readonly bool FixedStackWeight;

            public Entry(string path, SizeClass size, float weight, bool fixedStackWeight = false)
            {
                Path = path;
                Size = size;
                Weight = weight;
                FixedStackWeight = fixedStackWeight;
            }

            /// <summary>Asset path of the prefab, e.g. <c>Assets/Content/WorldObjects/Items/Clothing/Backpack.prefab</c>.
            /// A path that starts with <c>Assets/</c> is an item kept outside <see cref="ItemsRoot"/>.</summary>
            public string PrefabPath => (Path.StartsWith("Assets/") ? Path : ItemsRoot + Path) + ".prefab";
        }

        /// <summary>Grid, ceiling and readout for a container that is not owned by <see cref="StorageContainerPrefabSetup"/>
        /// because its open/close flags must stay as authored (medkit, toolbox).</summary>
        public readonly struct ContainerEntry
        {
            public readonly string Path;
            public readonly Vector2Int Size;
            public readonly SizeClass MaxSizeClass;
            public readonly float MaxWeight;

            public ContainerEntry(string path, int width, int height, SizeClass maxSizeClass, float maxWeight)
            {
                Path = path;
                Size = new Vector2Int(width, height);
                MaxSizeClass = maxSizeClass;
                MaxWeight = maxWeight;
            }

            public string PrefabPath => ItemsRoot + Path + ".prefab";
        }

        /// <summary>Item prefabs under <see cref="ItemsRoot"/> that deliberately have no entry.</summary>
        public static readonly IReadOnlyList<string> Exempt = new[]
        {
            "Doodad",
        };

        public static readonly IReadOnlyList<Entry> Entries = new Entry[]
        {
            new("Functional/Generic/Identification/IDCard", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Identification/SecurityIDCard", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Command/NuclearAuthenticationDisk", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/DataDisks/DataDisk", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/CargoCoupon", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/MailEnvelope", SizeClass.Small, 0.4f),
            new("Functional/Generic/MailLetter", SizeClass.Small, 0.2f),
            new("Functional/Generic/SpaceCash", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/DataDisks/DataDiskCargo", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/DataDisks/DataDiskChiefEngineer", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/BrutePatch", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/BurnPatch", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/MedicalPatch", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/Gauze", SizeClass.Tiny, 0.1f),
            // Smoking (/tg/ cigarettes.dm, lighter.dm, fancy.dm): all tiny.
            new("Consumable/Chemical/Drugs/Cigar", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/CigarButt", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/Cigarette", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/CigaretteButt", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/CigarettePack", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/SyndicateCigarette", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Drugs/SyndicateCigarettePack", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/ZippoLighter", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Snacks/DonkPocket", SizeClass.Tiny, 0.2f),
            // /tg/: grown produce is small, the peel tiny (code/modules/hydroponics/grown/banana.dm).
            new("Consumable/Food/General/Fruit/Banana", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Fruit/BananaPeel", SizeClass.Tiny, 0.1f),
            // Food's sizes are /tg/'s where it has the food (code/modules/food_and_drinks/food/).
            new("Consumable/Food/General/Fruit/Apple", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Fruit/Cherry", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Fruit/Lemon", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Fruit/Lime", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Fruit/Orange", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Fruit/Pumpkin", SizeClass.Normal, 2.0f),
            new("Consumable/Food/General/Grain/Baguette", SizeClass.Normal, 0.5f),
            new("Consumable/Food/General/Grain/BreadLoaf", SizeClass.Small, 0.5f),
            new("Consumable/Food/General/Grain/BreadSlice", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Grain/DoughRound", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Grain/DoughFlat", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Grain/Tortilla", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Dessert/ChocolateChipCookie", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Meat/BoneloafRaw", SizeClass.Small, 0.6f),
            new("Consumable/Food/General/Meat/BoneloafCooked", SizeClass.Small, 0.6f),
            new("Consumable/Food/General/Meat/DrumstickRaw", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Meat/DrumstickCooked", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Meat/Egg", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Meat/EggCarton", SizeClass.Normal, 0.5f),
            new("Consumable/Food/General/Meat/BurgerPattyRaw", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Meat/BurgerPattyCooked", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Meat/SteakRaw", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Meat/SteakCooked", SizeClass.Small, 0.4f),
            new("Consumable/Food/General/Snacks/PopcornBucket", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Snacks/SpaceFriesBucket", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Meat/SteakRawBone", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Meat/SteakCookedBone", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Meat/BoneloafBone", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Meat/DrumstickBone", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Snacks/FourNoRaisins", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Snacks/Chips", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Snacks/ChocolateBar", SizeClass.Tiny, 0.1f),
            new("Consumable/Food/General/Snacks/Popcorn", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Snacks/SpaceFries", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Snacks/SpaceTwinkie", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Vegetables/Potato", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Wheat", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Meatwheat", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Carrot", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Parsnip", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Cabbage", SizeClass.Small, 0.5f),
            new("Consumable/Food/General/Produce/WhiteBeet", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/RedBeet", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Onion", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/RedOnion", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Garlic", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Watermelon", SizeClass.Normal, 1.5f),
            new("Consumable/Food/General/Produce/Holymelon", SizeClass.Normal, 1.5f),
            new("Consumable/Food/General/Produce/Mimana", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/CoffeeBean", SizeClass.Normal, 0.5f),
            new("Consumable/Food/General/Produce/Glowshroom", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Glowcap", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Shadowshroom", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/PlumpHelmet", SizeClass.Small, 0.2f),
            new("Consumable/Food/General/Produce/Reishi", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/AmbrosiaVulgaris", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/AmbrosiaDeus", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/AmbrosiaGaia", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Cannabis", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Lifeweed", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/Deathweed", SizeClass.Small, 0.1f),
            new("Consumable/Food/General/Produce/OmegaWeed", SizeClass.Small, 0.1f),
            // /tg/ deadmouse: a tiny item (npcs.md §8).
            new("Assets/Content/WorldObjects/Entities/Creatures/Animals/Mammals/Rat/DeadRatGrey", SizeClass.Tiny, 0.2f),
            new("Assets/Content/WorldObjects/Entities/Creatures/Animals/Mammals/Rat/DeadRatBrown", SizeClass.Tiny, 0.2f),
            // /tg/: both are normal (code/game/objects/items/mop.dm, reagent_containers/cups/_cup.dm).
            new("Functional/Tools/Custodial/Mop", SizeClass.Normal, 1.0f),
            new("Functional/Tools/Custodial/TrashBag", SizeClass.Normal, 0.5f),
            new("Functional/Tools/Logistics/BoxCutter", SizeClass.Small, 0.5f),
            new("Functional/Tools/Logistics/CardboardTube", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Logistics/DestinationTagger", SizeClass.Small, 0.4f),
            new("Functional/Tools/Logistics/DisposalConstruct", SizeClass.Huge, 40f),
            // /tg/ (handlabeler.dm, photocopier.dm): the labeler and a toner cartridge are small, the roll of labels tiny.
            new("Functional/Tools/Logistics/HandLabeler", SizeClass.Small, 0.4f),
            new("Functional/Tools/Logistics/BountyCube", SizeClass.Normal, 1f),
            new("Functional/Tools/Logistics/HandLabelerRefill", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Logistics/TonerCartridge", SizeClass.Small, 0.4f),
            new("Functional/Tools/Logistics/UniversalScanner", SizeClass.Small, 0.4f),
            new("Functional/Tools/Logistics/PackageWrapper", SizeClass.Normal, 0.5f, fixedStackWeight: true),
            new("Functional/Tools/Logistics/Parcel", SizeClass.Normal, 1.0f),
            new("Functional/Tools/Logistics/ParcelBulky", SizeClass.Bulky, 4.0f),
            new("Functional/Tools/Logistics/ParcelHuge", SizeClass.Huge, 8.0f),
            new("Functional/Tools/Logistics/ParcelSmall", SizeClass.Small, 0.5f),
            new("Functional/Tools/Logistics/RapidPipeDispenser", SizeClass.Normal, 2.0f),
            new("Functional/Storage/Substances/Bucket", SizeClass.Normal, 0.8f),
            new("Functional/Tools/Security/Handcuffs", SizeClass.Small, 0.5f),
            new("Functional/Tools/Science/ProximitySensor", SizeClass.Small, 0.2f),
            new("Functional/Parts/Robotics/RobotArm", SizeClass.Normal, 1.5f),
            new("Functional/Materials/GlassShard", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Poster", SizeClass.Small, 0.1f),
            new("Functional/Generic/Paper/Paper", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Paper/PenBlack", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Paper/PenBlue", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Paper/PenRed", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Paper/PaperBundle", SizeClass.Tiny, 0.1f),
            new("Functional/Generic/Paper/PaperBin", SizeClass.Small, 0.6f),
            new("Functional/Generic/Paper/Clipboard", SizeClass.Small, 0.3f),
            new("Functional/Generic/Stamps/Stamp", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampAccepted", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampDenied", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampCaptain", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampCE", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampCentcom", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampClown", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampCMO", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampHOP", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampHOS", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampMime", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampQM", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampRD", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampSyndicate", SizeClass.Tiny, 0.2f),
            new("Functional/Generic/Stamps/StampWarden", SizeClass.Tiny, 0.2f),
            new("Clothing/Sunglasses", SizeClass.Small, 0.1f),
            new("Cosmetic/BikeHorn/BikeHorn", SizeClass.Small, 0.2f),
            new("Clothing/Headset", SizeClass.Small, 0.2f),
            new("Clothing/TruckerCap", SizeClass.Small, 0.2f),
            new("Clothing/GloveInsulated", SizeClass.Small, 0.3f),
            new("Functional/Storage/Substances/Mug", SizeClass.Small, 0.3f),
            new("Functional/Storage/Substances/Beaker", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/ReagentBottle", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/BottleEZNutriment", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/BottleLeft4Zed", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/BottleRobustHarvest", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/BottleWeedKiller", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/BottlePestKiller", SizeClass.Small, 0.1f),
            new("Functional/Storage/Substances/SpaceCleaner", SizeClass.Small, 0.4f),
            new("Functional/Storage/Substances/BeakerLarge", SizeClass.Small, 0.2f),
            new("Functional/Storage/Substances/WaterJug", SizeClass.Huge, 19f),
            new("Functional/Storage/Substances/DrinkingGlass", SizeClass.Small, 0.3f),
            new("Functional/Storage/Substances/CocktailShaker", SizeClass.Small, 0.4f),
            new("Consumable/Food/Drinks/Soda/SodaCanGeneric", SizeClass.Small, 0.4f),
            new("Consumable/Food/Drinks/RobustCoffee", SizeClass.Small, 0.4f),
            new("Consumable/Food/Drinks/Alcohol/ChateauDeBatonPremiumCognac", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/OriginalFrenchWine", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/DoublebeardBeardedSpecialWine", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/Tequilla", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/TanguskaTripleDistilled", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/RobertRobustsCoffeeLiqueur", SizeClass.Small, 0.8f),
            new("Consumable/Food/Drinks/Alcohol/MagmAle", SizeClass.Small, 0.5f),
            new("Consumable/Food/Drinks/Alcohol/SpaceBeer", SizeClass.Small, 0.5f),
            new("Functional/Generic/Identification/PDA", SizeClass.Small, 0.4f),
            new("Functional/Generic/Identification/SecurityPDA", SizeClass.Small, 0.4f),
            new("Clothing/FacewearGasMask", SizeClass.Small, 0.5f),
            new("Functional/Generic/Tanks/EmergencyOxygenTank", SizeClass.Small, 0.8f),
            new("Functional/Tools/Engineering/ScrewdriverBlue", SizeClass.Small, 0.2f),
            new("Functional/Tools/Engineering/Wirecutters", SizeClass.Small, 0.3f),
            new("Functional/Tools/Engineering/Multitool", SizeClass.Small, 0.3f),
            new("Functional/Tools/Generic/FlashlightBlue", SizeClass.Small, 0.4f),
            new("Functional/Tools/Generic/Pinpointer", SizeClass.Small, 0.3f),
            new("Functional/Tools/Engineering/GeigerCounter", SizeClass.Small, 0.4f),
            new("Functional/Tools/Engineering/GasAnalyzer", SizeClass.Small, 0.3f),
            // /tg/ t_scanner: w_class SMALL, belt slot.
            new("Functional/Tools/Engineering/TRayScanner", SizeClass.Small, 0.3f),
            new("Cosmetic/Debris/AshPile", SizeClass.Small, 0.1f),
            new("Functional/Tools/Medical/Dropper", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Medical/HealthScanner", SizeClass.Small, 0.4f),
            new("Functional/Tools/Medical/PortableDefibrillator", SizeClass.Normal, 2.0f),
            new("Functional/Tools/Medical/Syringe", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Engineering/Wrench", SizeClass.Small, 0.5f),
            new("Functional/Tools/Engineering/Welder", SizeClass.Small, 0.5f),
            new("Functional/Tools/Kitchen/KitchenKnife", SizeClass.Small, 0.5f),
            new("Functional/Materials/ElectricalCable", SizeClass.Small, 0.3f, fixedStackWeight: true),
            new("Functional/Materials/ElectricalWire", SizeClass.Small, 0.3f),
            new("Functional/Materials/SteelRod", SizeClass.Small, 0.5f),
            new("Functional/Materials/WiredRod", SizeClass.Small, 0.6f),
            new("Functional/Parts/CircuitBoards/CircuitBoardCellCharger", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardMicrowave", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardJukebox", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardPacManGenerator", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardCargoPad", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardEmitter", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardSMES", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardTeslaCoil", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardGroundingRod", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardGibber", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardBlender", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardBoozeDispenser", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardSodaDispenser", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardChemicalDispenser", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardChemicalHeater", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardChemMaster", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardPhotocopier", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardBountyPad", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardCryotube", SizeClass.Small, 0.2f),
            new("Functional/Parts/CircuitBoards/CircuitBoardSleeper", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/Capacitor", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/Manipulator", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/MicroLaser", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/MatterBin", SizeClass.Small, 0.4f),
            new("Functional/Parts/MachineParts/AdvancedCapacitor", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/SuperCapacitor", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/QuadraticCapacitor", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/ScanningModule", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/AdvancedScanningModule", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/PhasicScanningModule", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/TriphasicScanningModule", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/NanoManipulator", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/PicoManipulator", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/FemtoManipulator", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/HighPowerMicroLaser", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/UltraHighPowerMicroLaser", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/QuadUltraHighPowerMicroLaser", SizeClass.Small, 0.2f),
            new("Functional/Parts/MachineParts/AdvancedMatterBin", SizeClass.Small, 0.4f),
            new("Functional/Parts/MachineParts/SuperMatterBin", SizeClass.Small, 0.4f),
            new("Functional/Parts/MachineParts/BluespaceMatterBin", SizeClass.Small, 0.4f),
            new("Functional/Tools/Science/RapidPartExchangeDevice", SizeClass.Normal, 1.5f),
            new("Functional/Parts/PowerCells/PowerCell", SizeClass.Small, 0.7f),
            new("Functional/Parts/Lights/LightBulb", SizeClass.Tiny, 0.1f),
            new("Functional/Parts/Lights/LightBulbBroken", SizeClass.Tiny, 0.1f),
            new("Functional/Parts/Lights/LightTube", SizeClass.Small, 0.2f),
            new("Functional/Parts/Lights/LightTubeBroken", SizeClass.Small, 0.1f),
            new("Functional/Tools/Engineering/Crowbar", SizeClass.Normal, 1.0f),
            new("Functional/Tools/Botany/Hatchet", SizeClass.Normal, 1.2f),
            new("Functional/Tools/Botany/Cultivator", SizeClass.Small, 0.5f),
            new("Functional/Tools/Botany/PlantBag", SizeClass.Normal, 0.5f),
            new("Functional/Tools/Botany/Spade", SizeClass.Small, 0.8f),
            new("Functional/Tools/Botany/Secateurs", SizeClass.Small, 0.3f),
            new("Functional/Tools/Botany/GeneShears", SizeClass.Small, 0.3f),
            new("Functional/Tools/Botany/PlantGraft", SizeClass.Tiny, 0.1f),
            new("Functional/Tools/Botany/PlantAnalyzer", SizeClass.Small, 0.3f),
            new("Functional/Botany/Seeds/SeedsWheat", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsMeatwheat", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsPotato", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsCarrot", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsParsnip", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsCabbage", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsWhiteBeet", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsRedBeet", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsOnion", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsRedOnion", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsGarlic", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsWatermelon", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsHolymelon", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsBanana", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsMimana", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsCoffeeBean", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsGlowshroom", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsGlowcap", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsShadowshroom", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsPlumpHelmet", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsReishi", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsAmbrosiaVulgaris", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsAmbrosiaDeus", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsAmbrosiaGaia", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsCannabis", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsLifeweed", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsDeathweed", SizeClass.Tiny, 0.1f),
            new("Functional/Botany/Seeds/SeedsOmegaWeed", SizeClass.Tiny, 0.1f),
            new("Functional/Storage/Objects/Medkits/Medkit", SizeClass.Normal, 0.6f),
            new("Functional/Storage/Objects/SurvivalBox", SizeClass.Normal, 0.5f),
            // Huge, so that a toolbox or a medkit goes in it.
            new("Functional/Storage/Objects/OrderCase", SizeClass.Huge, 2f),
            new("Consumable/Chemical/Medications/EpinephrineMedipen", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/Pill", SizeClass.Tiny, 0.1f),
            new("Consumable/Chemical/Medications/PillBottle", SizeClass.Small, 0.1f),
            new("Clothing/Backpack", SizeClass.Bulky, 0.6f),
            new("Clothing/Toolbelt", SizeClass.Bulky, 0.5f),
            new("Clothing/MedicalBelt", SizeClass.Bulky, 0.5f),
            new("Clothing/JumpsuitGrey", SizeClass.Normal, 1.0f),
            new("Clothing/ShoeHiTops", SizeClass.Normal, 0.8f),
            new("Clothing/ShoeJackboots", SizeClass.Normal, 1.2f),
            new("Clothing/SyndicateMagboots", SizeClass.Normal, 2.0f),
            new("Clothing/SyndicateHardsuitHelmet", SizeClass.Normal, 1.5f),
            // The department hardsuits weigh what the Syndicate's does.
            new("Clothing/AtmosMagboots", SizeClass.Normal, 2.0f),
            new("Clothing/AtmosHardsuitHelmet", SizeClass.Normal, 1.5f),
            new("Clothing/EngineerMagboots", SizeClass.Normal, 2.0f),
            new("Clothing/EngineerHardsuitHelmet", SizeClass.Normal, 1.5f),
            new("Clothing/MedicalMagboots", SizeClass.Normal, 2.0f),
            new("Clothing/MedicalHardsuitHelmet", SizeClass.Normal, 1.5f),
            new("Functional/Generic/FloorTile", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileGreyDark", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileWhite", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileKitchen", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileBar", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileWood", SizeClass.Normal, 0.6f),
            new("Functional/Parts/Pipes/PipeItemSupply", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemMixed", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemWaste", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurface", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceRed", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceOrange", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceYellow", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceGreen", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceCyan", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfaceBlue", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemSurfacePurple", SizeClass.Normal, 1.0f),
            new("Functional/Parts/Pipes/PipeItemHeatExchange", SizeClass.Normal, 1.0f),
            new("Functional/Generic/FloorTileCarpet", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileCarpetGrimy", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTilePlating", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileLight", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleBlack", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleBlue", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleGrey", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleGreyDark", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleOrange", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttlePurple", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleRed", SizeClass.Normal, 0.6f),
            new("Functional/Generic/FloorTileShuttleWhite", SizeClass.Normal, 0.6f),
            new("Functional/Materials/GlassSheet", SizeClass.Normal, 1.0f),
            new("Functional/Materials/GlassReinforcedSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/PlasmaSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/SilverSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/GoldSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/TitaniumSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/UraniumSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/BluespaceCrystalSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/DiamondSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/StockBlock", SizeClass.Normal, 2f),
            new("Functional/Materials/SteelSheet", SizeClass.Normal, 1.5f),
            new("Functional/Materials/SteelReinforcedSheet", SizeClass.Normal, 2.0f),
            new("Functional/Materials/WoodPlank", SizeClass.Normal, 1.0f),
            // Every weapon is at most Normal so it fits a backpack (TileMapTests.EveryWeaponFitsTheBackpack, #174);
            // rifles are the one Normal exception to the 2 kg band.
            new("Weapons/SyndicateMiniBomb", SizeClass.Normal, 0.5f),
            new("Weapons/Flashbang", SizeClass.Small, 0.4f),
            new("Weapons/Taser", SizeClass.Normal, 0.6f),
            new("Weapons/C4", SizeClass.Normal, 0.8f),
            new("Weapons/X4", SizeClass.Normal, 1.2f),
            new("Weapons/SyndicateBomb", SizeClass.Huge, 100f),
            new("Weapons/SyndicateBombBeacon", SizeClass.Small, 0.3f),
            new("Weapons/OperativeUplink", SizeClass.Small, 0.3f),
            new("Weapons/IonRifle", SizeClass.Normal, 2.5f),
            new("Weapons/LaserRifle", SizeClass.Normal, 2.5f),
            new("Weapons/M4", SizeClass.Normal, 3.5f),
            new("Weapons/M16A1", SizeClass.Normal, 3.5f),
            new("Weapons/C20R", SizeClass.Normal, 2.4f),
            // The debug double-barrel and its shells (DoubleBarrelShotgunPrefabSetup). /tg/ makes shotguns bulky, but every weapon here fits the backpack (TileMapTests), so Normal like the M4.
            new("Weapons/DoubleBarrelShotgun", SizeClass.Normal, 3.4f),
            new("Weapons/ShotgunShell", SizeClass.Tiny, 0.1f),
            new("Weapons/ShotgunShellSpent", SizeClass.Tiny, 0.1f),
            new("Weapons/Stechkin", SizeClass.Small, 0.8f),
            new("Weapons/SecurityPistol", SizeClass.Small, 0.8f),
            new("Weapons/Flamethrower", SizeClass.Normal, 3.5f),
            new("Weapons/StunBaton", SizeClass.Normal, 1.0f),
            new("Weapons/TelescopicBatonBronze", SizeClass.Small, 0.6f),
            new("Weapons/MakeshiftSpear", SizeClass.Normal, 0.8f),
            new("Functional/Tools/Generic/FireExtinguisher", SizeClass.Bulky, 6.0f),
            new("Functional/Storage/Objects/ToolBoxes/ToolboxBlue", SizeClass.Bulky, 2.0f),
            new("Functional/Generic/Boombox", SizeClass.Bulky, 3.0f),
            new("Functional/Materials/WoodLog", SizeClass.Bulky, 4.0f),
            new("Clothing/SyndicateHardsuit", SizeClass.Bulky, 6.0f),
            new("Clothing/AtmosHardsuit", SizeClass.Bulky, 6.0f),
            new("Clothing/EngineerHardsuit", SizeClass.Bulky, 6.0f),
            new("Clothing/MedicalHardsuit", SizeClass.Bulky, 6.0f),
            // Job clothing (ClothingImportSetup).
            new("Clothing/JumpsuitCaptain", SizeClass.Normal, 1.0f),
            new("Clothing/JumpsuitMedical", SizeClass.Normal, 1.0f),
            new("Clothing/JumpsuitSyndicate", SizeClass.Normal, 1.0f),
            new("Clothing/CapCaptain", SizeClass.Small, 0.2f),
            new("Clothing/CapSecurity", SizeClass.Small, 0.2f),
            new("Clothing/HelmetSecurity", SizeClass.Normal, 1.0f),
            new("Clothing/HardHatYellow", SizeClass.Normal, 0.5f),
            // /tg/ utility.dm: the radiation hood is normal size, the suit bulky.
            new("Clothing/RadiationHood", SizeClass.Normal, 1.0f),
            new("Clothing/RadiationSuit", SizeClass.Bulky, 4.0f),
            new("Clothing/WeldingMask", SizeClass.Normal, 0.8f),
            new("Clothing/GlassesSecurityHud", SizeClass.Small, 0.1f),
            new("Clothing/GogglesMeson", SizeClass.Small, 0.2f),
            new("Clothing/BackpackCommand", SizeClass.Bulky, 0.6f),
            new("Clothing/BackpackMedical", SizeClass.Bulky, 0.6f),
            new("Clothing/BackpackSecurity", SizeClass.Bulky, 0.6f),
            new("Clothing/LabCoat", SizeClass.Normal, 1.0f),
            new("Clothing/ArmorVestSecurity", SizeClass.Bulky, 3.0f),
            new("Clothing/ArmorVestSyndicate", SizeClass.Bulky, 3.5f),
            new("Clothing/ShoeWorkBoots", SizeClass.Normal, 1.2f),
            new("Clothing/ShoeGaloshes", SizeClass.Normal, 0.8f),
            new("Clothing/ShoeSyndicateBoots", SizeClass.Normal, 1.2f),
            new("Clothing/GloveSyndicate", SizeClass.Small, 0.3f),
            new("Clothing/JumpsuitJanitor", SizeClass.Normal, 1.0f),
            new("Clothing/BiosuitJanitor", SizeClass.Bulky, 2.0f),
            new("Clothing/BiosuitJanitorHood", SizeClass.Normal, 0.6f),
            new("Clothing/Janibelt", SizeClass.Bulky, 0.5f),
            new("Functional/Tools/Custodial/WetFloorSign", SizeClass.Small, 0.8f),
            new("Functional/Tools/Custodial/PushBroom", SizeClass.Normal, 1.2f),
            new("Functional/Tools/Custodial/JanicartBuffer", SizeClass.Normal, 2.0f),
            new("Functional/Tools/Custodial/JanicartVacuum", SizeClass.Normal, 2.0f),
            new("Functional/Tools/Custodial/JanicartKey", SizeClass.Small, 0.1f),
            new("Functional/Tools/Custodial/LightReplacer", SizeClass.Small, 0.8f),
            new("Functional/Tools/Custodial/CleanerGrenade", SizeClass.Small, 0.4f),
            new("Functional/Storage/Objects/LightBoxBulbs", SizeClass.Normal, 0.5f),
            new("Functional/Storage/Objects/LightBoxTubes", SizeClass.Normal, 0.5f),
            new("Functional/Storage/Objects/LightBoxMixed", SizeClass.Normal, 0.5f),
            new("Functional/Generic/Tanks/OxygenTank", SizeClass.Huge, 5.0f),
            new("Functional/Generic/Tanks/PlasmaTank", SizeClass.Huge, 5.0f),
        };

        public static readonly IReadOnlyList<ContainerEntry> Containers = new ContainerEntry[]
        {
            new("Functional/Storage/Objects/Medkits/Medkit", 3, 2, SizeClass.Normal, 6f),
            new("Functional/Storage/Objects/SurvivalBox", 3, 2, SizeClass.Small, 5f),
            new("Functional/Storage/Objects/OrderCase", 7, 5, SizeClass.Huge, 200f),
            new("Consumable/Chemical/Medications/PillBottle", 5, 2, SizeClass.Tiny, 2f),
            new("Consumable/Food/General/Meat/EggCarton", 6, 2, SizeClass.Tiny, 2f),
            new("Functional/Tools/Custodial/TrashBag", 6, 5, SizeClass.Small, 10f),
            new("Functional/Tools/Botany/PlantBag", 8, 5, SizeClass.Normal, 20f),
            new("Clothing/Janibelt", 6, 1, SizeClass.Normal, 12f),
            new("Functional/Storage/Objects/LightBoxBulbs", 7, 3, SizeClass.Small, 6f),
            new("Functional/Storage/Objects/LightBoxTubes", 7, 3, SizeClass.Small, 6f),
            new("Functional/Storage/Objects/LightBoxMixed", 7, 3, SizeClass.Small, 6f),
            new("Functional/Storage/Objects/ToolBoxes/ToolboxBlue", 4, 2, SizeClass.Bulky, 12f),
        };

        public static Entry Get(string path)
        {
            foreach (Entry entry in Entries)
            {
                if (entry.Path == path)
                {
                    return entry;
                }
            }

            throw new ArgumentException($"No size/weight entry for '{path}'. Add it to ItemSizeWeightTable.", nameof(path));
        }

        public static float WeightOf(string path) => Get(path).Weight;

        public static SizeClass SizeOf(string path) => Get(path).Size;
    }
}
#endif
