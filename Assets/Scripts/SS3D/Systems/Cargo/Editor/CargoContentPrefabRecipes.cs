#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Domain recipe aggregator for cargo content (tier B, see 2026-07_editor-tooling-tiers.md): the supply catalog,
    /// the supply crate item, the cargo pad and the ordering console. The art comes first from
    /// <c>Tools/export_cargo.py</c> (Blender, run outside Unity). Afterwards run
    /// <c>SS3D.Systems.Examine.Editor.ExamineIdentificationKeySetup.AddExamineFeedbackKeys</c> to seed the crate's examine
    /// strings (<c>ExamineCargoKeys</c>); they fall back to English until then.
    /// </summary>
    public static class CargoContentPrefabRecipes
    {
        [MenuItem("SS3D/Cargo/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("Cargo Recipes",
                "Supply catalog, supply crate, cargo pad and ordering console built.", "OK");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Cargo.Editor.CargoContentPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            RunAll();
            Debug.Log("[CargoContentPrefabRecipes] done");
            if (UnityEngine.Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        private static void RunAll()
        {
            SupplyCatalogSetup.SetupAll();
            (ObjectAssetReference crate, ObjectAssetReference largeCrate) = SupplyCrateSetup.SetupAll();
            ObjectAssetReference pad = CargoPadSetup.SetupAll();
            ObjectAssetReference console = CargoConsoleSetup.SetupAll(crate, largeCrate);

            // The palette scan loads tile assets through Resources, so the new ones must be imported first.
            DB.SaveAssets();
            DB.Refresh();
            RegenerateMapEditorCatalog();

            // Last: this rewrites a source file, which Unity recompiles at its next refresh.
            CargoRecipeKit.WriteItemConstants(new (string, string)[]
            {
                (SupplyCrateSetup.Name, crate.Id),
                (SupplyCrateSetup.LargeName, largeCrate.Id),
                (CargoPadSetup.Name, pad.Id),
                (CargoConsoleSetup.Name, console.Id),
            });
            DB.SaveAssets();
        }

        /// <summary>The map editor palette is baked into an asset; a drift test compares it to the tile assets.</summary>
        private static void RegenerateMapEditorCatalog()
        {
            MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning("[CargoContentPrefabRecipes] No map editor catalog asset; run SS3D > Map Editor > Regenerate Catalog.");
                return;
            }

            catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
        }
    }
}
#endif
