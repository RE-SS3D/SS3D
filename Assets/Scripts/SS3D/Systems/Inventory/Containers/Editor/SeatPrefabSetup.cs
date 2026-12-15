#if UNITY_EDITOR
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): makes the chairs seats (catalog U23). Adds a
    /// <c>SitPoint</c> child on the seat's surface, facing the way the chair faces (+Z: the backrest is at -Z in
    /// <c>Chairs.fbx</c>), and a <see cref="SeatAnchor"/> on the root that turns the whole chair. The colour variants inherit
    /// both. Idempotent: an existing sit point keeps its place, so a hand-tuned one survives a rerun.
    /// </summary>
    public static class SeatPrefabSetup
    {
        private const string Chairs = "Assets/Content/WorldObjects/Furniture/Generic/Seats/Chairs/";
        private const string SitPointName = "SitPoint";

        /// <summary>Each base chair and its seat's surface: height, and how far toward the front, metres (from <c>Chairs.fbx</c>).</summary>
        private static readonly (string Path, Vector3 Spot)[] Seats =
        {
            (Chairs + "Office/OfficeChair.prefab", new Vector3(0f, 0.46f, -0.03f)),
            (Chairs + "Plastic/PlasticChair.prefab", new Vector3(0f, 0.42f, -0.03f)),
        };

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.SeatPrefabSetup.RunBatch</c>.</summary>
        public static void RunBatch()
        {
            Debug.Log($"[SeatPrefabSetup] Seats: updated {SetupAll()} prefab(s).");
            AssetDatabase.SaveAssets();
        }

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach ((string path, Vector3 spot) in Seats)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Apply(root, spot))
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

        /// <summary>Makes <paramref name="root"/> a seat with its spot at <paramref name="spot"/>; false when it already was.</summary>
        public static bool Apply(GameObject root, Vector3 spot)
        {
            bool changed = false;
            Transform sitPoint = root.transform.Find(SitPointName);
            if (sitPoint == null)
            {
                sitPoint = new GameObject(SitPointName).transform;
                sitPoint.SetParent(root.transform, false);
                sitPoint.localPosition = spot;
                sitPoint.localRotation = Quaternion.identity;
                changed = true;
            }

            if (!root.TryGetComponent(out SeatAnchor anchor))
            {
                anchor = root.AddComponent<SeatAnchor>();
                changed = true;
            }

            SerializedObject serialized = new(anchor);
            changed |= SetReference(serialized, "_sitTransform", sitPoint);
            changed |= SetReference(serialized, "_turns", root.transform);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        private static bool SetReference(SerializedObject serialized, string field, Object value)
        {
            SerializedProperty property = serialized.FindProperty(field);
            if (property.objectReferenceValue == value)
            {
                return false;
            }

            property.objectReferenceValue = value;
            return true;
        }
    }
}
#endif
