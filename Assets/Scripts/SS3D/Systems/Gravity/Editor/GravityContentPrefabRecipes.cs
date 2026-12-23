#if UNITY_EDITOR
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Gravity.Editor
{
    /// <summary>
    /// Domain recipe aggregator for station gravity (tier B, 2026-07_editor-tooling-tiers.md): the sounds played by id,
    /// <see cref="GravitySubSystem"/> on the hub, the generator's prefab and tile, then the Map Editor palette. Needs the
    /// model from <c>Tools/export_gravity_generator.py</c>.
    /// </summary>
    public static class GravityContentPrefabRecipes
    {
        [MenuItem("SS3D/Gravity/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("Gravity Content Prefab Recipes", "Built the gravity generator and put station gravity on the hub.", "OK");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Gravity.Editor.GravityContentPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            RunAll();
            if (UnityEngine.Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        public static void RunAll()
        {
            RegisterSounds();
            GravityHubRecipe.SetupAll();
            GravityGeneratorPrefabSetup.SetupAll();

            MapEditorCatalogSo catalog = AssetDatabase.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[GravityContentPrefabRecipes] Built the gravity generator and put station gravity on the hub.");
        }

        /// <summary>The clips <see cref="GravityGeneratorAudioTrackIds"/> plays by id, all from /tg/.</summary>
        private static void RegisterSounds()
        {
            const string folder = "Assets/Art/Sound/Furniture/Machines/Engineering/TG/";
            ImportedItemPrefab.RegisterSound(folder + "GravityAlert.ogg");
            ImportedItemPrefab.RegisterSound(folder + "GravityPulse.ogg");
            ImportedItemPrefab.RegisterSound(folder + "GravityGeneratorStart.ogg");
            ImportedItemPrefab.RegisterSound(folder + "GravityGeneratorMid.ogg");
            ImportedItemPrefab.RegisterSound(folder + "GravityGeneratorEnd.ogg");
        }
    }
}
#endif
