#if UNITY_EDITOR
using SS3D.Systems.Atmospherics.Editor;
using SS3D.Systems.Examine.Editor;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.StructuralDamage.Editor;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Supermatter.Editor
{
    /// <summary>
    /// Domain recipe aggregator for the supermatter engine's content (tier B, 2026-07_editor-tooling-tiers.md): the loop's
    /// pipe pieces, the machines, the radiation gear, then the examine strings and the Map Editor palette. It reruns
    /// <see cref="GasCanisterPrefabSetup"/> for the canisters' port fastener. Needs the Engineering clothing set exported
    /// (Tools/clothing/export_clothing.py) and the models from Tools/export_item_meshes.py.
    /// </summary>
    public static class SupermatterContentPrefabRecipes
    {
        /// <summary>The new furniture that breaks like any machine; the crystal is indestructible.</summary>
        private static readonly string[] DamageableMachineTiles =
        {
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/Emitter.asset",
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/TeslaCoil.asset",
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/GroundingRod.asset",
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/SupermatterMonitorConsole.asset",
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Atmos/AtmosFreezer.asset",
            "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Atmos/AtmosHeater.asset",
        };

        [MenuItem("SS3D/Supermatter/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("Supermatter Content Prefab Recipes", "Built the engine's pipes, machines and radiation gear.", "OK");
        }

        public static void RunAll()
        {
            RegisterSounds();
            AtmosInlineDeviceSetup.BuildEngineDevices();
            GasCanisterPrefabSetup.Run();
            SupermatterMachineSetup.SetupAll();
            ClothingImportSetup.SetupAll();
            RadiationGearSetup.SetupAll();
            foreach (string tile in DamageableMachineTiles)
                StructuralIntegrityPrefabSetup.SetupFurniture(AssetDatabase.LoadAssetAtPath<SS3D.Systems.Tile.TileObjectSo>(tile));
            ExamineIdentificationKeySetup.AddIdentificationCardTemplateKeys();
            ExamineIdentificationKeySetup.AddExamineFeedbackKeys();

            SS3D.Systems.Tile.MapEditor.MapEditorCatalogSo catalog = AssetDatabase.LoadAssetAtPath<SS3D.Systems.Tile.MapEditor.MapEditorCatalogSo>(
                SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.CatalogPath);
            catalog.Entries = SS3D.Systems.Tile.MapEditor.MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            Debug.Log("[SupermatterContentPrefabRecipes] Built the engine's pipes, machines and radiation gear.");
        }

        /// <summary>The clips played by id (<see cref="SupermatterAudioTrackIds"/>); the crystal's own loops are wired on its prefab.</summary>
        private static void RegisterSounds()
        {
            const string folder = "Assets/Art/Sound/Furniture/Machines/Supermatter/";
            ImportedItemPrefab.RegisterSound(folder + "EmitterShot.ogg");
            ImportedItemPrefab.RegisterSound(folder + "SupermatterConsume.ogg");
        }
    }
}
#endif
