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
    /// ones are locked to Security access. Prices and contents are a balancing pass, so an existing asset is never
    /// rewritten: edit it in the Inspector, or call <see cref="Reseed"/> to rebuild it from this table.
    /// </summary>
    public static class SupplyCatalogSetup
    {
        public const string CatalogPath = "Assets/Content/Data/Cargo/SupplyCatalog.asset";

        public const string Medical = "Medical";
        public const string Engineering = "Engineering";
        public const string Security = "Security";
        public const string Supplies = "Supplies";

        /// <summary>Creates the catalog when it is missing; leaves an existing one alone.</summary>
        public static SupplyCatalog SetupAll()
        {
            SupplyCatalog existing = DB.LoadAssetAtPath<SupplyCatalog>(CatalogPath);
            if (existing != null)
            {
                return existing;
            }

            return Reseed();
        }

        /// <summary>Overwrites the catalog asset with this table (GUID and references to it survive).</summary>
        public static SupplyCatalog Reseed()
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
            string[] categories = { Medical, Engineering, Security, Supplies };
            List<SupplyPack> packs = new()
            {
                Pack("medical-basic", Medical, "Medical supplies", 350,
                    "Two medkits, a health scanner and gauze for the medbay shelves.",
                    ("Medkit", 2), ("HealthScanner", 1), ("Gauze", 2)),
                Pack("medical-trauma", Medical, "Trauma response kit", 300,
                    "Brute and burn patches and gauze, for when the clinic runs dry.",
                    ("BrutePatch", 4), ("BurnPatch", 4), ("Gauze", 2)),
                Pack("medical-defib", Medical, "Portable defibrillator", 800,
                    "A portable defibrillator with a spare scanner and patches. Heart stopped? Start here.",
                    ("PortableDefibrillator", 1), ("HealthScanner", 1), ("MedicalPatch", 2)),

                Pack("engineering-tools", Engineering, "Engineering toolkit", 400,
                    "Two toolboxes with a wrench, crowbar, wirecutters and screwdriver each.",
                    ("ToolboxBlue", 2), ("Wrench", 2), ("Crowbar", 2), ("Wirecutters", 2), ("ScrewdriverBlue", 2)),
                Pack("engineering-materials", Engineering, "Construction materials", 600,
                    "Steel and glass sheets and rods for building and repairs.",
                    ("SteelSheet", 4), ("GlassSheet", 4), ("SteelRod", 2)),
                Pack("engineering-hazard", Engineering, "Hazard gear", 450,
                    "Insulated gloves, hard hats, welding masks, meson goggles and welders.",
                    ("GloveInsulated", 2), ("HardHatYellow", 2), ("WeldingMask", 2), ("GogglesMeson", 2), ("Welder", 2)),

                Pack("security-armor", Security, "Riot armor", 700,
                    "Armored vests, helmets and HUD glasses. Locked: Security access.",
                    AccessLevel.Security, ("ArmorVestSecurity", 3), ("HelmetSecurity", 3), ("GlassesSecurityHud", 2)),
                Pack("security-sidearms", Security, "Security sidearms", 900,
                    "Three security pistols. Locked: Security access.",
                    AccessLevel.Security, ("SecurityPistol", 3)),
                Pack("security-tasers", Security, "Taser crate", 450,
                    "Three tasers. Locked: Security access.",
                    AccessLevel.Security, ("Taser", 3)),

                Pack("supplies-oxygen", Supplies, "Emergency oxygen", 250,
                    "Emergency oxygen tanks and gas masks, for the day the hull goes.",
                    ("EmergencyOxygenTank", 4), ("FacewearGasMask", 4)),
                Pack("supplies-lighting", Supplies, "Lighting replacements", 200,
                    "Light tubes and bulbs.",
                    ("LightTube", 6), ("LightBulb", 6)),
                Pack("supplies-snacks", Supplies, "Snack crate", 150,
                    "Donk pockets and a few cans.",
                    ("DonkPocket", 6), ("SodaCanCola", 3), ("SodaCanTonic", 3)),
            };

            return SupplyCatalog.Create(categories, packs);
        }

        private static SupplyPack Pack(string id, string category, string name, int cost, string description,
            params (string Item, int Count)[] contents) =>
            Pack(id, category, name, cost, description, AccessLevel.None, contents);

        private static SupplyPack Pack(string id, string category, string name, int cost, string description,
            AccessLevel lockAccess, params (string Item, int Count)[] contents)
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

            return SupplyPack.Create(id, category, name, cost, references, lockAccess, description);
        }
    }
}
#endif
