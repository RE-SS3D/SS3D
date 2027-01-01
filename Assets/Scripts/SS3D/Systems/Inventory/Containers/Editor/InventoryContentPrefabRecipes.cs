#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Domain recipe aggregator for non-Human inventory content prefabs (tier B — see
    /// 2026-07_editor-tooling-tiers.md). Human hands / ContainerInteractive strip stay on
    /// <c>HumanPrefabRecipes</c>.
    /// </summary>
    public static class InventoryContentPrefabRecipes
    {
        [MenuItem("SS3D/Inventory/Run Content Prefab Recipes")]
        public static void RunAllMenu()
        {
            int clothing = ClothingPrefabSetup.SetupAll();
            clothing += SyndicateHardsuitSetup.SetupAll();
            clothing += GasTankSetup.SetupAll();
            int survival = SurvivalGearPrefabSetup.SetupAll();
            int medicalBelt = MedicalBeltPrefabSetup.SetupAll();
            int storage = StorageContainerPrefabSetup.HookUpAll();
            int lockers = LockerPrefabSetup.SetupAll();
            int furnitureDrag = FurnitureDragPrefabSetup.SetupAll() + FloorBoltsPrefabSetup.SetupAll();
            int seats = SeatPrefabSetup.SetupAll() + (SeatPrefabSetup.EnsureSeatPoses() ? 1 : 0);
            int climbables = ClimbablePrefabSetup.SetupAll();
            int pinpointer = PinpointerPrefabSetup.SetupAll();
            int mesonVision = MesonVisionPrefabSetup.SetupAll();
            int banana = BananaPrefabSetup.SetupAll();
            int janitor = JanitorPrefabSetup.SetupAll();
            int vessels = VesselPrefabSetup.SetupAll();
            int cooler = WaterCoolerPrefabSetup.SetupAll();
            int sizeWeight = ItemSizeWeightRecipe.SetupAll();
            int restPose = ItemRestPoseRecipe.SetupAll();
            int lights = HandheldLightPrefabSetup.SetupAll();
            int soot = ClothSootPrefabSetup.SetupAll();
            int stationBound = StationBoundPrefabSetup.SetupAll();

            EditorUtility.DisplayDialog(
                "Inventory Content Prefab Recipes",
                $"Clothing presentation: updated {clothing} prefab(s).\n" +
                $"Survival kit: updated {survival} prefab(s).\n" +
                $"Medical belt: updated {medicalBelt} prefab(s).\n" +
                $"Storage hook-up: updated {storage} prefab(s).\n" +
                $"Lockers: updated {lockers} prefab(s).\n" +
                $"Furniture drag: updated {furnitureDrag} prefab(s).\n" +
                $"Seats: updated {seats} prefab(s).\n" +
                $"Climbable furniture: updated {climbables} prefab(s).\n" +
                $"Pinpointer: updated {pinpointer} prefab(s).\n" +
                $"Meson goggles and T-ray scanner: updated {mesonVision} asset(s).\n" +
                $"Banana and peel: updated {banana} prefab(s).\n" +
                $"Mop, bucket, galoshes and sink: updated {janitor} prefab(s).\n" +
                $"Beakers, glass and shaker: updated {vessels} prefab(s).\n" +
                $"Water cooler and its jug: updated {cooler} prefab(s).\n" +
                $"Item size/weight: updated {sizeWeight} prefab(s).\n" +
                $"Item rest pose: updated {restPose} prefab(s).\n" +
                $"Handheld lights: updated {lights} prefab(s).\n" +
                $"Garment soot: updated {soot} prefab(s).\n" +
                $"Station-bound items: updated {stationBound} prefab(s).",
                "OK");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.InventoryContentPrefabRecipes.RunAllBatch</c></summary>
        public static void RunAllBatch()
        {
            int clothing = ClothingPrefabSetup.SetupAll();
            clothing += SyndicateHardsuitSetup.SetupAll();
            clothing += GasTankSetup.SetupAll();
            int survival = SurvivalGearPrefabSetup.SetupAll();
            int medicalBelt = MedicalBeltPrefabSetup.SetupAll();
            int storage = StorageContainerPrefabSetup.HookUpAll();
            int lockers = LockerPrefabSetup.SetupAll();
            int furnitureDrag = FurnitureDragPrefabSetup.SetupAll() + FloorBoltsPrefabSetup.SetupAll();
            int seats = SeatPrefabSetup.SetupAll() + (SeatPrefabSetup.EnsureSeatPoses() ? 1 : 0);
            int climbables = ClimbablePrefabSetup.SetupAll();
            int pinpointer = PinpointerPrefabSetup.SetupAll();
            int mesonVision = MesonVisionPrefabSetup.SetupAll();
            int banana = BananaPrefabSetup.SetupAll();
            int janitor = JanitorPrefabSetup.SetupAll();
            int vessels = VesselPrefabSetup.SetupAll();
            int cooler = WaterCoolerPrefabSetup.SetupAll();
            int sizeWeight = ItemSizeWeightRecipe.SetupAll();
            int restPose = ItemRestPoseRecipe.SetupAll();
            int lights = HandheldLightPrefabSetup.SetupAll();
            int soot = ClothSootPrefabSetup.SetupAll();
            int stationBound = StationBoundPrefabSetup.SetupAll();
            Debug.Log(
                $"[InventoryContentPrefabRecipes] Clothing {clothing}; Survival {survival}; MedicalBelt {medicalBelt}; Storage {storage}; Lockers {lockers}; FurnitureDrag {furnitureDrag}; Seats {seats}; Climbables {climbables}; Pinpointer {pinpointer}; MesonVision {mesonVision}; Banana {banana}; Janitor {janitor}; Vessels {vessels}; WaterCooler {cooler}; SizeWeight {sizeWeight}; "
                + $"RestPose {restPose}; HandheldLights {lights}; ClothSoot {soot}; StationBound {stationBound}.");

            if (UnityEngine.Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
