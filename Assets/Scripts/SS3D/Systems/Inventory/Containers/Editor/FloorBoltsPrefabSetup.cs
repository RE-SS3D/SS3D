#if UNITY_EDITOR
using FishNet.Component.Transforming;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): the furniture a wrench secures and frees.
    /// Machines start bolted and become draggable; the lockers already are, and start loose. Tabletop machines start bolted
    /// and are carried instead (<see cref="CarriedMachine"/>). Idempotent.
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
            Furniture + "Machines/Vendors/VendorJaniDrobe.prefab",
            Furniture + "Machines/Vendors/VendorBoozeOMat.prefab",
            Furniture + "Machines/Vendors/VendorGetmore.prefab",
            Furniture + "Machines/Generic/Photocopier.prefab",
            Furniture + "Machines/Vendors/VendorMegaSeed.prefab",
        };

        public static readonly string[] CarriedPaths =
        {
            Furniture + "Machines/Kitchen/Microwave.prefab",
            Furniture + "Machines/Kitchen/Blender.prefab",
            Furniture + "Machines/Kitchen/TableBoozeDispenser.prefab",
            Furniture + "Machines/Kitchen/TableSodaDispenser.prefab",
            Furniture + "Machines/Engineering/PowerCellCharger.prefab",
        };

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in BoltedPaths)
            {
                changed += Setup(path, bolted: true) ? 1 : 0;
            }

            foreach (string path in LockerPrefabSetup.LockerPaths)
            {
                changed += Setup(path, bolted: false) ? 1 : 0;
            }

            foreach (string path in CarriedPaths)
            {
                changed += SetupCarried(path) ? 1 : 0;
            }

            return changed;
        }

        /// <summary>Bolts, the carry, and a grip on each side of the model, a third of the way up, to be moved by hand for the carry pose.</summary>
        private static bool SetupCarried(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.TryGetComponent(out CarriedMachine _))
                {
                    return false;
                }

                root.AddComponent<FloorBolts>();
                SerializedObject carried = new(root.AddComponent<CarriedMachine>());
                Bounds bounds = default;
                bool any = false;
                foreach (MeshRenderer mesh in root.GetComponentsInChildren<MeshRenderer>())
                {
                    if (any)
                    {
                        bounds.Encapsulate(mesh.bounds);
                    }
                    else
                    {
                        bounds = mesh.bounds;
                    }

                    any = true;
                }

                // Its front faces the carrier, so their left hand is on its own right side.
                float height = bounds.min.y + (bounds.size.y / 3f);
                carried.FindProperty("_leftGrip").objectReferenceValue = Grip(root, "GripLeft", new Vector3(bounds.max.x, height, bounds.center.z));
                carried.FindProperty("_rightGrip").objectReferenceValue = Grip(root, "GripRight", new Vector3(bounds.min.x, height, bounds.center.z));

                // Clear of the body by a hand's breadth, whatever its depth.
                carried.FindProperty("_holdOffset").vector3Value = new Vector3(0f, 0.95f, Mathf.Max(0.35f, 0.25f + bounds.max.z));
                carried.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static Transform Grip(GameObject root, string name, Vector3 at)
        {
            Transform grip = new GameObject(name).transform;
            grip.SetParent(root.transform, false);
            grip.position = at;
            return grip;
        }

        /// <summary>Gives an open furniture prefab its floor bolts; false when it has them.</summary>
        public static bool Bolt(GameObject root, bool bolted = true)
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
            return true;
        }

        private static bool Setup(string path, bool bolted)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!Bolt(root, bolted))
                {
                    return false;
                }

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
