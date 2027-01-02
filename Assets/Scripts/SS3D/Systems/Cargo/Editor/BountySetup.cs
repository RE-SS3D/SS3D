#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cargo.Bounties;
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Tier-B recipe for the civilian bounties (cargo.md §7a): the pad, the cube, the terminal on the station computer, the
    /// subsystem on the hub (appended last, so existing component indices are unchanged) and the table. The table is every /tg/
    /// bounty (<c>code/modules/cargo/bounties</c>) a crew can finish in a round today, at their counts and rewards: organs,
    /// crops and contraband wait until they can be had. It is a balancing pass, so an existing one is never rewritten: edit it in the Inspector.
    /// </summary>
    public static class BountySetup
    {
        public const string CatalogPath = "Assets/Content/Data/Cargo/BountyCatalog.asset";
        public const string ComputerPath = "Assets/Content/WorldObjects/Furniture/Machines/General/StationComputer.prefab";
        private const string HubPath = "Assets/Resources/NetworkSystemsHub.prefab";
        private const string Sounds = "Assets/Art/Sound/Furniture/Machines/TG/";

        /// <summary>/tg/ <c>CARGO_CRATE_VALUE</c>.</summary>
        private const int Crate = 200;
        private const int RewardStep = 500;

        // /tg/ asks for 10 units of a drink, a fifth of its glass; ours holds 250 mL. Its other 30 units are a beaker's, one mL each.
        private const int DrinkMl = 50;
        private const int ChemicalMl = 30;

        private static readonly string[] SimpleDrinks =
        {
            "antifreeze", "andalusia", "arnold_palmer", "b52", "between_the_sheets", "black_russian", "bloody_mary", "brave_bull", "martini",
            "cuba_libre", "gin_fizz", "gin_and_tonic", "grog", "iced_beer", "irish_car_bomb", "manhattan", "margarita", "gargle_blaster",
            "rum_and_coke", "screwdriver", "snow_white", "syndicate_bomb", "tequila_sunrise", "thirteen_loko", "triple_citrus",
            "vodka_martini", "whiskey_soda", "whiskey_sour", "daiquiri",
        };

        private static readonly (string Role, BountyList List)[] Jobs =
        {
            ("Assistant", BountyList.Assistant), ("Janitor", BountyList.Assistant), ("Captain", BountyList.Assistant),
            ("Operative", BountyList.Assistant), ("Engineer", BountyList.Engineering),
            ("Chemist", BountyList.Chemistry), ("Bartender", BountyList.Drinks), ("Security", BountyList.Security),
        };

        public static void SetupAll()
        {
            foreach (string sound in new string[] { "SynthYes", "SynthNo", "Wewewew", "DataTransmission", "Printer" })
            {
                ImportedItemPrefab.RegisterSound(Sounds + sound + ".ogg");
            }

            BountyPadSetup.SetupAll();
            ObjectAssetReference cube = BountyCubeSetup.SetupAll();
            BountyCatalog catalog = SetupCatalog();
            Edit(ComputerPath, root => Ensure<BountyTerminal>(root));
            Edit(HubPath, root =>
            {
                SerializedObject bounties = new(Ensure<BountySubSystem>(root));
                bounties.FindProperty("_catalog").objectReferenceValue = catalog;
                bounties.FindProperty("_cube").objectReferenceValue = cube;
                bounties.ApplyModifiedPropertiesWithoutUndo();
            });
            DB.SaveAssets();
        }

        private static BountyCatalog SetupCatalog()
        {
            BountyCatalog existing = DB.LoadAssetAtPath<BountyCatalog>(CatalogPath);
            if (existing != null)
            {
                return existing;
            }

            BountyCatalog fresh = BountyCatalog.Create(Rows(), Jobs);
            List<string> problems = fresh.Validate();
            if (problems.Count > 0)
            {
                throw new InvalidOperationException(string.Join("\n", problems));
            }

            BountyCatalog asset = ImportedItemPrefab.EnsureAsset<BountyCatalog>(CatalogPath);
            fresh.name = asset.name;
            EditorUtility.CopySerialized(fresh, asset);
            UnityEngine.Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static T Ensure<T>(GameObject root)
            where T : Component => root.TryGetComponent(out T existing) ? existing : root.AddComponent<T>();

        private static void Edit(string path, Action<GameObject> change)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                change(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static IEnumerable<BountyRow> Rows() => new BountyRow[]
        {
            Goods("spears", BountyList.Assistant, "Spears", 4, 5, "CentCom's security forces are going through budget cuts. You will be paid if you ship a set of spears.", "MakeshiftSpear"),
            BountyRow.Create("stocked-toolbox", BountyList.Assistant, BountyKind.StockedToolbox, "Stocked Toolbox",
                "There's an absence of robustness at Central Command. Ship them a fully packed toolbox as a solution, containing a screwdriver, wrench, welding tool, crowbar, analyzer, and wirecutters.",
                4 * Crate, goods: References("ToolboxBlue"),
                tools: References("ScrewdriverBlue", "Wrench", "Welder", "Crowbar", "GasAnalyzer", "Wirecutters")),
            Goods("donk-pockets", BountyList.Assistant, "Donk-Pockets", 6, 10, "Consumer safety recall: Warning. Donk-Pockets manufactured in the past year contain hazardous lizard biomatter. Return units to CentCom immediately.", "DonkPocket"),
            Found("paper-bins", BountyList.Assistant, "Paper Bins", 5, 5, "Our accounting division is all out of paper. We need a new shipment immediately.", "PaperBin"),
            Found("water-tank", BountyList.Assistant, "Water Tank", 5, 1, "We need more water for our hydroponics bay. Find a water tank and ship it out to us.", "WaterTank"),

            Found("emitter", BountyList.Engineering, "Emitter", 5, 1, "We think there may be a defect in your station's emitter designs, based on the sheer number of delaminations your sector seems to see. Ship us one of yours.", "Emitter"),
            Found("pacman", BountyList.Engineering, "P.A.C.M.A.N. Generator", 5, 1, "Our backup generator blew a fuse, we need a new one ASAP.", "PacManGenerator"),
            Found("tesla-coil", BountyList.Engineering, "Tesla Coil", 5, 1, "Our electricity bill is too high, get us a tesla coil to offset this.", "TeslaCoil"),
            Found("welding-tank", BountyList.Engineering, "Welding Fuel Tank", 5, 1, "We need more welding fuel for the engineering team, send us a tank.", "FuelTank"),

            Reagent("simple-drink", BountyList.Drinks, 3, 2, DrinkMl, "CentCom is thirsty! Send a shipment of {0} to CentCom to quench the company's thirst.", SimpleDrinks),
            Reagent("complex-drink", BountyList.Drinks, 8, 4, DrinkMl, "CentCom is offering a reward for talented mixologists. Ship a container of {0} to claim the prize.", "quadruple_sec", "sangria"),
            Reagent("chemical", BountyList.Chemistry, 8, 4, ChemicalMl, "CentCom is in desperate need of the chemical {0}. Ship a container of it to be rewarded.", "convermol"),

            BountyRow.Create("patrol", BountyList.Security, BountyKind.Patrol, "Patrol Station: {0}",
                "Perform a routine patrol of {0}. You must travel at least {1} meters within the area. Your ID card will update you as you progress.",
                5 * Crate, 0, weight: 3),
        };

        private static BountyRow Goods(string id, BountyList list, string name, int crates, int count, string description, params string[] goods) =>
            BountyRow.Create(id, list, BountyKind.Goods, name, description, crates * Crate, count, goods: References(goods));

        private static BountyRow Found(string id, BountyList list, string name, int crates, int count, string description, string good) =>
            BountyRow.Create(id, list, BountyKind.Goods, name, description, crates * Crate, count, goods: References(good), foundOnly: true);

        private static BountyRow Reagent(string id, BountyList list, int crates, int steps, int ml, string description, params string[] reagents) =>
            BountyRow.Create(id, list, BountyKind.Reagent, "{0}", description, crates * Crate, ml, rewardSteps: steps, rewardStep: RewardStep,
                reagents: reagents);

        private static IEnumerable<ObjectAssetReference> References(params string[] goods) => goods.Select(CargoRecipeKit.LoadReference);
    }
}
#endif
