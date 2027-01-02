#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the export prices (cargo.md §7), from /tg/'s <c>code/modules/cargo/exports</c>: every good of theirs the
    /// game has, at their price and with their falling prices. Steel, glass and plasma follow a stock market there; here they
    /// keep its starting price. A balancing pass, so an existing asset is never rewritten: edit it in the Inspector. This
    /// table only seeds a missing asset.
    /// </summary>
    public static class ExportCatalogSetup
    {
        public const string CatalogPath = "Assets/Content/Data/Cargo/ExportCatalog.asset";

        // /tg/ materials: 0.2 over the fifty sheets of a stack, back in eight minutes.
        private const float SheetDrop = 0.004f;
        private const float SheetRecovery = 480f;

        // Large objects, organs and plasma keep their price however many are sold.
        private const float Steady = 0f;

        /// <summary>Creates the table when it is missing; leaves an existing one alone.</summary>
        public static ExportCatalog SetupAll()
        {
            ExportCatalog existing = DB.LoadAssetAtPath<ExportCatalog>(CatalogPath);
            if (existing != null)
            {
                return existing;
            }

            ExportCatalog asset = ImportedItemPrefab.EnsureAsset<ExportCatalog>(CatalogPath);
            ExportCatalog fresh = ExportCatalog.Create(Rows());
            fresh.name = asset.name;
            EditorUtility.CopySerialized(fresh, asset);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(asset);
            DB.SaveAssets();
            return asset;
        }

        private static IEnumerable<ExportRow> Rows() => new ExportRow[]
        {
            Row("steel", "steel sheets", ExportMeasure.Steel, 5f, SheetDrop, "SteelSheet", "SteelRod", "FloorTile", "FloorTileBar",
                "FloorTileGreyDark", "FloorTileKitchen", "FloorTileLight", "FloorTilePlating", "FloorTileWhite")
                .Traded(CargoRecipeKit.LoadReference("SteelSheet"), 5000, 0),
            Row("glass", "glass sheets", ExportMeasure.Glass, 5f, SheetDrop, "GlassSheet", "GlassShard").Traded(CargoRecipeKit.LoadReference("GlassSheet"), 5000, 0),
            Row("silver", "silver sheets", ExportMeasure.Piece, 50f, SheetDrop, "SilverSheet").Traded(CargoRecipeKit.LoadReference("SilverSheet"), 1000, 25),
            Row("gold", "gold sheets", ExportMeasure.Piece, 125f, SheetDrop, "GoldSheet").Traded(CargoRecipeKit.LoadReference("GoldSheet"), 200, 62),
            Row("titanium", "titanium sheets", ExportMeasure.Piece, 125f, SheetDrop, "TitaniumSheet").Traded(CargoRecipeKit.LoadReference("TitaniumSheet"), 1000, 62),
            Row("uranium", "uranium sheets", ExportMeasure.Piece, 100f, SheetDrop, "UraniumSheet").Traded(CargoRecipeKit.LoadReference("UraniumSheet"), 200, 50),
            Row("bluespace", "bluespace crystals", ExportMeasure.Piece, 300f, SheetDrop, "BluespaceCrystalSheet").Traded(CargoRecipeKit.LoadReference("BluespaceCrystalSheet"), 50, 150),
            Row("diamond", "diamonds", ExportMeasure.Piece, 500f, SheetDrop, "DiamondSheet").Traded(CargoRecipeKit.LoadReference("DiamondSheet"), 50, 250),
            Row("plasma", "plasma sheets", ExportMeasure.Plasma, 80f, Steady, "PlasmaSheet"),
            Row("plasteel", "reinforced steel sheets", ExportMeasure.Piece, 82f, "SteelReinforcedSheet"),
            Row("reinforced-glass", "reinforced glass sheets", ExportMeasure.Piece, 4f, "GlassReinforcedSheet"),
            Row("wood", "wood planks", ExportMeasure.Piece, 10f, "WoodPlank"),
            Row("cable", "cable pieces", ExportMeasure.Piece, 0.2f, "ElectricalCable"),

            Row("crate", "crates", ExportMeasure.Crate, 200f, Steady),
            Row("wooden-crate", "wooden crates", ExportMeasure.WoodenCrate, 40f, Steady),
            Row("canister", "gas canisters", ExportMeasure.Canister, 10f, Steady, "CanisterAir", "CanisterCarbonDioxide",
                "CanisterGeneric", "CanisterNitrogen", "CanisterOxygen", "CanisterPlasma"),
            Tank("water-tank", "water tanks", 100f, 80f, "WaterTank"),
            Tank("fuel-tank", "fuel tanks", 100f, 160f, "FuelTank"),
            Row("pipe-dispenser", "disposal pipe dispensers", ExportMeasure.Each, 500f, Steady, "DisposalPipeDispenser"),
            Row("emitter", "emitters", ExportMeasure.Each, 550f, Steady, "Emitter"),
            Row("tesla-coil", "tesla coils", ExportMeasure.Each, 450f, Steady, "TeslaCoil"),
            Row("grounding-rod", "grounding rods", ExportMeasure.Each, 240f, Steady, "GroundingRod"),

            Row("toolbox", "toolboxes", ExportMeasure.Each, 4f, "ToolboxBlue"),
            Row("screwdriver", "screwdrivers", ExportMeasure.Each, 2f, "ScrewdriverBlue"),
            Row("wrench", "wrenches", ExportMeasure.Each, 2f, "Wrench"),
            Row("crowbar", "crowbars", ExportMeasure.Each, 2f, "Crowbar"),
            Row("wirecutters", "wirecutters", ExportMeasure.Each, 2f, "Wirecutters"),
            Row("welder", "welders", ExportMeasure.Each, 5f, "Welder"),
            Row("extinguisher", "fire extinguishers", ExportMeasure.Each, 15f, "FireExtinguisher"),
            Row("flashlight", "flashlights", ExportMeasure.Each, 5f, "FlashlightBlue"),
            Row("gas-analyzer", "gas analyzers", ExportMeasure.Each, 5f, "GasAnalyzer"),
            Row("t-ray", "T-ray scanners", ExportMeasure.Each, 5f, "TRayScanner"),
            Row("headset", "headsets", ExportMeasure.Each, 5f, "Headset", "HeadsetAtmospheric", "HeadsetCaptain", "HeadsetCentCom",
                "HeadsetChiefEngineer", "HeadsetChiefMedicalOfficer", "HeadsetClown", "HeadsetEngineering", "HeadsetHeadOfPersonnel",
                "HeadsetHeadOfSecurity", "HeadsetMedical", "HeadsetMime", "HeadsetQuartermaster", "HeadsetResearchDirector",
                "HeadsetScience", "HeadsetSecurity", "HeadsetService", "HeadsetSupply", "HeadsetSyndicate"),
            Row("rapid-pipe-dispenser", "rapid pipe dispensers", ExportMeasure.Each, 100f, "RapidPipeDispenser"),
            Row("data-disk", "data disks", ExportMeasure.Each, 40f, "DataDisk", "DataDiskCargo", "DataDiskChiefEngineer"),

            Row("security-helmet", "security helmets", ExportMeasure.Each, 100f, "HelmetSecurity"),
            Row("security-vest", "armor vests", ExportMeasure.Each, 100f, "ArmorVestSecurity"),
            Row("gas-mask", "gas masks", ExportMeasure.Each, 10f, "FacewearGasMask"),
            Row("space-helmet", "space helmets", ExportMeasure.Each, 30f, "EngineerHardsuitHelmet", "AtmosHardsuitHelmet",
                "MedicalHardsuitHelmet", "HelmetHardsuitOld"),
            Row("space-suit", "space suits", ExportMeasure.Each, 60f, "EngineerHardsuit", "AtmosHardsuit", "MedicalHardsuit"),
            Row("syndicate-helmet", "Syndicate space helmets", ExportMeasure.Each, 60f, "SyndicateHardsuitHelmet"),
            Row("syndicate-suit", "Syndicate space suits", ExportMeasure.Each, 120f, "SyndicateHardsuit"),
            Row("radiation-hood", "radiation hoods", ExportMeasure.Each, 20f, "RadiationHood"),
            Row("radiation-suit", "radiation suits", ExportMeasure.Each, 40f, "RadiationSuit"),
            Row("biohazard-hood", "biosuit hoods", ExportMeasure.Each, 20f, "BiosuitJanitorHood"),
            Row("biohazard-suit", "biosuits", ExportMeasure.Each, 40f, "BiosuitJanitor"),

            Row("stun-baton", "stun batons", ExportMeasure.Each, 100f, "StunBaton"),
            Row("taser", "tasers", ExportMeasure.Each, 100f, "Taser"),
            Row("laser-gun", "laser guns", ExportMeasure.Each, 200f, "LaserRifle"),
            Row("handcuffs", "handcuffs", ExportMeasure.Each, 3f, "Handcuffs"),

            Row("heart", "hearts", ExportMeasure.Each, 40f, Steady, "HumanHeart"),
            Row("eyes", "eyes", ExportMeasure.Each, 20f, Steady, "HumanEye"),
            Row("ears", "ears", ExportMeasure.Each, 20f, Steady, "HumanEarLeft", "HumanEarRight"),
            Row("liver", "livers", ExportMeasure.Each, 20f, Steady, "HumanLiver"),
            Row("lungs", "lungs", ExportMeasure.Each, 20f, Steady, "HumanLungLeft", "HumanLungRight"),
            Row("stomach", "stomachs", ExportMeasure.Each, 20f, Steady, "HumanStomach"),

            // Last, and not for what Botany grows: /tg/ buys crops through its own orders.
            Row("food", "servings of food", ExportMeasure.Food, 10f, "Apple", "Banana", "Cherry", "Lemon", "Lime", "Orange", "Pumpkin",
                "Potato"),
        };

        private static ExportRow Row(string id, string name, ExportMeasure measure, float price, params string[] goods) =>
            Row(id, name, measure, price, ExportCatalog.DefaultDrop, goods);

        private static ExportRow Row(string id, string name, ExportMeasure measure, float price, float drop, params string[] goods) =>
            ExportRow.Create(id, name, measure, price, References(goods), drop,
                drop == SheetDrop ? SheetRecovery : ExportCatalog.DefaultRecoverySeconds);

        private static ExportRow Tank(string id, string name, float price, float full, params string[] goods) =>
            ExportRow.Create(id, name, ExportMeasure.Tank, price, References(goods), Steady, contentsPrice: full);

        private static IEnumerable<ObjectAssetReference> References(string[] goods) => goods.Select(CargoRecipeKit.LoadReference);
    }
}
#endif
