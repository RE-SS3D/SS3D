#if UNITY_EDITOR
using System.Linq;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Substances;
using SS3D.Systems.Inventory.Cooler;
using SS3D.Systems.Substances.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Cleaning;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable build of the water cooler's jug and the cooler that takes it (a tier-B recipe, registered on
    /// <see cref="InventoryContentPrefabRecipes"/>). The jug is the glass bottle already in WaterCooler.fbx, stood the right way
    /// up, as an item: a copy of the mug, so it is a vessel that fills, pours and shows its liquid. The liquid is the art's own
    /// liquid mesh, kept as a child and drawn by the Liquid Fill shader, cut at the level the water stands. The cooler loses its
    /// modelled jug and liquid, which were only pictures, and gains a socket where the jug stands on its head, a
    /// <see cref="WaterCooler"/> and a starting jug. How the jug pours (capacity, amounts) is
    /// <see cref="SubstancesContentPrefabSetup"/>'s, applied to it here between building the jug and fitting its liquid and wiring
    /// the cooler.
    /// </summary>
    public static class WaterCoolerPrefabSetup
    {
        public const string JugPath = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/WaterJug.prefab";
        public const string CoolerPath = "Assets/Content/WorldObjects/Furniture/Generic/WaterCooler.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Mug.prefab";
        private const string CoolerModel = "Assets/Art/Models/Furniture/Generic/WaterCooler.fbx";
        private const string JugMesh = "Assets/Art/Models/Furniture/Generic/WaterJugMesh.asset";
        private const string LiquidMesh = "Assets/Art/Models/Furniture/Generic/WaterJugLiquidMesh.asset";
        private const string LiquidMaterial = "Assets/Content/Systems/Substances/WaterJugLiquid.mat";
        private const string LiquidShader = "SS3D/Station Liquid Fill";
        private const string JugName = "WaterJug";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Storage/Substances/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Storage/Substances";
        private const string GripName = "Attachment";
        private const string BodyName = "LiquidBody";
        private const string SlotName = "JugSlot";
        private const string ModelledJug = "Jug";

        // How finely the table of liquid heights is cut: from empty to full.
        private const int LevelSamples = 33;

        // English for what the cooler says: the lines to the one using it, and its examine line with no jug.
        private static readonly (string Key, string English)[] Lines =
        {
            (WaterCoolerLines.Placed, "You set the {2} on the water cooler."),
            (WaterCoolerLines.Taken, "You lift the {2} off the water cooler."),
            ("examine.water_cooler.no_jug", "It has no water jug on it."),
        };

        public static int SetupAll()
        {
            BuildJug(out Vector3 centre);
            SubstancesContentPrefabSetup.SetupPrefab(JugPath);
            return FitJugLiquid(centre) + WireCooler();
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.WaterCoolerPrefabSetup.RunBatch</c></summary>
        public static void RunBatch()
        {
            int done = SetupAll();
            Debug.Log($"[WaterCoolerPrefabSetup] {done} prefab(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        private static int BuildJug(out Vector3 centre)
        {
            Mesh mesh = BakeJug(out centre, out Material[] materials);
            bool existed = DB.LoadAssetAtPath<GameObject>(JugPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, JugPath, JugName);
            GameObject root = PrefabUtility.LoadPrefabContents(JugPath);
            try
            {
                root.name = JugName;
                SerializedObject saved = new(root.GetComponent<Item>());
                // The poses set in the animation viewer stay on a rerun.
                Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : Vector3.zero;
                bool upright = !existed || saved.FindProperty("_restsUpright").boolValue;
                Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                    ? saved.FindProperty("_iconRotation").vector3Value
                    : null;

                // The liquid child stays, so a rerun keeps its ids; FitJugLiquid fits it. The mug's disc goes.
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, GripName, BodyName);
                Transform grip = ImportedItemPrefab.EnsureChild(root, GripName);
                if (!existed)
                {
                    // Carried by the neck, hanging at the side: a bucket's grip, at the top of the jug.
                    grip.SetLocalPositionAndRotation(new Vector3(0f, mesh.bounds.max.y - 0.02f, 0f), Quaternion.Euler(348f, 269.6f, 93.1f));
                }

                SerializedObject hold = new(root.TryGetComponent(out ItemHoldStyle style) ? style : root.AddComponent<ItemHoldStyle>());
                hold.FindProperty("_style").intValue = (int)HoldStyle.Briefcase;
                hold.ApplyModifiedPropertiesWithoutUndo();

                // It spills from its mouth when knocked over, thrown or walked into; thick glass, so it never breaks.
                SerializedObject spill = new(root.TryGetComponent(out Spillable spillable) ? spillable : root.AddComponent<Spillable>());
                spill.FindProperty("_mouth").vector3Value = new Vector3(0f, mesh.bounds.max.y, 0f);
                spill.FindProperty("_shatterSpeed").floatValue = 0f;
                spill.FindProperty("_throwsOut").boolValue = true;
                spill.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out WaterJug _))
                {
                    root.AddComponent<WaterJug>();
                }

                ImportedItemPrefab.WireExamine(root, "items.storage.water_jug", ExamineFolder + JugName + ".asset", "Water jug",
                    "A big glass jug of water, the kind a water cooler takes.");
                ImportedItemPrefab.SetItem(root, reference, "Water jug", ItemSizeWeightTable.WeightOf("Functional/Storage/Substances/" + JugName),
                    grip, rest, upright, icon);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("AttachmentPointAlt").objectReferenceValue = null;
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf("Functional/Storage/Substances/" + JugName);
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, JugPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, JugPath, JugName, MapFolder);
            DB.SaveAssets();
            return 1;
        }

        /// <summary>Rebuilds the cooler around the jug socket.</summary>
        private static int WireCooler()
        {
            AddLines();
            Vector3 centre = JugCentre();
            ObjectAssetReference jug = DB.LoadAssetAtPath<ObjectAssetReference>("Assets/Content/Data/ObjectAssetReferences/" + JugName + ".asset");
            GameObject root = PrefabUtility.LoadPrefabContents(CoolerPath);
            try
            {
                // The modelled jug and its liquid were only a picture of what the socket now holds.
                Transform modelled = root.transform.Find(ModelledJug);
                if (modelled != null)
                {
                    Object.DestroyImmediate(modelled.gameObject);
                }

                AttachedContainer slot = EnsureSlot(root.transform, centre);
                if (!root.TryGetComponent(out WaterCooler cooler))
                {
                    cooler = root.AddComponent<WaterCooler>();
                }

                SerializedObject data = new(cooler);
                data.FindProperty("_jugSlot").objectReferenceValue = slot;
                data.ApplyModifiedPropertiesWithoutUndo();

                // A placed cooler is never authored jug-less: the server packs one on spawn.
                if (!root.TryGetComponent(out ContainerStartingContents starting))
                {
                    starting = root.AddComponent<ContainerStartingContents>();
                }

                SerializedObject packed = new(starting);
                packed.FindProperty("_container").objectReferenceValue = slot;
                SerializedProperty items = packed.FindProperty("_items");
                items.arraySize = 1;
                items.GetArrayElementAtIndex(0).objectReferenceValue = jug;
                packed.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, CoolerPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DB.SaveAssets();
            return 1;
        }

        /// <summary>The jug's mesh from the cooler's art, turned neck up and centred, so it reads as an item that stands on its base.</summary>
        private static Mesh BakeJug(out Vector3 centre, out Material[] materials)
        {
            string modelled = FindJugNode();
            Mesh mesh = ImportedItemPrefab.BakeMesh(CoolerModel, modelled, JugMesh, true, out centre, out materials);
            // Half a turn about the x axis: the art has the jug on its head, in the cooler.
            mesh.vertices = mesh.vertices.Select(vertex => new Vector3(vertex.x, -vertex.y, -vertex.z)).ToArray();
            mesh.normals = mesh.normals.Select(normal => new Vector3(normal.x, -normal.y, -normal.z)).ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>Where the jug's middle sits on the cooler, in the cooler's space: the socket's position.</summary>
        private static Vector3 JugCentre()
        {
            GameObject model = DB.LoadAssetAtPath<GameObject>(CoolerModel);
            MeshFilter source = model.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name == FindJugNode());
            Matrix4x4 pose = model.transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
            Bounds bounds = default;
            bool first = true;
            foreach (Vector3 vertex in source.sharedMesh.vertices)
            {
                Vector3 point = pose.MultiplyPoint3x4(vertex);
                if (first)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }

            return bounds.center;
        }

        // The model names its nodes after the cooler: the jug is the one called Jug that isn't its liquid.
        private static string FindJugNode()
        {
            GameObject model = DB.LoadAssetAtPath<GameObject>(CoolerModel);
            MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
            return filters.Single(filter => filter.name.EndsWith("Jug", System.StringComparison.Ordinal)).name;
        }

        // The art's liquid mesh, turned neck up like the jug and in the same place, as a child drawn by the Liquid Fill shader.
        private static Mesh BakeLiquid(Vector3 jugCentre)
        {
            GameObject model = DB.LoadAssetAtPath<GameObject>(CoolerModel);
            string node = model.GetComponentsInChildren<MeshFilter>(true).Single(filter => filter.name.EndsWith("JugLiquid", System.StringComparison.Ordinal)).name;
            Mesh mesh = ImportedItemPrefab.BakeMesh(CoolerModel, node, LiquidMesh, false, out _, out _);
            mesh.vertices = mesh.vertices.Select(vertex => vertex - jugCentre).Select(vertex => new Vector3(vertex.x, -vertex.y, -vertex.z)).ToArray();
            mesh.normals = mesh.normals.Select(normal => new Vector3(normal.x, -normal.y, -normal.z)).ToArray();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static Material EnsureLiquidMaterial()
        {
            Material material = DB.LoadAssetAtPath<Material>(LiquidMaterial);
            Shader shader = Shader.Find(LiquidShader);
            if (shader == null)
            {
                throw new System.InvalidOperationException("Missing shader " + LiquidShader);
            }

            if (material == null)
            {
                material = new Material(shader) { name = JugName + "Liquid" };
                DB.CreateAsset(material, LiquidMaterial);
            }

            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        // The liquid is the art's own mesh with the Liquid Fill shader; LiquidSurface cuts it at the level, and the profile of the
        // mesh says how high that stands for how much water there is.
        private static int FitJugLiquid(Vector3 jugCentre)
        {
            Mesh liquidMesh = BakeLiquid(jugCentre);
            Material material = EnsureLiquidMaterial();
            GameObject root = PrefabUtility.LoadPrefabContents(JugPath);
            try
            {
                SubstanceContainer container = root.GetComponent<SubstanceContainer>();
                Transform disc = root.transform.Find("LiquidSurface");
                if (disc != null)
                {
                    Object.DestroyImmediate(disc.gameObject);
                }

                Transform body = ImportedItemPrefab.EnsureMeshChild(root, BodyName, liquidMesh, new[] { material }, Vector3.zero);
                body.gameObject.layer = root.layer;
                body.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                body.gameObject.SetActive(false);

                if (!root.TryGetComponent(out LiquidSurface liquid))
                {
                    liquid = root.AddComponent<LiquidSurface>();
                }

                float[] levels = LiquidProfile.Build(liquidMesh.vertices, liquidMesh.triangles, LevelSamples);
                SerializedObject data = new(liquid);
                data.FindProperty("_container").objectReferenceValue = container;
                data.FindProperty("_surface").objectReferenceValue = null;
                data.FindProperty("_body").objectReferenceValue = body.GetComponent<MeshRenderer>();
                data.FindProperty("_bodyRange").vector2Value = new Vector2(liquidMesh.bounds.min.y, liquidMesh.bounds.max.y);
                SerializedProperty table = data.FindProperty("_levels");
                table.arraySize = levels.Length;
                for (int i = 0; i < levels.Length; i++)
                {
                    table.GetArrayElementAtIndex(i).floatValue = levels[i];
                }

                data.FindProperty("_fillsFromMouthWhenInverted").boolValue = true;
                data.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, JugPath);
                DB.SaveAssets();
                return 1;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>One slot for the jug at the middle of where it stands, shown, with no UI and no default interactions: the cooler is the only way in.</summary>
        private static AttachedContainer EnsureSlot(Transform parent, Vector3 position)
        {
            Transform existing = parent.Find(SlotName);
            GameObject slotObject = existing != null ? existing.gameObject : new GameObject(SlotName);
            if (existing == null)
            {
                slotObject.transform.SetParent(parent, false);
            }

            slotObject.transform.SetLocalPositionAndRotation(position, Quaternion.identity);
            if (!slotObject.TryGetComponent(out AttachedContainer slot))
            {
                slot = slotObject.AddComponent<AttachedContainer>();
            }

            SerializedObject so = new(slot);
            so.FindProperty("_size").vector2IntValue = new Vector2Int(1, 1);
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = false;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_hasCustomDisplay").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            // The starting jug is packed on spawn, so saving the slot would stack a second one on load.
            so.FindProperty("_saveContents").boolValue = false;
            so.FindProperty("_startFilter").objectReferenceValue = null;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
            so.FindProperty("_maxWeight").floatValue = 100f;
            so.FindProperty("_attachmentOffset").vector3Value = Vector3.zero;
            so.ApplyModifiedPropertiesWithoutUndo();
            return slot;
        }

        private static void AddLines()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            if (collection == null || collection.GetTable(new LocaleIdentifier("en")) is not StringTable table)
            {
                throw new System.InvalidOperationException("Missing Examine English table");
            }

            foreach ((string key, string english) in Lines)
            {
                table.AddEntry(key, english);
            }

            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);
        }
    }
}
#endif
