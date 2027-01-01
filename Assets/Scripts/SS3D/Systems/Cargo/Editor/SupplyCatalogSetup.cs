#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the shipped supply catalog (cargo.md §2, §12): /tg/'s packs at its prices, built only from items the
    /// game has. An existing asset is never rewritten: edit it in the Inspector, and never let a pack sell back for more than it
    /// costs (ExportTests). This table only seeds a missing asset.
    /// </summary>
    public static class SupplyCatalogSetup
    {
        public const string CatalogPath = "Assets/Content/Data/Cargo/SupplyCatalog.asset";

        public const string Medical = "Medical";
        public const string Engineering = "Engineering";
        public const string Security = "Security";
        public const string Supplies = "Supplies";
        public const string Goodies = "Goodies";

        /// <summary>Creates the catalog when it is missing; leaves an existing one alone.</summary>
        public static SupplyCatalog SetupAll()
        {
            SupplyCatalog existing = DB.LoadAssetAtPath<SupplyCatalog>(CatalogPath);
            if (existing != null)
            {
                return existing;
            }

            return Seed();
        }

        private static SupplyCatalog Seed()
        {
            SupplyCatalog asset = ImportedItemPrefab.EnsureAsset<SupplyCatalog>(CatalogPath);
            SupplyCatalog fresh = Build();
            fresh.name = asset.name;
            EditorUtility.CopySerialized(fresh, asset);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(asset);
            DB.SaveAssets();
            return asset;
        }

        private static SupplyCatalog Build()
        {
            string[] categories = { Medical, Engineering, Security, Supplies, Goodies };
            // Prices, contents, crate styles (crate_type), locks (access) and who may order them elsewhere than at the console
            // (access_view) are those of /tg/'s packs, less what the game doesn't have.
            List<SupplyPack> packs = new()
            {
                Pack("medical-basic", Medical, "Medical supplies crate", 800, SupplyCrateStyle.Medical,
                    "Ten medical supplies picked at random. German doctor not included.",
                    AccessLevel.None, AccessLevel.Medical, 10,
                    ("Medkit", 5), ("PortableDefibrillator", 1), ("Gauze", 2), ("Beaker", 1), ("BeakerLarge", 1), ("Syringe", 1), ("PillBottle", 1)),
                Pack("medical-defib", Medical, "Defibrillator crate", 1000, SupplyCrateStyle.Medical,
                    "Two defibrillators for bringing the recently deceased back to life.",
                    AccessLevel.None, AccessLevel.Medical, 0,
                    ("PortableDefibrillator", 2)),
                Pack("engineering-tools", Engineering, "Toolbox crate", 1000, SupplyCrateStyle.Engineering,
                    "Three mechanical and three electrical toolboxes, with the tools for them.",
                    AccessLevel.None, AccessLevel.Engineering, 0,
                    Mechanical.Concat(Mechanical).Concat(Mechanical).Concat(Electrical).Concat(Electrical).Concat(Electrical).ToArray()),
                Pack("engineering-gear", Engineering, "Engineering gear crate", 800, SupplyCrateStyle.Engineering,
                    "Three toolbelts, welding masks and hard hats, and two pairs of meson goggles.",
                    AccessLevel.None, AccessLevel.Engineering, 0,
                    ("Toolbelt", 3), ("WeldingMask", 3), ("HardHatYellow", 3), ("GogglesMeson", 2)),
                Pack("engineering-gloves", Engineering, "Insulated gloves crate", 1600, SupplyCrateStyle.Electrical,
                    "Three pairs of insulated gloves. The backbone of modern society, barely ever ordered for actual engineering.",
                    AccessLevel.None, AccessLevel.Engineering, 0,
                    ("GloveInsulated", 3)),
                // What these sheets cost at /tg/'s materials market, which the game doesn't have, with its 200 for the crate.
                Pack("engineering-materials", Engineering, "Construction materials", 800, SupplyCrateStyle.Plain,
                    "Forty steel sheets and eighty glass sheets.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("SteelSheet", 4), ("GlassSheet", 4)),
                Pack("engineering-fuel", Engineering, "Generator fuel", 2200, SupplyCrateStyle.Electrical,
                    "Ten plasma sheets for the portable generators.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("PlasmaSheet", 1)),
                Pack("engineering-wood", Engineering, "50 wood planks", 800, SupplyCrateStyle.Plain,
                    "Turn cargo's boring metal groundwork into beautiful panelled flooring and much more with fifty wooden planks!",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("WoodPlank", 50)),
                Pack("engineering-fuel-tank", Engineering, "Fuel tank crate", 320, SupplyCrateStyle.Wooden,
                    "Contains a welding fuel tank. Caution, highly flammable.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("FuelTank", 1)),
                Pack("engineering-water-tank", Engineering, "Water tank crate", 240, SupplyCrateStyle.Wooden,
                    "Contains a tank of dihydrogen monoxide. Sounds dangerous.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("WaterTank", 1)),
                Pack("engineering-cells", Engineering, "Power cell crate", 600, SupplyCrateStyle.Electrical,
                    "Looking for power overwhelming? Look no further. Contains three high-voltage power cells.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("MegacellHigh", 3)),
                Pack("engineering-pacman", Engineering, "PACMAN generator crate", 1000, SupplyCrateStyle.Engineering,
                    "Engineers can't set up the engine? Not an issue for you, once you get your hands on this generator! Takes in plasma and spits out sweet sweet energy.",
                    AccessLevel.None, AccessLevel.Engineering, 0,
                    ("PacManGenerator", 1)),
                Pack("engineering-emitters", Engineering, "Emitter crate", 1400, SupplyCrateStyle.Engineering,
                    "Two high-powered energy emitters. Locked: Command, Engineering access.",
                    AccessLevel.Command | AccessLevel.Engineering, AccessLevel.None, 0,
                    ("Emitter", 2)),
                Pack("engineering-grounding-rods", Engineering, "Grounding rod crate", 1600, SupplyCrateStyle.Electrical,
                    "Four grounding rods guaranteed to keep any uppity tesla coil's lightning under control.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("GroundingRod", 4)),
                Pack("engineering-tesla-coils", Engineering, "Tesla coil crate", 2000, SupplyCrateStyle.Electrical,
                    "Whether it's high-voltage executions or just plain old assistant electrofrying, this pack of four tesla coils can do it all!",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("TeslaCoil", 4)),
                Pack("security-armor", Security, "Armor crate", 600, SupplyCrateStyle.Security,
                    "Three vests of well-rounded, decently protective armor. Locked: Security access.",
                    AccessLevel.Security, AccessLevel.None, 0,
                    ("ArmorVestSecurity", 3)),
                Pack("security-helmets", Security, "Helmets crate", 600, SupplyCrateStyle.Security,
                    "Three standard-issue brain buckets. Locked: Security access.",
                    AccessLevel.Security, AccessLevel.None, 0,
                    ("HelmetSecurity", 3)),
                // For /tg/'s disablers.
                Pack("security-tasers", Security, "Taser crate", 600, SupplyCrateStyle.Security,
                    "Three tasers. Locked: Security access.",
                    AccessLevel.Security, AccessLevel.None, 0,
                    ("Taser", 3)),
                Pack("security-lasers", Security, "Laser rifle crate", 800, SupplyCrateStyle.Plasma,
                    "Three laser rifles, for when the going gets tough. Locked: Armory access.",
                    AccessLevel.Armory, AccessLevel.None, 0,
                    ("LaserRifle", 3)),
                Pack("security-batons", Security, "Stun batons crate", 600, SupplyCrateStyle.Plain,
                    "Three stun batons. Batteries included.",
                    AccessLevel.None, AccessLevel.Security, 0,
                    ("StunBaton", 3)),
                Pack("supplies-oxygen", Supplies, "Internals crate", 400, SupplyCrateStyle.Oxygen,
                    "Three gas masks, three emergency oxygen tanks and three large oxygen tanks.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("FacewearGasMask", 3), ("EmergencyOxygenTank", 3), ("OxygenTank", 3)),
                Pack("supplies-lighting", Supplies, "Replacement lights", 400, SupplyCrateStyle.Electrical,
                    "Three boxes of replacement lights: forty-two tubes and twenty-one bulbs.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("LightBoxMixed", 3)),
                Pack("supplies-janitorial", Supplies, "Janitorial supplies", 400, SupplyCrateStyle.Plain,
                    "Three buckets, caution signs and cleaner grenades, with a mop, a push broom, a trash bag and space cleaner.",
                    AccessLevel.None, AccessLevel.Service, 0,
                    ("Bucket", 3), ("Mop", 1), ("PushBroom", 1), ("WetFloorSign", 3), ("TrashBag", 1), ("SpaceCleaner", 1), ("CleanerGrenade", 3)),
                Pack("supplies-janitorial-cart", Supplies, "Janitorial cart and galoshes", 800, SupplyCrateStyle.Plain,
                    "A cart for the Janitor's kit, with a pair of galoshes.",
                    AccessLevel.None, AccessLevel.Service, 0,
                    ("JanitorialCart", 1), ("ShoeGaloshes", 1)),
                Pack("supplies-cleanbot", Supplies, "Robotics assembly crate", 600, SupplyCrateStyle.Science,
                    "Four proximity sensors, two medkits, health scanners, toolboxes and hard hats, and the parts of two cleanbots. Locked: Science access.",
                    AccessLevel.Science, AccessLevel.None, 0,
                    ("ProximitySensor", 6), ("HealthScanner", 2), ("HardHatYellow", 2), ("Medkit", 2), ("ToolboxBlue", 2), ("Bucket", 2), ("RobotArm", 2)),
                // Service's in /tg/, which has no Supply tab; its crate type is the large wooden one.
                SupplyPack.Create("supplies-mulebot", Supplies, "MULEbot crate", 800, null,
                    description: "Quartermaster not doing the job? Replace them with this tireless worker, today! Contains one MULEbot, delivered beside its crate.",
                    crateStyle: SupplyCrateStyle.Wooden, department: Department.Service, creature: "mulebot"),
                // For the one refill of a vending machine in /tg/'s.
                Pack("supplies-snacks", Supplies, "Snack supply crate", 400, SupplyCrateStyle.Plain,
                    "Donk pockets and a few cans. The number one dentist recommended order!",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("DonkPocket", 6), ("SodaCanCola", 3), ("SodaCanTonic", 3)),
                Pack("supplies-cargo", Supplies, "Cargo supplies crate", 350, SupplyCrateStyle.Plain,
                    "Sold everything that wasn't bolted down? Get right back to work with stamps, a universal scanner, a destination tagger, a hand labeler and some package wrapping.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("StampAccepted", 1), ("StampDenied", 1), ("UniversalScanner", 1), ("DestinationTagger", 1), ("HandLabeler", 1), ("PackageWrapper", 1)),
                Pack("supplies-toner", Supplies, "Toner crate", 400, SupplyCrateStyle.Plain,
                    "Spent too much ink printing pictures? Fret not, with these six toner refills.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("TonerCartridge", 6)),
                Pack("supplies-parts", Supplies, "Part replacer crate", 600, SupplyCrateStyle.Plain,
                    "A rapid part exchange device, with ten of each basic machine part.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("RapidPartExchangeDevice", 1), ("Capacitor", 10), ("ScanningModule", 10), ("Manipulator", 10), ("MicroLaser", 10), ("MatterBin", 10)),
                Pack("supplies-boombox", Supplies, "Boombox crate", 600, SupplyCrateStyle.Plain,
                    "A top of the line boombox, for you, and possibly even your coworkers, to enjoy.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("Boombox", 1)),
                Pack("supplies-ids", Supplies, "Grey ID card crate", 600, SupplyCrateStyle.Plain,
                    "Seven cheap ID cards. They come in every colour you can imagine, as long as it's grey.",
                    AccessLevel.None, AccessLevel.None, 0,
                    ("IDCard", 7)),
                Pack("supplies-empty", Supplies, "Empty crate", 280, SupplyCrateStyle.Plain,
                    "It's an empty crate, for all your storage needs.",
                    AccessLevel.None, AccessLevel.None, 0),

                // /tg/'s goodies.dm, at its prices, as far as the game has them.
                Goody("goody-gloves", "Insulated gloves", 400, "The backbone of modern society. Barely ever ordered for actual engineering.",
                    AccessLevel.None, ("GloveInsulated", 1)),
                Goody("goody-medkit", "First aid kit", 150, "A medkit, for healing most types of bodily harm.",
                    AccessLevel.None, ("Medkit", 1)),
                Goody("goody-toolbox", "Mechanical toolbox", 150, "A fully stocked mechanical toolbox, for when you are too lazy to just print them out.",
                    AccessLevel.None, Mechanical),
                Goody("goody-medipens", "Medipen two-pak", 100, "Two epinephrine medipens, for a friend in need.",
                    AccessLevel.None, ("EpinephrineMedipen", 2)),
                Goody("goody-mug", "Coffee mug", 25, "A plain mug to drink your coffee from.",
                    AccessLevel.None, ("Mug", 1)),
                Goody("goody-laser", "Laser rifle", 600, "One laser rifle. Only Security can buy it.",
                    AccessLevel.Security, ("LaserRifle", 1)),
                Goody("goody-shotgun", "Double-barrelled shotgun", 1800, "A beautiful antique, sold by request. Only Security can buy it.",
                    AccessLevel.Security, ("DoubleBarrelShotgun", 1)),
                Goody("goody-clear-pda", "Clear PDA", 100000, "Showcase your status as a collector of fine, see-through electronics.",
                    AccessLevel.None, ("ClearPDA", 1)),
            };

            return SupplyCatalog.Create(categories, packs);
        }

        /// <summary>A toolbox and what comes in it, in that order (<see cref="SupplyPack.FillsBoxes"/>).</summary>
        private static (string Item, int Count)[] Mechanical =>
            new (string Item, int Count)[] { ("ToolboxBlue", 1), ("ScrewdriverBlue", 1), ("Wrench", 1), ("Welder", 1), ("Crowbar", 1), ("Wirecutters", 1) };

        private static (string Item, int Count)[] Electrical =>
            new (string Item, int Count)[] { ("ToolboxBlue", 1), ("ScrewdriverBlue", 1), ("Wirecutters", 1), ("TRayScanner", 1), ("Crowbar", 1), ("ElectricalCable", 1) };

        private static SupplyPack Pack(string id, string category, string name, int cost, SupplyCrateStyle style,
            string description, AccessLevel lockAccess, AccessLevel buyAccess, int picks, params (string Item, int Count)[] contents)
        {
            // Of /tg/'s goods with coupons that aren't goodies, Cargo sells one.
            return SupplyPack.Create(id, category, name, cost, References(contents), lockAccess, description, style,
                department: DepartmentOf(id, category), buyAccess: buyAccess, picks: picks, fillsBoxes: id == "engineering-tools",
                coupons: id == "supplies-oxygen" ? CouponRarity.Uncommon : CouponRarity.None);
        }

        private static List<ObjectAssetReference> References((string Item, int Count)[] contents)
        {
            List<ObjectAssetReference> references = new();
            foreach ((string item, int count) in contents)
            {
                ObjectAssetReference reference = CargoRecipeKit.LoadReference(item);
                for (int i = 0; i < count; i++)
                {
                    references.Add(reference);
                }
            }

            return references;
        }

        private static SupplyPack Goody(string id, string name, int cost, string description, AccessLevel buyAccess,
            params (string Item, int Count)[] contents)
        {
            return SupplyPack.Create(id, Goodies, name, cost, References(contents), description: description, goody: true, buyAccess: buyAccess,
                coupons: CouponRarity.Standard, fillsBoxes: id == "goody-toolbox");
        }

        /// <summary>Who may have it free: /tg/'s <c>associated_cargo_groups</c>, where its lights and janitor's packs are Service's.</summary>
        private static Department DepartmentOf(string id, string category) => id switch
        {
            "supplies-lighting" or "supplies-janitorial" or "supplies-janitorial-cart" or "supplies-cargo" or "supplies-boombox"
                or "supplies-ids" or "supplies-empty" => Department.Service,
            "supplies-cleanbot" or "supplies-parts" => Department.Science,
            _ => category switch
            {
                Medical => Department.Medical,
                Engineering => Department.Engineering,
                Security => Department.Security,
                _ => Department.None,
            },
        };
    }
}
#endif
