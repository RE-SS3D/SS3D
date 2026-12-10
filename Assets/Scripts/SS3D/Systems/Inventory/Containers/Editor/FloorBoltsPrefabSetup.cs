#if UNITY_EDITOR
using FishNet.Component.Transforming;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): the furniture a wrench secures and frees.
    /// Machines start bolted and become draggable; the lockers already are, and start loose. Idempotent.
    /// </summary>
    public static class FloorBoltsPrefabSetup
    {
        private const string Furniture = "Assets/Content/WorldObjects/Furniture/";

        public static readonly string[] BoltedPaths =
        {
            Furniture + "Machines/Vendors/VendorHotDrinks.prefab",
            Furniture + "Machines/Vendors/VendorRobustSoftdrinks.prefab",
            Furniture + "Machines/Vendors/VendorSecTech.prefab",
            Furniture + "Machines/Vendors/VendorYouTool.prefab",
            Furniture + "Machines/Engineering/PacManGenerator.prefab",
            Furniture + "Generic/JukeboxBlueGreen.prefab",
            Furniture + "Generic/WaterCooler.prefab",
        };

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in BoltedPaths)
            {
                changed += Setup(path, bolted: true) ? 1 : 0;
            }

            foreach (string path in LockerDragPrefabSetup.LockerPaths)
            {
                changed += Setup(path, bolted: false) ? 1 : 0;
            }

            return changed;
        }

        private static bool Setup(string path, bool bolted)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.TryGetComponent(out FloorBolts _))
                {
                    return false;
                }

                if (bolted)
                {
                    FurnitureDragPrefabSetup.Apply(root);

                    // A drag never turns furniture, and a running generator shakes: don't send that to every client.
                    SerializedObject sync = new(root.GetComponent<NetworkTransform>());
                    sync.FindProperty("_synchronizeRotation").boolValue = false;
                    sync.ApplyModifiedPropertiesWithoutUndo();
                }

                SerializedObject bolts = new(root.AddComponent<FloorBolts>());
                bolts.FindProperty("_boltedByDefault").boolValue = bolted;
                bolts.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
