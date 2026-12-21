#if UNITY_EDITOR
using SS3D.Systems.Inventory.Containers.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Domain recipe aggregator for assembly content (tier B — see 2026-07_editor-tooling-tiers.md).
    /// </summary>
    public static class AssemblyContentPrefabRecipes
    {
        [MenuItem("SS3D/Assembly/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            string summary = RunAll();
            EditorUtility.DisplayDialog("Assembly Recipes", summary, "OK");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Assembly.Editor.AssemblyContentPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            Debug.Log($"[AssemblyContentPrefabRecipes] {RunAll()}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        public static string RunAll()
        {
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Items/Tools/TG/Screwdriver.ogg");
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Items/Tools/TG/Screwdriver2.ogg");
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Items/Tools/TG/Rped.ogg");
            int examine = AssemblyExamineRecipe.SetupAll();
            int frame = AssemblyFrameRecipe.SetupAll();
            int furniture = AssemblyFurnitureRecipe.SetupAll();
            int items = AssemblyItemRecipe.SetupAll();
            int parts = AssemblyStockPartRecipe.SetupAll();
            int machines = AssemblyMachineTeardownRecipe.SetupAll();
            SS3D.Data.AssetDatabases.AssetDatabase itemsDb = UnityEditor.AssetDatabase
                .LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(AssemblyPrefabHelper.ItemsDatabasePath);
            if (itemsDb != null)
            {
                itemsDb.GenerateDatabaseCode();
            }

            AssemblyPrefabHelper.RegenerateMapEditorCatalog();
            return $"Examine keys: {examine} updated.\n"
                + $"Assembly frame: {frame} change(s).\n"
                + $"Assembly furniture: {furniture} updated.\n"
                + $"Assembly items: {items} updated.\n"
                + $"Stock parts and RPED: {parts} updated.\n"
                + $"Teardown machines: {machines} updated.\n"
                + "Items.cs codegen and MapEditorCatalog regenerated.";
        }
    }
}
#endif
