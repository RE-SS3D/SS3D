#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for wrapped parcels (design disposal.md §4): a parcel per size, the package wrapper that makes them,
    /// the destination tagger that labels them, the box cutter that opens them, the shreds that tearing one leaves and the
    /// tube a used-up roll leaves; also the rapid pipe dispenser. The art's tape roll core stands for
    /// the tube, its hand labeler for the tagger and, until the game has one, the kitchen knife for the box cutter. Idempotent. No MenuItem: call <see cref="SetupAll"/>, or <c>-executeMethod
    /// SS3D.Systems.Inventory.Containers.Editor.DisposalParcelPrefabSetup.SetupAll</c>.
    /// </summary>
    public static class DisposalParcelPrefabSetup
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/";
        private const string SizeTableFolder = "Functional/Tools/Logistics/";
        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Logistics";
        private const string Packages = "Assets/Art/Models/Items/Functional/Storage/Objects/";
        private const string RollModel = Packages + "PackageWrapper.fbx";
        private const string LabelerModel = "Assets/Art/Models/Items/Functional/Generic/HandLabeler.fbx";
        private const string TubeModel = "Assets/Art/Models/Items/Functional/Tools/Generic/CardboardTube.fbx";
        private const string DispenserModel = "Assets/Art/Models/Items/Functional/Tools/Engineering/RapidPipingDeviceRPD.fbx";
        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Logistics/";
        private const string ContainerChild = "Container";
        private const string GripChild = "Attachment";
        // The left hand's own grip, when the Procedural Animation Viewer gives it one (ViewerHoldPrefabs).
        private const string LeftGripChild = "AttachmentPointAlt";
        private const string NoteChild = "NoteAnchor";
        private const string LabelChild = "TagLabel";
        private const string LabelArtMesh = "ParcelLabel";
        private const string ShredsModel = "Assets/Art/Models/Items/Functional/Storage/Objects/WrappingShreds";
        private const string ShredsPrefab = "Assets/Content/WorldObjects/World/Litter/WrappingShreds.prefab";
        private const string ShredsExamine = "Assets/Content/Data/Examine/String/World/WrappingShreds.asset";
        private const string KnifePrefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Kitchen/KitchenKnife.prefab";
        private const int ShredLooks = 3;
        private const int Sheets = 25;

        // By name: the window lives in the UI assembly, which references this one.
        private const string WindowType = "SS3D.UI.MachineInterface.DestinationTaggerInterfaceController, SS3D.UI.MachineInterface";

        public static void SetupAll()
        {
            ImportedItemPrefab.RegisterSound("Assets/Art/Sound/Furniture/Disposal/TG/DisposalBoxCut.ogg");
            NetworkObject shreds = BuildShreds();
            ObjectAssetReference small = BuildParcel("ParcelSmall", 0.2f, shreds);
            ObjectAssetReference normal = BuildParcel("Parcel", 0.32f, shreds);
            ObjectAssetReference bulky = BuildParcel("ParcelBulky", 0.48f, shreds);
            ObjectAssetReference huge = BuildParcel("ParcelHuge", 0.68f, shreds);

            // By size class: tiny and small things make the same parcel.
            BuildBoxCutter(BuildWrapper(new[] { small, small, normal, bulky, huge }, BuildTube()));
            BuildTagger();
            BuildDispenser();
            DB.SaveAssets();
        }

        private static ObjectAssetReference BuildParcel(string name, float length, NetworkObject shreds)
        {
            Mesh mesh = Fitted(Packages + name + ".fbx", name, length, out Material[] materials);
            // One sticker for every size of parcel.
            Mesh label = ImportedItemPrefab.BakeMesh(Packages + "Parcel.fbx", LabelArtMesh, Art + "/ParcelLabelMesh.asset", false,
                out _, out Material[] labelSource);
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

                    Transform tag = ImportedItemPrefab.EnsureChild(root, LabelChild);
                    tag.gameObject.layer = root.layer;
                    GetOrAdd<MeshFilter>(tag.gameObject).sharedMesh = label;
                    Draw(GetOrAdd<MeshRenderer>(tag.gameObject), ImportedItemPrefab.PaletteMaterials(labelSource));
                    ParcelShape.PlaceSticker(tag, label.bounds, mesh.bounds, Vector3.one);
                    tag.gameObject.SetActive(false);

                    SerializedObject parcel = new(GetOrAdd<Parcel>(root));
                    parcel.FindProperty("_label").objectReferenceValue = tag.gameObject;
                    parcel.FindProperty("_shreds").objectReferenceValue = shreds;
                    parcel.FindProperty("_noteAnchor").objectReferenceValue = note;
                    parcel.FindProperty("_contents").objectReferenceValue = contents;
                    parcel.ApplyModifiedPropertiesWithoutUndo();
                });
        }

        private static ObjectAssetReference BuildWrapper(IReadOnlyList<ObjectAssetReference> parcels, ObjectAssetReference tube)
        {
            Mesh mesh = Fitted(RollModel, "PackageWrapper", 0.84f, out Material[] materials);
            return Build("PackageWrapper", "Package Wrapper", "items.tools.package_wrapper",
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

                    wrapper.FindProperty("_core").objectReferenceValue = tube;
                    wrapper.ApplyModifiedPropertiesWithoutUndo();
                });
        }

        private static ObjectAssetReference BuildTube()
        {
            Mesh mesh = Fitted(TubeModel, "CardboardTube", 0.11f, out Material[] materials);
            return Build("CardboardTube", "Cardboard Tube", "items.tools.cardboard_tube", "A tube... of cardboard.", mesh,
                materials, keepContainer: false, (root, reference) => { });
        }

        private static void BuildDispenser()
        {
            Mesh mesh = Fitted(DispenserModel, "RapidPipeDispenser", 0.45f, out Material[] materials);
            Build("RapidPipeDispenser", "Rapid Pipe Dispenser", "items.tools.rapid_pipe_dispenser",
                "A device used to rapidly pipe things.", mesh, materials, keepContainer: false,
                (root, reference) =>
                {
                    GetOrAdd<RapidPipeDispenser>(root);
                    // Aimed as a pistol: the model's open ring, its head, is at -Z; the angled piece at +Z is the grip.
                    RangedItemExtension.SetUp(root, WeaponHoldStyle.Pistol, new Vector3(0f, 0.045f, -0.22f), Quaternion.Euler(0f, 180f, 0f));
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

        /// <summary>A hand tool of Cargo's from <paramref name="mesh"/>, on the shared small-box base.</summary>
        public static ObjectAssetReference Build(string name, string title, string key, string description, Mesh mesh,
            Material[] materials, bool keepContainer, Action<GameObject, ObjectAssetReference> configure)
        {
            string path = Folder + name + ".prefab";
            // A grip set by hand (the Procedural Animation Viewer's carry hold) stays: only a new prefab is given the default one.
            bool existed = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                Item before = root.GetComponent<Item>();
                Transform leftGrip = existed && before != null && before.AttachmentPointAlt != null
                    && before.AttachmentPointAlt != before.AttachmentPoint ? before.AttachmentPointAlt : null;
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials,
                    keepContainer ? new[] { GripChild, LeftGripChild, ContainerChild, NoteChild, LabelChild } : new[] { GripChild, LeftGripChild });
                if (root.TryGetComponent(out ContainerStartingContents starting))
                {
                    UnityEngine.Object.DestroyImmediate(starting, true);
                }

                // Nothing opens or looks into these.
                if (root.TryGetComponent(out ContainerInteractive interactive))
                {
                    UnityEngine.Object.DestroyImmediate(interactive, true);
                }

                // The template is a box; nothing built from it is one.
                if (root.TryGetComponent(out WrappableBox box))
                {
                    UnityEngine.Object.DestroyImmediate(box, true);
                }

                // The template lies frozen where a map puts it; these drop onto the floor.
                SerializedObject body = new(root.GetComponent<Rigidbody>());
                body.FindProperty("m_IsKinematic").boolValue = false;
                body.ApplyModifiedPropertiesWithoutUndo();

                Transform grip = ImportedItemPrefab.EnsureChild(root, GripChild);
                if (!existed)
                {
                    grip.localPosition = new Vector3(0f, mesh.bounds.center.y, 0f);
                }

                configure(root, reference);
                ImportedItemPrefab.SetItem(root, reference, title, ItemSizeWeightTable.WeightOf(SizeTableFolder + name), grip,
                    Vector3.zero, true, null);
                SerializedObject item = new(root.GetComponent<Item>());
                if (leftGrip != null)
                {
                    item.FindProperty("AttachmentPointAlt").objectReferenceValue = leftGrip;
                }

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

        /// <summary>A copy of the kitchen knife, model and all, until the art has a box cutter.</summary>
        private static void BuildBoxCutter(ObjectAssetReference wrapper)
        {
            const string name = "BoxCutter";
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(KnifePrefab, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_asset").objectReferenceValue = reference;
                item.FindProperty("_name").stringValue = "Box Cutter";
                item.FindProperty("_weight").floatValue = ItemSizeWeightTable.WeightOf(SizeTableFolder + name);
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.Get(SizeTableFolder + name).Size;
                item.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject cutter = new(GetOrAdd<BoxCutter>(root));
                cutter.FindProperty("_wrapper").objectReferenceValue = wrapper;
                cutter.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "items.tools.box_cutter", ExamineFolder + name + ".asset", "Box Cutter",
                    "A tool for cutting boxes, or throats.");
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>The paper a torn-open parcel leaves: one of the art's three heaps, on the floor for a mop.</summary>
        private static NetworkObject BuildShreds()
        {
            ImportedItemPrefab.EnsureFolder(Art);
            Mesh[] looks = new Mesh[ShredLooks];
            Material[] materials = null;
            for (int i = 0; i < looks.Length; i++)
            {
                string name = "WrappingShreds" + (i + 1) + "Mesh";
                looks[i] = ImportedItemPrefab.BakeMesh(ShredsModel + (i + 1) + ".fbx", name, Art + "/" + name + ".asset", true,
                    out _, out Material[] source);
                materials = ImportedItemPrefab.PaletteMaterials(source);
            }

            ImportedItemPrefab.EnsureFolder(System.IO.Path.GetDirectoryName(ShredsPrefab).Replace('\\', '/'));
            if (DB.LoadAssetAtPath<GameObject>(ShredsPrefab) == null)
            {
                GameObject made = new("WrappingShreds");
                PrefabUtility.SaveAsPrefabAsset(made, ShredsPrefab);
                UnityEngine.Object.DestroyImmediate(made);
            }

            GameObject root = PrefabUtility.LoadPrefabContents(ShredsPrefab);
            try
            {
                GetOrAdd<NetworkObject>(root);
                MeshFilter filter = GetOrAdd<MeshFilter>(root);
                filter.sharedMesh = looks[0];
                MeshRenderer renderer = GetOrAdd<MeshRenderer>(root);
                Draw(renderer, materials);
                renderer.shadowCastingMode = ShadowCastingMode.Off;

                SerializedObject litter = new(GetOrAdd<FloorLitter>(root));
                SerializedProperty list = litter.FindProperty("_looks");
                list.arraySize = looks.Length;
                for (int i = 0; i < looks.Length; i++)
                {
                    list.GetArrayElementAtIndex(i).objectReferenceValue = looks[i];
                }

                litter.FindProperty("_shown").objectReferenceValue = filter;
                litter.ApplyModifiedPropertiesWithoutUndo();
                GetOrAdd<Selectable>(root);
                ImportedItemPrefab.WireExamine(root, "world.wrapping_shreds", ShredsExamine, "Wrapping Shreds",
                    "Torn pieces of cardboard and paper, left over from a package.");
                PrefabUtility.SaveAsPrefabAsset(root, ShredsPrefab);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return DB.LoadAssetAtPath<GameObject>(ShredsPrefab).GetComponent<NetworkObject>();
        }

        private static void Draw(MeshRenderer renderer, Material[] materials)
        {
            renderer.sharedMaterials = materials;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static void Scale(Mesh mesh, float scale)
        {
            mesh.vertices = mesh.vertices.Select(vertex => vertex * scale).ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
        }

        /// <summary>
        /// The art's mesh in the game's palette, its longest side <paramref name="length"/> m. Of a model with several,
        /// the one called <paramref name="part"/>.
        /// </summary>
        public static Mesh Fitted(string model, string name, float length, out Material[] materials, string part = null)
        {
            ImportedItemPrefab.EnsureFolder(Art);
            Mesh mesh = ImportedItemPrefab.BakeMesh(model, part ?? name, Art + "/" + name + "Mesh.asset", true, out _, out Material[] source);
            float scale = length / Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z);
            Scale(mesh, scale);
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
