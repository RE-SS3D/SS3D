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
        private const string HookChild = "TaggerMount";

        // Where the tagger's middle hangs out from the unit's centre: its side wall (the foot is wider) and half a tagger.
        private const float HookReach = 0.421f;
        private const string TaggerPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/DestinationTagger.prefab";

        private const string ChuteName = "DeliveryChute";
        private const string ChutePath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DeliveryChute.prefab";
        private const string OutletPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalOutlet.prefab";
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

                SetUpTaggerMount(root, bounds);
                PrefabUtility.SaveAsPrefabAsset(root, UnitPath);
                Debug.Log($"[DisposalUnitPrefabSetup] unit set up: mesh bounds {bounds}, lid top {top}");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The hook on the unit's right side where a destination tagger hangs (<see cref="DisposalTaggerMount"/>).</summary>
        private static void SetUpTaggerMount(GameObject root, Bounds body)
        {
            Transform hook = ImportedItemPrefab.EnsureChild(root, HookChild);
            Transform display = ImportedItemPrefab.EnsureChild(hook.gameObject, "Display");
            // The tagger hangs nose up, its grip where the display is.
            Transform grip = DB.LoadAssetAtPath<GameObject>(TaggerPath).transform.Find("Attachment");
            Quaternion hung = Quaternion.LookRotation(Vector3.up, Vector3.right);
            Vector3 at = new(HookReach, body.min.y + (body.size.y * 0.62f), body.center.z);
            display.SetLocalPositionAndRotation(at + (hung * grip.localPosition), hung * grip.localRotation);

            AttachedContainer container = GetOrAdd<AttachedContainer>(hook.gameObject);
            ContainerItemDisplay shown = GetOrAdd<ContainerItemDisplay>(hook.gameObject);
            GetOrAdd<DisposalTaggerSlot>(hook.gameObject);
            shown.attachedContainer = container;
            container.ContainerItemDisplay = shown;

            SerializedObject slot = new(container);
            slot.FindProperty("_automaticContainerSetUp").boolValue = false;
            slot.FindProperty("_hasUi").boolValue = false;
            slot.FindProperty("_isInteractive").boolValue = false;
            slot.FindProperty("_isOpenable").boolValue = false;
            slot.FindProperty("_onlyStoreWhenOpen").boolValue = false;
            slot.FindProperty("_attachItems").boolValue = true;
            slot.FindProperty("_hideItems").boolValue = false;
            slot.FindProperty("_hasCustomInteraction").boolValue = true;
            slot.FindProperty("_hasCustomDisplay").boolValue = true;
            slot.FindProperty("_numberDisplay").intValue = 1;
            SerializedProperty displays = slot.FindProperty("_displays");
            displays.arraySize = 1;
            displays.GetArrayElementAtIndex(0).objectReferenceValue = display;
            slot.FindProperty("_size").vector2IntValue = new Vector2Int(1, 1);
            slot.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
            slot.FindProperty("_maxWeight").floatValue = 100f;
            slot.FindProperty("_saveContents").boolValue = true;
            slot.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject mount = new(GetOrAdd<DisposalTaggerMount>(root));
            mount.FindProperty("_slot").objectReferenceValue = container;
            mount.ApplyModifiedPropertiesWithoutUndo();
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
            // It wears the outlet's body and doors, which show which way it faces.
            GameObject outlet = DB.LoadAssetAtPath<GameObject>(OutletPath);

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

                // Nothing of the pump, the handle or the lids: a chute has no window, lamps or power draw.
                Type window = Type.GetType(WindowType) ?? throw new InvalidOperationException("Missing " + WindowType);
                Remove(root, window);
                Remove(root, typeof(DisposalUnitLampView));
                Remove(root, typeof(DisposalPowerConsumer));
                // Only a unit has the tagger's hook (/tg/ bin).
                Remove(root, typeof(DisposalTaggerMount));
                Transform hook = root.transform.Find(HookChild);
                if (hook != null)
                {
                    UnityEngine.Object.DestroyImmediate(hook.gameObject);
                }

                root.GetComponent<MeshFilter>().sharedMesh = outlet.GetComponent<MeshFilter>().sharedMesh;
                root.GetComponent<MeshRenderer>().sharedMaterials = outlet.GetComponent<MeshRenderer>().sharedMaterials;
                BoxCollider box = root.GetComponent<BoxCollider>();
                BoxCollider shape = outlet.GetComponent<BoxCollider>();
                box.center = shape.center;
                box.size = shape.size;
                CopyPart(root, outlet.transform.Find("DoorLeft"));
                CopyPart(root, outlet.transform.Find("DoorRight"));
                CopyDoorAnimation(root, outlet);

                SerializedObject unit = new(root.GetComponent<DisposalUnit>());
                unit.FindProperty("_chute").boolValue = true;
                unit.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.delivery_chute", ChuteExamine, "Delivery Chute",
                    "A chute for big and small packages alike!");
                PrefabUtility.SaveAsPrefabAsset(root, ChutePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DisposalPipePrefabSetup.RegisterTile(reference, ChutePath, ChuteName, UnitTiles + "DisposalBin.asset",
                UnitTiles + ChuteName + ".asset");
        }

        /// <summary>A child of <paramref name="root"/> looking and sitting as <paramref name="source"/> does.</summary>
        private static void CopyPart(GameObject root, Transform source)
        {
            Transform part = ImportedItemPrefab.EnsureChild(root, source.name);
            part.gameObject.layer = source.gameObject.layer;
            part.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            part.localScale = source.localScale;
            if (!part.TryGetComponent(out MeshFilter filter))
            {
                filter = part.gameObject.AddComponent<MeshFilter>();
            }

            if (!part.TryGetComponent(out MeshRenderer renderer))
            {
                renderer = part.gameObject.AddComponent<MeshRenderer>();
            }

            filter.sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            MeshRenderer from = source.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = from.sharedMaterials;
            renderer.lightProbeUsage = from.lightProbeUsage;
            renderer.reflectionProbeUsage = from.reflectionProbeUsage;
        }

        /// <summary>The outlet's animator, so the doors slide, and what tells clients to.</summary>
        private static void CopyDoorAnimation(GameObject root, GameObject outlet)
        {
            if (!root.TryGetComponent(out Animator animator))
            {
                animator = root.AddComponent<Animator>();
            }

            EditorUtility.CopySerialized(outlet.GetComponent<Animator>(), animator);
            if (!root.TryGetComponent(out FishNet.Component.Animating.NetworkAnimator networked))
            {
                UnityEditorInternal.ComponentUtility.CopyComponent(outlet.GetComponent<FishNet.Component.Animating.NetworkAnimator>());
                UnityEditorInternal.ComponentUtility.PasteComponentAsNew(root);
                networked = root.GetComponent<FishNet.Component.Animating.NetworkAnimator>();
            }

            SerializedObject sync = new(networked);
            sync.FindProperty("_animator").objectReferenceValue = animator;
            // The pasted component still names the outlet's network object.
            UnityEngine.Object own = root.GetComponent<FishNet.Object.NetworkObject>();
            sync.FindProperty("_addedNetworkObject").objectReferenceValue = own;
            sync.FindProperty("_networkObjectCache").objectReferenceValue = own;
            sync.ApplyModifiedPropertiesWithoutUndo();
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
                    "It's the heavy-duty black polymer kind. Time to take out the trash!");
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
