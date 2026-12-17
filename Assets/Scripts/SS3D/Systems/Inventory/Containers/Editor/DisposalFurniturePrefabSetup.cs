#if UNITY_EDITOR
using SS3D.Systems.Furniture.Disposal;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for wrapping crates and lockers (design disposal.md §4): each one that can be dragged gets a
    /// <see cref="FurnitureParcel"/> and its paper, the largest parcel's mesh stretched over it. Until a kind has a parcel
    /// model of its own: give its <c>ParcelCover</c> child that mesh, and this recipe leaves it. Run after the parcel
    /// recipe. Idempotent. No MenuItem: call <see cref="SetupAll"/>.
    /// </summary>
    public static class DisposalFurniturePrefabSetup
    {
        private const string Storage = "Assets/Content/WorldObjects/Furniture/Storage";
        private const string PaperPrefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/ParcelHuge.prefab";
        private const string Cover = "ParcelCover";

        /// <summary>How far the paper stands off what it covers, m.</summary>
        private const float Margin = 0.02f;

        /// <returns>How many prefabs it set up.</returns>
        public static int SetupAll()
        {
            GameObject paper = DB.LoadAssetAtPath<GameObject>(PaperPrefab);
            Mesh mesh = paper.GetComponent<MeshFilter>().sharedMesh;
            Material[] materials = paper.GetComponent<MeshRenderer>().sharedMaterials;
            int done = 0;
            foreach (string guid in DB.FindAssets("t:Prefab", new[] { Storage }))
            {
                string path = DB.GUIDToAssetPath(guid);
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // What can't be moved is never wrapped (/tg/ anchored).
                    if (root.TryGetComponent(out Draggable _) && root.GetComponent<IStorageAccessGate>() != null)
                    {
                        Setup(root, mesh, materials);
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        done++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            DB.SaveAssets();
            return done;
        }

        private static void Setup(GameObject root, Mesh mesh, Material[] materials)
        {
            Transform cover = root.transform.Find(Cover);
            // A model of its own stays; the stand-in is fitted again.
            if (cover != null && cover.TryGetComponent(out MeshFilter own) && own.sharedMesh != mesh)
            {
                Reference(root, cover.gameObject);
                return;
            }

            if (cover != null)
            {
                Object.DestroyImmediate(cover.gameObject);
            }

            if (!ParcelShape.TryBounds(root.transform, out Bounds bounds))
            {
                return;
            }

            GameObject child = new(Cover) { layer = root.GetComponentInChildren<MeshRenderer>(true).gameObject.layer };
            child.transform.SetParent(root.transform, false);
            Vector3 size = bounds.size + (Vector3.one * (Margin * 2f));
            Vector3 model = mesh.bounds.size;
            Vector3 scale = new(size.x / model.x, size.y / model.y, size.z / model.z);
            child.transform.localScale = scale;
            child.transform.localPosition = bounds.center - Vector3.Scale(mesh.bounds.center, scale);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            child.AddComponent<MeshRenderer>().sharedMaterials = materials;
            child.SetActive(false);
            Reference(root, child);
        }

        private static void Reference(GameObject root, GameObject cover)
        {
            FurnitureParcel parcel = root.TryGetComponent(out FurnitureParcel existing)
                ? existing
                : root.AddComponent<FurnitureParcel>();
            SerializedObject data = new(parcel);
            data.FindProperty("_cover").objectReferenceValue = cover;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
