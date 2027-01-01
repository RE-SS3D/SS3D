#if UNITY_EDITOR
using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the shipped supply catalog (cargo.md §2, §12). Packs are built only from items the game has
    /// and priced for the 3000 cr starting budget: a few sit over the 500 cr approval threshold, and the Security
    /// ones (and the defibrillator) are ID-locked. Each pack names its crate style. Prices and contents are a
    /// balancing pass (never less than the pack sells back for: ExportTests), so an existing asset is never rewritten: edit it in the Inspector. This table only seeds a
    /// missing asset.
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
            // Crate styles follow tgstation's packs (crate_type): medical gear in medical crates, weapons in weapons
            // crates, food in a freezer. Construction materials come nailed into a wooden crate, as tg's bulky packs
            // do. Locked packs open for the orderer or the department; both weapons packs sit over the approval
            // threshold, so no one gets one without Command's say.
            List<SupplyPack> packs = new()
            {
                Pack("medical-basic", Medical, "Medical supplies", 350, SupplyCrateStyle.Medical,
                    "Two medkits, a health scanner and gauze for the medbay shelves.",
                    ("Medkit", 2), ("HealthScanner", 1), ("Gauze", 2)),
                Pack("medical-trauma", Medical, "Trauma response kit", 300, SupplyCrateStyle.Medical,
                    "Brute and burn patches and gauze, for when the clinic runs dry.",
                    ("BrutePatch", 4), ("BurnPatch", 4), ("Gauze", 2)),
                Pack("medical-defib", Medical, "Portable defibrillator", 800, SupplyCrateStyle.Medical,
                    "A portable defibrillator with a spare scanner and patches. Heart stopped? Start here. Locked: Medical access.",
                    AccessLevel.Medical, ("PortableDefibrillator", 1), ("HealthScanner", 1), ("MedicalPatch", 2)),

                Pack("engineering-tools", Engineering, "Engineering toolkit", 400, SupplyCrateStyle.Engineering,
                    "Two toolboxes with a wrench, crowbar, wirecutters and screwdriver each.",
                    ("ToolboxBlue", 2), ("Wrench", 2), ("Crowbar", 2), ("Wirecutters", 2), ("ScrewdriverBlue", 2)),
                Pack("engineering-materials", Engineering, "Construction materials", 750, SupplyCrateStyle.Wooden,
                    "Steel and glass sheets and rods for building and repairs. Nailed shut: bring a crowbar.",
                    ("SteelSheet", 4), ("GlassSheet", 4), ("SteelRod", 2)),
                // /tg/'s materials market sells a sheet for 200, and Central buys it back for 80; the crate runs a generator for an hour at its first level.
                Pack("engineering-fuel", Engineering, "Generator fuel", 2000, SupplyCrateStyle.Electrical,
                    "Ten plasma sheets for the portable generators.",
                    ("PlasmaSheet", 1)),
                Pack("engineering-hazard", Engineering, "Hazard gear", 450, SupplyCrateStyle.Radiation,
                    "Insulated gloves, hard hats, welding masks, meson goggles and welders.",
                    ("GloveInsulated", 2), ("HardHatYellow", 2), ("WeldingMask", 2), ("GogglesMeson", 2), ("Welder", 2)),

                Pack("security-armor", Security, "Riot armor", 1000, SupplyCrateStyle.Security,
                    "Armored vests, helmets and HUD glasses. Locked: Security access.",
                    AccessLevel.Security, ("ArmorVestSecurity", 3), ("HelmetSecurity", 3), ("GlassesSecurityHud", 2)),
                Pack("security-sidearms", Security, "Security sidearms", 900, SupplyCrateStyle.Weapons,
                    "Three security pistols. Locked: Security access.",
                    AccessLevel.Security, ("SecurityPistol", 3)),
                Pack("security-tasers", Security, "Taser crate", 1000, SupplyCrateStyle.Weapons,
                    "Three tasers. Locked: Security access.",
                    AccessLevel.Security, ("Taser", 3)),

                Pack("supplies-oxygen", Supplies, "Emergency oxygen", 300, SupplyCrateStyle.Oxygen,
                    "Emergency oxygen tanks and gas masks, for the day the hull goes.",
                    ("EmergencyOxygenTank", 4), ("FacewearGasMask", 4)),
                // /tg/'s "Replacement Lights" and "Janitorial Supplies Crate", at their CARGO_CRATE_VALUE * 2; its cart crate below is * 4.
                Pack("supplies-lighting", Supplies, "Replacement lights", 400, SupplyCrateStyle.Electrical,
                    "Three boxes of replacement lights: forty-two tubes and twenty-one bulbs.",
                    ("LightBoxMixed", 3)),
                Pack("supplies-janitorial", Supplies, "Janitorial supplies", 400, SupplyCrateStyle.Plain,
                    "Three buckets, caution signs and cleaner grenades, with a mop, a push broom, a trash bag and space cleaner.",
                    ("Bucket", 3), ("Mop", 1), ("PushBroom", 1), ("WetFloorSign", 3), ("TrashBag", 1), ("SpaceCleaner", 1),
                    ("CleanerGrenade", 3)),
                Pack("supplies-janitorial-cart", Supplies, "Janitorial cart and galoshes", 800, SupplyCrateStyle.Plain,
                    "A cart for the Janitor's kit, with a pair of galoshes. The cart is delivered beside its crate.",
                    ("JanitorialCart", 1), ("ShoeGaloshes", 1)),
                Pack("supplies-cleanbot", Supplies, "Cleanbot parts", 600, SupplyCrateStyle.Electrical,
                    "Proximity sensors and robot arms. Bring your own buckets.",
                    AccessLevel.Science, ("ProximitySensor", 4), ("RobotArm", 2)),
                // Service's in /tg/, which has no Supply tab; its crate type is the large wooden one.
                SupplyPack.Create("supplies-mulebot", Supplies, "MULEbot crate", 800, null,
                    description: "Quartermaster not doing the job? Replace them with this tireless worker, today! Contains one MULEbot, delivered beside its crate.",
                    crateStyle: SupplyCrateStyle.Wooden, department: Department.Service, creature: "mulebot"),
                Pack("supplies-snacks", Supplies, "Snack crate", 350, SupplyCrateStyle.Freezer,
                    "Donk pockets and a few cans, kept cold.",
                    ("DonkPocket", 6), ("SodaCanCola", 3), ("SodaCanTonic", 3)),

                // /tg/'s goodies.dm, at its prices, as far as the game has them.
                Goody("goody-gloves", "Insulated gloves", 400, "The backbone of modern society. Barely ever ordered for actual engineering.",
                    AccessLevel.None, ("GloveInsulated", 1)),
                Goody("goody-medkit", "First aid kit", 150, "A medkit, for healing most types of bodily harm.",
                    AccessLevel.None, ("Medkit", 1)),
                Goody("goody-toolbox", "Mechanical toolbox", 150, "A fully stocked mechanical toolbox, for when you are too lazy to just print them out.",
                    AccessLevel.None, ("ToolboxBlue", 1), ("ScrewdriverBlue", 1), ("Wrench", 1), ("Welder", 1), ("Crowbar", 1), ("Wirecutters", 1)),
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

        private static SupplyPack Pack(string id, string category, string name, int cost, SupplyCrateStyle style,
            string description, params (string Item, int Count)[] contents) =>
            Pack(id, category, name, cost, style, description, AccessLevel.None, contents);

        private static SupplyPack Pack(string id, string category, string name, int cost, SupplyCrateStyle style,
            string description, AccessLevel lockAccess, params (string Item, int Count)[] contents)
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

            // Of /tg/'s goods with coupons that aren't goodies, Cargo sells one.
            return SupplyPack.Create(id, category, name, cost, references, lockAccess, description, style, department: DepartmentOf(id, category),
                coupons: id == "supplies-oxygen" ? CouponRarity.Uncommon : CouponRarity.None);
        }

        private static SupplyPack Goody(string id, string name, int cost, string description, AccessLevel buyAccess,
            params (string Item, int Count)[] contents)
        {
            SupplyPack pack = Pack(id, Goodies, name, cost, SupplyCrateStyle.Plain, description, contents);
            return SupplyPack.Create(id, Goodies, name, cost, pack.Contents, description: description, goody: true, buyAccess: buyAccess,
                coupons: CouponRarity.Standard);
        }

        /// <summary>Who may have it free: /tg/'s <c>associated_cargo_groups</c>, where its lights and janitor's packs are Service's.</summary>
        private static Department DepartmentOf(string id, string category) => id switch
        {
            "supplies-lighting" or "supplies-janitorial" or "supplies-janitorial-cart" => Department.Service,
            "supplies-cleanbot" => Department.Science,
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
