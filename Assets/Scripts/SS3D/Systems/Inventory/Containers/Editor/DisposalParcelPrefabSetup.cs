#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for wrapped parcels (design disposal.md §4): a parcel per size, the package wrapper that makes them and
    /// the destination tagger that labels them. The art's cardboard box stands for a parcel, its paper roll for the wrapper
    /// and its hand labeler for the tagger. Idempotent. No MenuItem: call <see cref="SetupAll"/>, or <c>-executeMethod
    /// SS3D.Systems.Inventory.Containers.Editor.DisposalParcelPrefabSetup.SetupAll</c>.
    /// </summary>
    public static class DisposalParcelPrefabSetup
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/";
        private const string SizeTableFolder = "Functional/Tools/Logistics/";
        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Logistics";
        private const string BoxModel = "Assets/Art/Models/Items/Functional/Storage/Objects/SurvivalBox.fbx";
        private const string RollModel = "Assets/Art/Models/Items/Functional/Tools/Custodial/ToiletPaper.fbx";
        private const string LabelerModel = "Assets/Art/Models/Items/Functional/Generic/HandLabeler.fbx";
        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Logistics/";
        private const string ContainerChild = "Container";
        private const string GripChild = "Attachment";
        private const string NoteChild = "NoteAnchor";
        private const int Sheets = 25;

        // By name: the window lives in the UI assembly, which references this one.
        private const string WindowType = "SS3D.UI.MachineInterface.DestinationTaggerInterfaceController, SS3D.UI.MachineInterface";

        public static void SetupAll()
        {
            ObjectAssetReference small = BuildParcel("ParcelSmall", 0.2f);
            ObjectAssetReference normal = BuildParcel("Parcel", 0.32f);
            ObjectAssetReference bulky = BuildParcel("ParcelBulky", 0.48f);
            ObjectAssetReference huge = BuildParcel("ParcelHuge", 0.68f);

            // By size class: tiny and small things make the same parcel.
            BuildWrapper(new[] { small, small, normal, bulky, huge });
            BuildTagger();
            DB.SaveAssets();
        }

        private static ObjectAssetReference BuildParcel(string name, float length)
        {
            Mesh mesh = Fitted(BoxModel, name, length, out Material[] materials);
            return Build(name, "Parcel", "items.tools.parcel", "A brown paper delivery parcel.", mesh, materials, keepContainer: true,
                (root, reference) =>
                {
                    AttachedContainer contents = root.transform.Find(ContainerChild).GetComponent<AttachedContainer>();
                    SerializedObject container = new(contents);
                    container.FindProperty("_automaticContainerSetUp").boolValue = false;
                    container.FindProperty("_hasUi").boolValue = false;
                    container.FindProperty("_isInteractive").boolValue = false;
                    container.FindProperty("_isOpenable").boolValue = false;
                    container.FindProperty("_onlyStoreWhenOpen").boolValue = false;
                    container.FindProperty("_hideItems").boolValue = true;
                    // One thing of any size: the parcel is as big as what it wraps.
                    container.FindProperty("_size").vector2IntValue = new Vector2Int(40, 40);
                    container.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
                    container.FindProperty("_maxWeight").floatValue = 100000f;
                    container.FindProperty("_saveContents").boolValue = true;
                    container.ApplyModifiedPropertiesWithoutUndo();

                    // The note lies on top. The parcel takes the shape of its contents, so the sheet hangs off an anchor
                    // that is scaled back (Parcel.ApplyShape).
                    Transform note = ImportedItemPrefab.EnsureChild(root, NoteChild);
                    note.localPosition = new Vector3(0f, mesh.bounds.max.y, 0f);
                    note.localScale = Vector3.one * ParcelShape.NoteScale(mesh.bounds.size);
                    PaperPrefabSetup.EnsureParcelMount(root, note, new Vector3(0f, 0.002f, 0f),
                        Quaternion.LookRotation(Vector3.up, Vector3.right));

                    SerializedObject parcel = new(GetOrAdd<Parcel>(root));
                    parcel.FindProperty("_noteAnchor").objectReferenceValue = note;
                    parcel.FindProperty("_contents").objectReferenceValue = contents;
                    parcel.ApplyModifiedPropertiesWithoutUndo();
                });
        }

        private static void BuildWrapper(IReadOnlyList<ObjectAssetReference> parcels)
        {
            Mesh mesh = Fitted(RollModel, "PackageWrapper", 0.22f, out Material[] materials);
            Build("PackageWrapper", "Package Wrapper", "items.tools.package_wrapper",
                "You can use this to wrap items in.", mesh, materials,
                keepContainer: false, (root, reference) =>
                {
                    SerializedObject item = new(root.GetComponent<Item>());
                    item.FindProperty("_maxStackSize").intValue = Sheets;
                    item.FindProperty("_initialStackCount").intValue = Sheets;
                    item.ApplyModifiedPropertiesWithoutUndo();
                    GetOrAdd<FixedStackWeight>(root);

                    SerializedObject wrapper = new(GetOrAdd<PackageWrapper>(root));
                    SerializedProperty list = wrapper.FindProperty("_parcels");
                    list.arraySize = parcels.Count;
                    for (int i = 0; i < parcels.Count; i++)
                    {
                        list.GetArrayElementAtIndex(i).objectReferenceValue = parcels[i];
                    }

                    wrapper.ApplyModifiedPropertiesWithoutUndo();
                });
        }

        private static void BuildTagger()
        {
            Mesh mesh = Fitted(LabelerModel, "DestinationTagger", 0.26f, out Material[] materials);
            Build("DestinationTagger", "Destination Tagger", "items.tools.destination_tagger",
                "Used to set the destination of properly wrapped packages.", mesh, materials, keepContainer: false,
                (root, reference) =>
                {
                    GetOrAdd<DestinationTagger>(root);
                    Type window = Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType);
                    if (root.GetComponent(window) == null)
                    {
                        root.AddComponent(window);
                    }
                });
        }

        private static ObjectAssetReference Build(string name, string title, string key, string description, Mesh mesh,
            Material[] materials, bool keepContainer, Action<GameObject, ObjectAssetReference> configure)
        {
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials,
                    keepContainer ? new[] { GripChild, ContainerChild } : new[] { GripChild });
                if (root.TryGetComponent(out ContainerStartingContents starting))
                {
                    UnityEngine.Object.DestroyImmediate(starting, true);
                }

                // Nothing opens or looks into these.
                if (root.TryGetComponent(out ContainerInteractive interactive))
                {
                    UnityEngine.Object.DestroyImmediate(interactive, true);
                }

                Transform grip = ImportedItemPrefab.EnsureChild(root, GripChild);
                grip.localPosition = new Vector3(0f, mesh.bounds.center.y, 0f);
                configure(root, reference);
                ImportedItemPrefab.SetItem(root, reference, title, ItemSizeWeightTable.WeightOf(SizeTableFolder + name), grip,
                    Vector3.zero, true, null);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.Get(SizeTableFolder + name).Size;
                item.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, key, ExamineFolder + name + ".asset", title, description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
            return reference;
        }

        /// <summary>The art's mesh in the game's palette, its longest side <paramref name="length"/> m.</summary>
        private static Mesh Fitted(string model, string name, float length, out Material[] materials)
        {
            ImportedItemPrefab.EnsureFolder(Art);
            Mesh mesh = ImportedItemPrefab.BakeMesh(model, name, Art + "/" + name + "Mesh.asset", true, out _, out Material[] source);
            float scale = length / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
            mesh.vertices = mesh.vertices.Select(vertex => vertex * scale).ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            materials = ImportedItemPrefab.PaletteMaterials(source);
            return mesh;
        }

        private static T GetOrAdd<T>(GameObject root)
            where T : Component
        {
            T component = root.GetComponent<T>();
            return component != null ? component : root.AddComponent<T>();
        }
    }
}
#endif
