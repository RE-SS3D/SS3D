#if UNITY_EDITOR
using FishNet.Component.Transforming;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): makes loose furniture draggable, what /tg/
    /// leaves unanchored: the gas canisters, the water and fuel tanks, the office chairs and the potted plants. Adds <see cref="Draggable"/>,
    /// a server-driven <see cref="NetworkTransform"/> so clients see it move, and a kinematic body for its colliders.
    /// The lockers have their own recipe (<see cref="LockerPrefabSetup"/>). Idempotent.
    /// </summary>
    public static class FurnitureDragPrefabSetup
    {
        private const string Canisters = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/";
        private const string Furniture = "Assets/Content/WorldObjects/Furniture/";

        /// <summary>Base prefabs before their variants, which inherit the components.</summary>
        public static readonly string[] Paths =
        {
            Canisters + "CanisterAir.prefab",
            Canisters + "CanisterOxygen.prefab",
            Canisters + "CanisterNitrogen.prefab",
            Canisters + "CanisterCarbonDioxide.prefab",
            Canisters + "CanisterPlasma.prefab",
            Canisters + "CanisterGeneric.prefab",
            Furniture + "Machines/Generic/Tanks/FuelTank.prefab",
            Furniture + "Machines/Generic/Tanks/WaterTank.prefab",
            Furniture + "Generic/Seats/Chairs/Office/OfficeChair.prefab",
            Furniture + "Generic/Seats/Chairs/Office/OfficeChairBlue.prefab",
            Furniture + "Generic/Seats/Chairs/Office/OfficeChairGrey.prefab",
            Furniture + "Flora/PottedPlants/PlantEarth.prefab",
            Furniture + "Flora/PottedPlants/PlantExotic.prefab",
        };

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in Paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Apply(root))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>Makes <paramref name="root"/> draggable; false when it already was.</summary>
        public static bool Apply(GameObject root)
        {
            bool changed = false;
            if (!root.TryGetComponent(out Rigidbody body))
            {
                body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                changed = true;
            }

            if (!root.TryGetComponent(out NetworkTransform _))
            {
                SerializedObject sync = new(root.AddComponent<NetworkTransform>());
                sync.FindProperty("_clientAuthoritative").boolValue = false;
                sync.FindProperty("_synchronizeScale").boolValue = false;
                sync.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            if (!root.TryGetComponent(out Draggable _))
            {
                root.AddComponent<Draggable>();
                changed = true;
            }

            return changed;
        }
    }
}
#endif
