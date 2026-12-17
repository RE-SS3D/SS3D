#if UNITY_EDITOR
using System;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for the disposal unit (design disposal.md §2) and the trash bag that empties into it (cleaning.md §5).
    /// The unit: the bin prefab gets a hidden container, <see cref="DisposalUnit"/>, its power draw, its lamps and its window.
    /// The delivery chute: a copy of that unit, in chute mode, with the chemical dispenser's model until it has its own.
    /// The bag: a copy of the survival box with its own mesh, material and container. Idempotent. No MenuItem: call
    /// <see cref="SetupAll"/>, or <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.DisposalUnitPrefabSetup.SetupAll</c>.
    /// Its examine lines are seeded by <c>ExamineIdentificationKeySetup.AddExamineFeedbackKeys</c>.
    /// </summary>
    public static class DisposalUnitPrefabSetup
    {
        private const string UnitPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBin.prefab";
        private const string ContainerChild = "Contents";

        private const string ChuteName = "DeliveryChute";
        private const string ChutePath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DeliveryChute.prefab";
        private const string DispenserPath = "Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab";
        private const string UnitTiles = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Disposal/";
        private const string ChuteExamine = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/DeliveryChute.asset";

        private const string AnimatorPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBin.controller";
        private const string FlushClipPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBinOpen.anim";

        // By name: the window lives in the UI assembly, which references this one.
        private const string WindowType = "SS3D.UI.MachineInterface.DisposalUnitInterfaceController, SS3D.UI.MachineInterface";

        private const string BagName = "TrashBag";
        private const string BagPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Custodial/TrashBag.prefab";
        private const string BagTemplate = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string BagArt = "Assets/Art/Models/Items/Functional/Tools/Custodial/";
        private const string BagExamine = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Custodial/TrashBag.asset";
        private const string BagMapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string BagContainerChild = "Container";
        private const string BagModel = BagArt + "TrashBag.fbx";

        // Empty, holding some, more than ten things, twenty or more (TrashBag.FillOf), as exported from the art's shape keys.
        private static readonly string[] BagShapes = { "TrashBagEmpty", "TrashBag", "TrashBagHalf", "TrashBagFull" };

        public static void SetupAll()
        {
            SetUpUnit();
            SetUpAnimator();
            BuildChute();
            BuildBag();
            DB.SaveAssets();
        }

        private static void SetUpUnit()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(UnitPath);
            try
            {
                Transform child = ImportedItemPrefab.EnsureChild(root, ContainerChild);
                AttachedContainer contents = GetOrAdd<AttachedContainer>(child.gameObject);
                SerializedObject container = new(contents);
                container.FindProperty("_automaticContainerSetUp").boolValue = false;
                container.FindProperty("_hasUi").boolValue = false;
                container.FindProperty("_isInteractive").boolValue = false;
                container.FindProperty("_isOpenable").boolValue = false;
                container.FindProperty("_onlyStoreWhenOpen").boolValue = false;
                container.FindProperty("_attachItems").boolValue = true;
                container.FindProperty("_hideItems").boolValue = true;
                container.FindProperty("_type").intValue = (int)ContainerType.None;
                // More room than anyone fills: /tg/'s unit has no limit but each thing's size.
                container.FindProperty("_size").vector2IntValue = new Vector2Int(40, 40);
                container.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
                container.FindProperty("_maxWeight").floatValue = 100000f;
                container.FindProperty("_saveContents").boolValue = true;
                container.ApplyModifiedPropertiesWithoutUndo();

                DisposalUnit unit = GetOrAdd<DisposalUnit>(root);
                SerializedObject unitData = new(unit);
                unitData.FindProperty("_contents").objectReferenceValue = contents;
                unitData.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject power = new(GetOrAdd<DisposalPowerConsumer>(root));
                power.FindProperty("_powerConsumptionIdle").floatValue = 0.05f;
                power.FindProperty("_powerConsumptionInUse").floatValue = 0.1f;
                power.ApplyModifiedPropertiesWithoutUndo();

                // On top of the closed lids, towards the front.
                Bounds bounds = root.GetComponent<MeshRenderer>().localBounds;
                float top = bounds.max.y;
                foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Bounds local = renderer.localBounds;
                    Vector3 highest = root.transform.InverseTransformPoint(
                        renderer.transform.TransformPoint(new Vector3(local.center.x, local.max.y, local.center.z)));
                    top = Mathf.Max(top, highest.y);
                }

                SerializedObject lamps = new(GetOrAdd<DisposalUnitLampView>(root));
                lamps.FindProperty("_lampPosition").vector3Value =
                    new Vector3(bounds.center.x, top + 0.0125f, bounds.max.z - 0.06f);
                lamps.ApplyModifiedPropertiesWithoutUndo();

                Type window = Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType);
                if (root.GetComponent(window) == null)
                {
                    root.AddComponent(window);
                }

                PrefabUtility.SaveAsPrefabAsset(root, UnitPath);
                Debug.Log($"[DisposalUnitPrefabSetup] unit set up: mesh bounds {bounds}, lid top {top}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// The lids move for a flush only: they close over the mouth and pull down what is inside, within
        /// <see cref="DisposalUnitRules.FlushSeconds"/>.
        /// </summary>
        private static void SetUpAnimator()
        {
            AnimationClip flush = DB.LoadAssetAtPath<AnimationClip>(FlushClipPath);
            AnimatorStateMachine machine = DB.LoadAssetAtPath<AnimatorController>(AnimatorPath).layers[0].stateMachine;
            AnimatorState Find(string name) => machine.states.Select(child => child.state).FirstOrDefault(state => state.name == name);

            AnimatorState flushState = Find("DisposalBinFlush");
            if (flushState == null)
            {
                flushState = Find("DisposalBinOpen");
            }

            flushState.name = "DisposalBinFlush";
            flushState.speed = flush.length / DisposalUnitRules.FlushSeconds;
            EditorUtility.SetDirty(flushState);
        }

        private static void BuildChute()
        {
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(UnitPath, ChutePath, ChuteName);
            GameObject dispenser = DB.LoadAssetAtPath<GameObject>(DispenserPath);
            MeshFilter model = dispenser.GetComponentsInChildren<MeshFilter>(true)
                .First(filter => filter.sharedMesh != null && filter.sharedMesh.name == "ChemicalDispenser");

            GameObject root = PrefabUtility.LoadPrefabContents(ChutePath);
            try
            {
                root.name = ChuteName;
                foreach (string lid in new[] { "LidLeft", "LidRight" })
                {
                    Transform found = root.transform.Find(lid);
                    if (found != null)
                    {
                        UnityEngine.Object.DestroyImmediate(found.gameObject);
                    }
                }

                // Nothing of the pump, the handle or the lids: a chute has no window, lamps or power draw, and nothing moves.
                Type window = Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType);
                Remove(root, window);
                Remove(root, typeof(DisposalUnitLampView));
                Remove(root, typeof(DisposalPowerConsumer));
                Remove(root, typeof(FishNet.Component.Animating.NetworkAnimator));
                Remove(root, typeof(Animator));

                root.GetComponent<MeshFilter>().sharedMesh = model.sharedMesh;
                root.GetComponent<MeshRenderer>().sharedMaterials = model.GetComponent<MeshRenderer>().sharedMaterials;
                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = model.sharedMesh.bounds.center;
                box.size = model.sharedMesh.bounds.size;

                SerializedObject unit = new(root.GetComponent<DisposalUnit>());
                unit.FindProperty("_chute").boolValue = true;
                unit.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.delivery_chute", ChuteExamine, "Delivery Chute",
                    "Whatever goes into its front leaves through the disposal pipes at once.");
                PrefabUtility.SaveAsPrefabAsset(root, ChutePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DisposalPipePrefabSetup.RegisterTile(reference, ChutePath, ChuteName, UnitTiles + "DisposalBin.asset",
                UnitTiles + ChuteName + ".asset");
        }

        private static void Remove(GameObject root, Type type)
        {
            if (root.TryGetComponent(type, out Component component))
            {
                UnityEngine.Object.DestroyImmediate(component, true);
            }
        }

        private static void BuildBag()
        {
            Mesh[] shapes = BagMeshes(out Material[] materials);
            Mesh mesh = shapes[0];
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(BagTemplate, BagPath, BagName);
            GameObject root = PrefabUtility.LoadPrefabContents(BagPath);
            try
            {
                root.name = BagName;
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, "Attachment", BagContainerChild);
                if (root.TryGetComponent(out ContainerStartingContents starting))
                {
                    UnityEngine.Object.DestroyImmediate(starting, true);
                }

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                // Held by its knot.
                grip.localPosition = new Vector3(0f, mesh.bounds.max.y, 0f);

                AttachedContainer contents = root.transform.Find(BagContainerChild).GetComponent<AttachedContainer>();
                ItemSizeWeightTable.ContainerEntry size = default;
                foreach (ItemSizeWeightTable.ContainerEntry entry in ItemSizeWeightTable.Containers)
                {
                    if (entry.PrefabPath == BagPath)
                    {
                        size = entry;
                    }
                }

                SerializedObject container = new(contents);
                container.FindProperty("_size").vector2IntValue = size.Size;
                container.FindProperty("_maxSizeClass").enumValueIndex = (int)size.MaxSizeClass;
                container.FindProperty("_maxWeight").floatValue = size.MaxWeight;
                container.FindProperty("_saveContents").boolValue = true;
                container.ApplyModifiedPropertiesWithoutUndo();

                GetOrAdd<TrashBagContents>(contents.gameObject);
                SerializedObject bag = new(GetOrAdd<TrashBag>(root));
                bag.FindProperty("_contents").objectReferenceValue = contents;
                SerializedProperty fills = bag.FindProperty("_fillMeshes");
                fills.arraySize = shapes.Length;
                for (int i = 0; i < shapes.Length; i++)
                {
                    fills.GetArrayElementAtIndex(i).objectReferenceValue = shapes[i];
                }

                bag.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.SetItem(root, reference, "Trash Bag",
                    ItemSizeWeightTable.WeightOf("Functional/Tools/Custodial/" + BagName), grip, Vector3.zero, true, null);
                ImportedItemPrefab.WireExamine(root, "items.tools.trash_bag", BagExamine, "Trash Bag",
                    "A black bag for the station's rubbish. Empties into a disposal unit.");
                PrefabUtility.SaveAsPrefabAsset(root, BagPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, BagPath, BagName, BagMapFolder);
        }

        private static Mesh[] BagMeshes(out Material[] materials)
        {
            Mesh[] meshes = new Mesh[BagShapes.Length];
            Material[] source = null;
            for (int i = 0; i < meshes.Length; i++)
            {
                meshes[i] = ImportedItemPrefab.BakeMesh(BagModel, BagShapes[i], BagArt + BagShapes[i] + "Mesh.asset", false,
                    out _, out source);
            }

            materials = ImportedItemPrefab.PaletteMaterials(source);
            return meshes;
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
