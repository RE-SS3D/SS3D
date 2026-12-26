#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Assembly;
using SS3D.Systems.Assembly.Editor;
using SS3D.Systems.Examine.Editor;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Chemistry.Editor
{
    /// <summary>
    /// Tier-B recipe for the bar (catalog BAR1–BAR2): the soda dispenser beside the booze one, its circuit board, both tap
    /// lists, and the Bartender job with its loadout. Idempotent. No MenuItem: call <see cref="RunBatch"/>.
    /// </summary>
    public static class BarContentSetup
    {
        private const string Tiles = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Kitchen/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string Roles = "Assets/Content/Data/Roles/";
        private const string Boards = "Assets/Content/WorldObjects/Items/Functional/Parts/CircuitBoards/";
        private const string Bartender = "Bartender";

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Chemistry.Editor.BarContentSetup.RunBatch</c></summary>
        public static void RunBatch()
        {
            SetupSodaDispenser();
            DispenserPrefabSetup.SetupDrinks();
            SetupBoard();
            SetupJob();
            AssemblyExamineRecipe.SetupAll();
            ExamineIdentificationKeySetup.AddExamineFeedbackKeys();
            AssemblyPrefabHelper.RegenerateMapEditorCatalog();
            DB.SaveAssets();
            Debug.Log("[BarContentSetup] Done.");
        }

        private static void SetupSodaDispenser()
        {
            const string name = AssemblyNames.SodaDispenser;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(DispenserPrefabSetup.DrinksPath, DispenserPrefabSetup.SodaPath, name);
            GameObject root = PrefabUtility.LoadPrefabContents(DispenserPrefabSetup.SodaPath);
            try
            {
                root.name = name;
                SerializedObject teardown = new(root.GetComponent<MachineTeardown>());
                teardown.FindProperty("_machineAssetName").stringValue = name;
                teardown.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "furniture.machines.kitchen.table_soda_dispenser",
                    "Assets/Content/Data/Examine/String/Furniture/Machines/Kitchen/" + name + ".asset",
                    "Table Soda Dispenser", "Pours soft drinks, juice and coffee, all of it cold.");
                PrefabUtility.SaveAsPrefabAsset(root, DispenserPrefabSetup.SodaPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DisposalPipePrefabSetup.RegisterTile(reference, DispenserPrefabSetup.SodaPath, name, Tiles + AssemblyNames.BoozeDispenser + ".asset",
                Tiles + name + ".asset");
        }

        private static void SetupBoard()
        {
            (string displayName, string nameKey, string descKey, string[] meshes) = AssemblyItemRecipe.BoardItems[AssemblyNames.SodaDispenserBoard];
            AssemblyItemRecipe.SetupBoard(Boards + AssemblyNames.SodaDispenserBoard + ".prefab", AssemblyNames.SodaDispenserBoard, displayName,
                nameKey, descKey, meshes);
        }

        // /tg/'s kit (/datum/outfit/job/bartender) as far as it is in the game: vest and sunglasses. The bow tie, the service
        // clothes and headset and the beanbags aren't yet, so the plain ones stand in. The shaker and glass are ours: /tg/'s
        // stand on the bar.
        private static void SetupJob()
        {
            RoleLoadout loadout = ImportedItemPrefab.EnsureAsset<RoleLoadout>(Roles + "Loadouts/BartenderLoadout.asset");
            SerializedObject so = new(loadout);
            SerializedProperty worn = so.FindProperty("EquipmentAssets._list");
            (ContainerType Slot, string Item)[] outfit =
            {
                (ContainerType.Jumpsuit, "JumpsuitGrey"), (ContainerType.ShoeLeft, "ShoeHiTops"), (ContainerType.EarLeft, "Headset"),
                (ContainerType.Glasses, "Sunglasses"), (ContainerType.ExoSuit, "ArmorVestSecurity"), (ContainerType.Bag, "Backpack"),
            };
            worn.arraySize = outfit.Length;
            for (int i = 0; i < outfit.Length; i++)
            {
                SerializedProperty entry = worn.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("_key").intValue = (int)outfit[i].Slot;
                entry.FindPropertyRelative("_value").objectReferenceValue = Reference(outfit[i].Item);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            loadout.EquipmentContents = new List<LoadoutContents>
            {
                new() { Slot = ContainerType.Bag, Items = new string[] { "SurvivalBox", "CocktailShaker", "DrinkingGlass" }.Select(Reference).ToList() },
            };
            EditorUtility.SetDirty(loadout);

            const string path = Roles + Bartender + ".asset";
            if (DB.LoadAssetAtPath<RoleData>(path) == null)
            {
                DB.CopyAsset(Roles + "Assistant.asset", path);
            }

            RoleData role = DB.LoadAssetAtPath<RoleData>(path);
            SerializedObject data = new(role);
            data.FindProperty("_roleName").stringValue = Bartender;
            data.FindProperty("_startingAccessBits").longValue =
                (long)(ulong)(AccessLevel.Service | AccessLevel.Bar | AccessLevel.Maintenance | AccessLevel.Crew);
            data.FindProperty("_loadout").objectReferenceValue = loadout;
            data.FindProperty("_description").stringValue =
                "Runs the bar: mixes drinks from the booze and soda dispensers, and keeps the crew's one place to unwind in order.";
            data.FindProperty("_payGrade").intValue = 50;
            data.FindProperty("_payDepartment").intValue = (int)Department.Service;
            data.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject starting = new(DB.LoadAssetAtPath<RolesAvailable>(Roles + "StartingRoles.asset"));
            SerializedProperty roles = starting.FindProperty("Roles");
            for (int i = 0; i < roles.arraySize; i++)
            {
                if (roles.GetArrayElementAtIndex(i).FindPropertyRelative("Data").objectReferenceValue == role)
                {
                    return;
                }
            }

            roles.arraySize++;
            SerializedProperty added = roles.GetArrayElementAtIndex(roles.arraySize - 1);
            added.FindPropertyRelative("Data").objectReferenceValue = role;
            added.FindPropertyRelative("AvailableRoles").intValue = 1;
            starting.ApplyModifiedPropertiesWithoutUndo();
        }

        private static ObjectAssetReference Reference(string name)
        {
            ObjectAssetReference reference = DB.LoadAssetAtPath<ObjectAssetReference>(References + name + ".asset");
            return reference != null ? reference : throw new System.InvalidOperationException("No item reference " + name);
        }
    }
}
#endif
