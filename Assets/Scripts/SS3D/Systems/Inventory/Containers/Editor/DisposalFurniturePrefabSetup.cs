#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Furniture.Disposal;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for wrapping crates, lockers and gas canisters (design disposal.md §4): each one that can be dragged
    /// gets a <see cref="FurnitureParcel"/>, its paper (the largest parcel's mesh stretched over it, with its tag's sticker) and
    /// a place on top for a note. Until a kind has a parcel model of its own: give its <c>ParcelCover</c> child that mesh, and this recipe
    /// leaves it. Run after the parcel, crate and canister recipes. Idempotent. No MenuItem: call <see cref="SetupAll"/>.
    /// </summary>
    public static class DisposalFurniturePrefabSetup
    {
        private static readonly string[] Folders =
        {
            "Assets/Content/WorldObjects/Furniture/Storage",
            "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters",
        };
        private const string PaperPrefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/ParcelHuge.prefab";
        private const string Cover = "ParcelCover";
        private const string Label = "TagLabel";

        /// <summary>How far the paper stands off what it covers, m.</summary>
        private const float Margin = 0.02f;

        /// <returns>How many prefabs it set up.</returns>
        public static int SetupAll()
        {
            GameObject paper = DB.LoadAssetAtPath<GameObject>(PaperPrefab);
            Mesh mesh = paper.GetComponent<MeshFilter>().sharedMesh;
            Material[] materials = paper.GetComponent<MeshRenderer>().sharedMaterials;
            Transform label = paper.transform.Find(Label);
            NetworkObject shreds = (NetworkObject)new SerializedObject(paper.GetComponent<Parcel>())
                .FindProperty("_shreds").objectReferenceValue;
            int done = 0;
            foreach (string guid in DB.FindAssets("t:Prefab", Folders))
            {
                string path = DB.GUIDToAssetPath(guid);
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    // What can't be moved is never wrapped (/tg/ anchored).
                    bool wrappable = root.GetComponent<IStorageAccessGate>() != null || root.TryGetComponent(out GasCanister _);
                    if (root.TryGetComponent(out Draggable _) && wrappable)
                    {
                        Setup(root, mesh, materials, label, shreds);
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

        private static void Setup(GameObject root, Mesh mesh, Material[] materials, Transform label, NetworkObject shreds)
        {
            Transform cover = root.transform.Find(Cover);
            // A model of its own stays; the stand-in is fitted again.
            if (cover != null && cover.TryGetComponent(out MeshFilter own) && own.sharedMesh != mesh)
            {
                Reference(root, cover.gameObject, shreds);
                return;
            }

            // Switched off, so it isn't measured with what it covers.
            if (cover != null)
            {
                cover.gameObject.SetActive(false);
            }

            if (!ParcelShape.TryBounds(root.transform, out Bounds bounds))
            {
                return;
            }

            // Kept where it is there already, so a rerun rewrites nothing.
            GameObject child = cover != null ? cover.gameObject : new GameObject(Cover);
            if (cover == null)
            {
                child.layer = root.GetComponentInChildren<MeshRenderer>(true).gameObject.layer;
                child.transform.SetParent(root.transform, false);
                child.AddComponent<MeshFilter>();
                child.AddComponent<MeshRenderer>();
            }

            Vector3 size = bounds.size + (Vector3.one * (Margin * 2f));
            Vector3 model = mesh.bounds.size;
            Vector3 scale = new(size.x / model.x, size.y / model.y, size.z / model.z);
            child.transform.localScale = scale;
            child.transform.localPosition = bounds.center - Vector3.Scale(mesh.bounds.center, scale);
            child.GetComponent<MeshFilter>().sharedMesh = mesh;
            child.GetComponent<MeshRenderer>().sharedMaterials = materials;
            child.SetActive(false);
            EnsureLabel(child, label);
            Reference(root, child, shreds);
        }

        /// <summary>The parcels' sticker, on the stand-in paper at its own size.</summary>
        private static void EnsureLabel(GameObject cover, Transform source)
        {
            Transform label = cover.transform.Find(Label);
            if (label == null)
            {
                label = new GameObject(Label).transform;
                label.gameObject.layer = cover.layer;
                label.SetParent(cover.transform, false);
                label.gameObject.AddComponent<MeshFilter>();
                label.gameObject.AddComponent<MeshRenderer>();
            }

            label.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            MeshRenderer renderer = label.GetComponent<MeshRenderer>();
            MeshRenderer look = source.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = look.sharedMaterials;
            renderer.lightProbeUsage = look.lightProbeUsage;
            renderer.reflectionProbeUsage = look.reflectionProbeUsage;
            ParcelShape.PlaceSticker(label, label.GetComponent<MeshFilter>().sharedMesh.bounds,
                cover.GetComponent<MeshFilter>().sharedMesh.bounds, cover.transform.localScale);
            label.gameObject.SetActive(false);
        }

        /// <summary>Points the parcel at its paper, and puts the note's place on top of it.</summary>
        private static void Reference(GameObject root, GameObject cover, NetworkObject shreds)
        {
            Bounds model = cover.GetComponent<MeshFilter>().sharedMesh.bounds;
            Vector3 scale = cover.transform.localScale;
            Vector3 centre = cover.transform.localPosition + Vector3.Scale(model.center, scale);
            Vector3 size = Vector3.Scale(model.size, scale);
            // The sheet's long side along the paper's.
            PaperPrefabSetup.EnsureParcelMount(root, root.transform, centre + (Vector3.up * ((size.y * 0.5f) + 0.002f)),
                Quaternion.LookRotation(Vector3.up, size.x > size.z ? Vector3.right : Vector3.forward));
            FurnitureParcel parcel = root.TryGetComponent(out FurnitureParcel existing)
                ? existing
                : root.AddComponent<FurnitureParcel>();
            SerializedObject data = new(parcel);
            data.FindProperty("_cover").objectReferenceValue = cover;
            // A model of its own brings a label of its own, or has none.
            Transform label = cover.transform.Find(Label);
            data.FindProperty("_label").objectReferenceValue = label != null ? label.gameObject : null;
            data.FindProperty("_shreds").objectReferenceValue = shreds;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
