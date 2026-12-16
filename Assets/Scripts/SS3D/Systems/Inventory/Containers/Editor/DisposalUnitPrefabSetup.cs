#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
    /// The bag: a copy of the survival box with its own mesh, material and container. Idempotent. No MenuItem: call
    /// <see cref="SetupAll"/>, or <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.DisposalUnitPrefabSetup.SetupAll</c>.
    /// Its examine lines are seeded by <c>ExamineIdentificationKeySetup.AddExamineFeedbackKeys</c>.
    /// </summary>
    public static class DisposalUnitPrefabSetup
    {
        private const string UnitPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBin.prefab";
        private const string ContainerChild = "Contents";

        private const string AnimatorPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBin.controller";
        private const string FlushClipPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBinOpen.anim";
        private const string LidsClipPath = "Assets/Content/WorldObjects/Furniture/Machines/Supply/DisposalBinLids.anim";

        /// <summary>The flush clip is closed over the mouth by this time; after it the lids sink.</summary>
        private const float FlushClosedAt = 1.5f;

        // By name: the window lives in the UI assembly, which references this one.
        private const string WindowType = "SS3D.UI.MachineInterface.DisposalUnitInterfaceController, SS3D.UI.MachineInterface";

        private const string BagName = "TrashBag";
        private const string BagPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Custodial/TrashBag.prefab";
        private const string BagTemplate = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string BagArt = "Assets/Art/Models/Items/Functional/Tools/Custodial/";
        private const string BagExamine = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Custodial/TrashBag.asset";
        private const string BagMapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string BagContainerChild = "Container";

        public static void SetupAll()
        {
            SetUpUnit();
            SetUpAnimator();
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
        /// Two moves of the lids. A flush closes them over the mouth and pulls them down with what is inside, within
        /// <see cref="DisposalUnitRules.FlushSeconds"/>. Anything else only closes them and opens them again.
        /// </summary>
        private static void SetUpAnimator()
        {
            AnimationClip flush = DB.LoadAssetAtPath<AnimationClip>(FlushClipPath);
            AnimationClip lids = DB.LoadAssetAtPath<AnimationClip>(LidsClipPath);
            if (lids == null)
            {
                lids = new AnimationClip { frameRate = flush.frameRate };
                DB.CreateAsset(lids, LidsClipPath);
            }

            BuildLidsClip(flush, lids);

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

            AnimatorState lidsState = Find("DisposalBinLids");
            if (lidsState == null)
            {
                lidsState = machine.AddState("DisposalBinLids");
            }

            lidsState.motion = lids;
            if (lidsState.transitions.Length == 0)
            {
                AnimatorStateTransition back = lidsState.AddTransition(machine.defaultState);
                back.hasExitTime = true;
                back.exitTime = 1f;
                back.duration = 0f;
            }

            EditorUtility.SetDirty(machine);
        }

        /// <summary>The flush clip's closing, played quickly, held a moment and run backwards.</summary>
        private static void BuildLidsClip(AnimationClip flush, AnimationClip lids)
        {
            const float Close = 0.3f;
            const float Hold = 0.2f;
            const float Length = (Close * 2f) + Hold;

            lids.ClearCurves();
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(flush))
            {
                AnimationCurve source = AnimationUtility.GetEditorCurve(flush, binding);
                AnimationCurve curve = new();
                if (binding.propertyName == "m_Enabled")
                {
                    // Shown while they move; put away as the clip ends.
                    curve.AddKey(new Keyframe(0f, 1f));
                    curve.AddKey(new Keyframe(Length, 0f));
                    Smooth(curve, AnimationUtility.TangentMode.Constant);
                }
                else
                {
                    foreach (Keyframe key in source.keys.Where(key => key.time <= FlushClosedAt + 0.01f))
                    {
                        float share = key.time / FlushClosedAt;
                        curve.AddKey(new Keyframe(share * Close, key.value));
                        curve.AddKey(new Keyframe(Length - (share * Close), key.value));
                    }

                    Smooth(curve, AnimationUtility.TangentMode.ClampedAuto);
                }

                AnimationUtility.SetEditorCurve(lids, binding, curve);
            }

            EditorUtility.SetDirty(lids);
        }

        private static void Smooth(AnimationCurve curve, AnimationUtility.TangentMode mode)
        {
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, mode);
                AnimationUtility.SetKeyRightTangentMode(curve, i, mode);
            }
        }

        private static void BuildBag()
        {
            Mesh mesh = BagMesh();
            Material material = BagMaterial();
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(BagTemplate, BagPath, BagName);
            GameObject root = PrefabUtility.LoadPrefabContents(BagPath);
            try
            {
                root.name = BagName;
                ImportedItemPrefab.ReplaceVisual(root, mesh, new[] { material }, "Attachment", BagContainerChild);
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

                SerializedObject bag = new(GetOrAdd<TrashBag>(root));
                bag.FindProperty("_contents").objectReferenceValue = contents;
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

        /// <summary>A stand-in until there is art: a sagging sack, tied at the neck, turned on a lathe.</summary>
        private static Mesh BagMesh()
        {
            const int Sides = 10;

            // Radius and height, bottom to knot, m.
            (float radius, float height)[] profile =
            {
                (0f, 0f), (0.13f, 0.005f), (0.175f, 0.07f), (0.165f, 0.16f), (0.11f, 0.25f), (0.035f, 0.3f),
                (0.065f, 0.35f), (0f, 0.34f),
            };

            List<Vector3> vertices = new();
            List<int> triangles = new();
            for (int ring = 0; ring < profile.Length - 1; ring++)
            {
                for (int side = 0; side < Sides; side++)
                {
                    // Own corners per face, for flat shading like the station's other props.
                    int first = vertices.Count;
                    vertices.Add(Point(ring, side));
                    vertices.Add(Point(ring + 1, side));
                    vertices.Add(Point(ring + 1, side + 1));
                    vertices.Add(Point(ring, side + 1));
                    triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
                }
            }

            Mesh mesh = new() { name = BagName };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            string path = BagArt + BagName + "Mesh.asset";
            EnsureFolder(BagArt.TrimEnd('/'));
            Mesh existing = DB.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                DB.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            return existing;

            Vector3 Point(int ring, int side)
            {
                float angle = side % Sides * Mathf.PI * 2f / Sides;
                // Creased plastic: every other fold sits a little in.
                float radius = profile[ring].radius * (side % 2 == 0 ? 1f : 0.88f);
                return new Vector3(Mathf.Cos(angle) * radius, profile[ring].height, Mathf.Sin(angle) * radius);
            }
        }

        private static Material BagMaterial()
        {
            string path = BagArt + BagName + ".mat";
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                DB.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", new Color(0.045f, 0.047f, 0.055f));
            material.SetFloat("_Smoothness", 0.55f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void EnsureFolder(string folder)
        {
            if (DB.IsValidFolder(folder))
            {
                return;
            }

            string parent = folder.Substring(0, folder.LastIndexOf('/'));
            EnsureFolder(parent);
            DB.CreateFolder(parent, folder.Substring(folder.LastIndexOf('/') + 1));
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
