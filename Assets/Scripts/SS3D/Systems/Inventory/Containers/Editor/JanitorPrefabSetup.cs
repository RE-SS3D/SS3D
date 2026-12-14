#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable build of what a janitor cleans with (cleaning.md §3): the mop and the bucket, from SS3D-Art through
    /// Tools/export_item_meshes.py; galoshes, which are the jackboots in yellow rubber until someone models a pair; and the
    /// sink, which only gains its tap. Mop and bucket start as a copy of the mug, the open container there already was. A
    /// rebuild keeps the poses and grips set in the Item Pose Editor. Runs from <see cref="InventoryContentPrefabRecipes"/>,
    /// before the size/weight recipe.
    /// </summary>
    public static class JanitorPrefabSetup
    {
        public const string MopPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Custodial/Mop.prefab";
        public const string BucketPath = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Bucket.prefab";
        public const string GaloshesPath = "Assets/Content/WorldObjects/Items/Clothing/ShoeGaloshes.prefab";
        public const string SinkPath = "Assets/Content/WorldObjects/Furniture/Generic/Sink.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Mug.prefab";
        private const string JackbootsPath = "Assets/Content/WorldObjects/Items/Clothing/ShoeJackboots.prefab";
        private const string MopArt = "Assets/Art/Models/Items/Functional/Tools/Custodial/Mop";
        private const string BucketArt = "Assets/Art/Models/Items/Functional/Storage/Substances/Bucket";
        private const string GaloshesArt = "Assets/Art/Models/Items/Clothing/Jobs/Meshes/ShoeGaloshes";
        private const string SurfaceArt = "Assets/Content/Systems/Substances/LiquidSurface";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/";
        private const string Sounds = "Assets/Art/Sound/World/Fluids/";
        private const string VisualName = "Visual";
        private const string SurfaceName = "Liquid";
        private const string GripName = "Attachment";

        // Millilitres: a bucket does ten mops, a mop five tiles.
        private const float BucketMl = 5000f;
        private const float MopMl = 500f;

        // Of the size it was modelled, half a metre across: too wide to carry beside a leg.
        private const float BucketScale = 0.75f;

        // Metres up the modelled bucket from its foot the water stands when there's hardly any and when it's full, and how wide
        // it is there.
        private static readonly Vector2 WaterHeight = new(0.05f, 0.3f);
        private static readonly Vector2 WaterRadius = new(0.148f, 0.196f);

        // The palette's yellow and its ochre, for rubber and its sole.
        private static readonly Vector2 Rubber = new(0.969f, 0.281f);
        private static readonly Vector2 Sole = new(0.031f, 0.281f);

        // Metres up the boot's mesh, which is centred: a piece of it that stays below this is the sole.
        private const float SoleTop = -0.14f;

        public static int SetupAll()
        {
            ImportedItemPrefab.RegisterSound(Sounds + "Slosh.ogg");
            ImportedItemPrefab.RegisterSound(Sounds + "SinkFaucet.ogg");
            ImportedItemPrefab.RegisterSound(Sounds + "Splash.ogg");
            ImportedItemPrefab.RegisterSound(Sounds + "Pour.ogg");
            BuildMop();
            BuildBucket();
            BuildGaloshes();
            WireSink();
            DB.SaveAssets();
            return 4;
        }

        private static void BuildMop()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(MopArt + ".fbx", "Mop", MopArt + "Mesh.asset", true, out _, out Material[] source);
            Material[] materials = ImportedItemPrefab.PaletteMaterials(source);
            Build("Mop", MopPath, MapFolder + "Functional/Tools/Custodial", true, new Vector3(90f, 0f, 0f), root =>
            {
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, GripName, VisualName);
                MoveVisualToChild(root, mesh, materials);
                Remove<PourOutExtension>(root);
                Remove<SubstanceContainerExaminable>(root);
                SetContainer(root, MopMl, false);

                Vector3 head = new(0f, mesh.bounds.min.y, 0f);
                Vector3 top = new(0f, mesh.bounds.max.y, 0f);
                Mop mop = Ensure<Mop>(root);
                SerializedObject data = new(mop);
                data.FindProperty("_visual").objectReferenceValue = root.transform.Find(VisualName);
                data.FindProperty("_head").vector3Value = head;
                data.FindProperty("_top").vector3Value = top;
                data.ApplyModifiedPropertiesWithoutUndo();
                SetHold(root, HoldStyle.Candle);
                ImportedItemPrefab.WireExamine(root, "items.tools.mop", ExamineFolder + "Functional/Tools/Custodial/Mop.asset", "Mop",
                    "A mop. Wet it first; it leaves behind whatever it was wetted with.");
            }, grip => grip.SetLocalPositionAndRotation(new Vector3(0f, 0.04f, 0f), Quaternion.Euler(274.1f, 89f, 358f)));
        }

        private static void BuildBucket()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(BucketArt + ".fbx", "Bucket", BucketArt + "Mesh.asset", true, out _, out Material[] source);
            mesh.vertices = mesh.vertices.Select(vertex => vertex * BucketScale).ToArray();
            mesh.RecalculateBounds();
            Material[] materials = ImportedItemPrefab.PaletteMaterials(source);
            Build("Bucket", BucketPath, MapFolder + "Functional/Storage/Substances", true, Vector3.zero, root =>
            {
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, GripName, SurfaceName);
                SetContainer(root, BucketMl, true);
                Ensure<MopBucket>(root);

                Transform water = ImportedItemPrefab.EnsureMeshChild(root, SurfaceName, SurfaceMesh(), new[] { SurfaceMaterial() }, Vector3.zero);
                water.gameObject.layer = root.layer;
                MeshRenderer renderer = water.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.enabled = true;
                // Shown once there's something in it, so not in the icon either.
                water.gameObject.SetActive(false);
                water.localScale = new Vector3(WaterRadius.x, 1f, WaterRadius.x) * BucketScale;

                float foot = mesh.bounds.min.y;
                SerializedObject data = new(Ensure<LiquidSurface>(root));
                data.FindProperty("_container").objectReferenceValue = root.GetComponent<SubstanceContainer>();
                data.FindProperty("_surface").objectReferenceValue = renderer;
                data.FindProperty("_height").vector2Value = (WaterHeight * BucketScale) + (Vector2.one * foot);
                data.FindProperty("_radius").vector2Value = WaterRadius * BucketScale;
                data.ApplyModifiedPropertiesWithoutUndo();

                // It spills from its rim when knocked over, thrown or walked into.
                SerializedObject spill = new(Ensure<Spillable>(root));
                spill.FindProperty("_mouth").vector3Value = new Vector3(0f, mesh.bounds.max.y, 0f);
                spill.ApplyModifiedPropertiesWithoutUndo();
                SetHold(root, HoldStyle.Briefcase);
                ImportedItemPrefab.WireExamine(root, "items.storage.bucket", ExamineFolder + "Functional/Storage/Substances/Bucket.asset", "Bucket",
                    "It's a bucket.");
            }, grip => grip.SetLocalPositionAndRotation(new Vector3(0f, mesh.bounds.max.y - 0.012f, 0f), Quaternion.Euler(348f, 269.6f, 93.1f)));
        }

        /// <summary>What mop and bucket share: the template's copy, dressed, then identity, pose and registration.</summary>
        private static void Build(string name, string path, string mapFolder, bool restsUpright, Vector3 firstRest, Action<GameObject> dress,
            Action<Transform> firstGrip)
        {
            bool existed = DB.LoadAssetAtPath<GameObject>(path) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                SerializedObject saved = new(root.GetComponent<Item>());
                Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : firstRest;
                bool upright = existed ? saved.FindProperty("_restsUpright").boolValue : restsUpright;
                Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                    ? saved.FindProperty("_iconRotation").vector3Value
                    : null;
                dress(root);
                Transform grip = ImportedItemPrefab.EnsureChild(root, GripName);
                if (!existed)
                {
                    firstGrip(grip);
                }

                ImportedItemPrefab.SetItem(root, reference, name, WeightOf(path), grip, rest, upright, icon);
                // The left hand takes the same grip mirrored.
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("AttachmentPointAlt").objectReferenceValue = null;
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, mapFolder);
        }

        private static void BuildGaloshes()
        {
            const string name = "ShoeGaloshes";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(JackbootsPath, GaloshesPath, name);
            Cloth jackboots = DB.LoadAssetAtPath<GameObject>(JackbootsPath).GetComponent<Cloth>();
            GameObject root = PrefabUtility.LoadPrefabContents(GaloshesPath);
            try
            {
                root.name = name;
                SerializedProperty from = new SerializedObject(jackboots).FindProperty("_clothMeshes._list");
                SerializedObject cloth = new(root.GetComponent<Cloth>());
                SerializedProperty to = cloth.FindProperty("_clothMeshes._list");
                Mesh seen = null;
                for (int i = 0; i < from.arraySize; i++)
                {
                    Mesh boot = (Mesh)from.GetArrayElementAtIndex(i).FindPropertyRelative("_value").objectReferenceValue;
                    string side = (ClothType)from.GetArrayElementAtIndex(i).FindPropertyRelative("_key").intValue == ClothType.ShoeLeft ? "Left" : "Right";
                    Mesh rubber = InRubber(boot, name + side);
                    to.GetArrayElementAtIndex(i).FindPropertyRelative("_value").objectReferenceValue = rubber;
                    seen = boot == jackboots.GetComponent<MeshFilter>().sharedMesh ? rubber : seen;
                }

                cloth.ApplyModifiedPropertiesWithoutUndo();
                root.GetComponent<MeshFilter>().sharedMesh = seen;
                root.GetComponent<MeshCollider>().sharedMesh = seen;

                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_asset").objectReferenceValue = reference;
                item.FindProperty("_name").stringValue = "Galoshes";
                item.ApplyModifiedPropertiesWithoutUndo();
                Ensure<Galoshes>(root);
                ImportedItemPrefab.WireExamine(root, "items.clothing.galoshes", ExamineFolder + "Clothing/" + name + ".asset", "Galoshes",
                    "A pair of yellow rubber boots. They don't slip on wet floors.");
                PrefabUtility.SaveAsPrefabAsset(root, GaloshesPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, GaloshesPath, name, MapFolder + "Clothing");
        }

        /// <summary>
        /// A copy of a boot's mesh, skinning and all, in the palette's yellow. Made once: writing over a mesh asset that is
        /// loaded leaves everything that shows it with a dead one until the Editor restarts. Delete the asset to remake it.
        /// </summary>
        private static Mesh InRubber(Mesh boot, string name)
        {
            string path = GaloshesArt + name.Substring("ShoeGaloshes".Length) + ".asset";
            Mesh made = DB.LoadAssetAtPath<Mesh>(path);
            if (made != null)
            {
                return made;
            }

            Mesh rubber = Object.Instantiate(boot);
            rubber.name = name;
            float[] tops = TopOfPiece(boot);
            rubber.uv = tops.Select(top => top < SoleTop ? Sole : Rubber).ToArray();
            return SyndicateHardsuitSetup.SaveMesh(rubber, path);
        }

        /// <summary>Per vertex, the highest point of the piece of the mesh it belongs to: a piece is one colour throughout.</summary>
        private static float[] TopOfPiece(Mesh mesh)
        {
            float[] tops = mesh.vertices.Select(vertex => vertex.y).ToArray();
            int[] triangles = mesh.triangles;
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    float top = Mathf.Max(tops[triangles[i]], tops[triangles[i + 1]], tops[triangles[i + 2]]);
                    for (int corner = i; corner < i + 3; corner++)
                    {
                        changed |= tops[triangles[corner]] < top;
                        tops[triangles[corner]] = top;
                    }
                }
            }

            return tops;
        }

        private static void WireSink()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SinkPath);
            try
            {
                if (root.TryGetComponent(out Sink _))
                {
                    return;
                }

                root.AddComponent<Sink>();
                PrefabUtility.SaveAsPrefabAsset(root, SinkPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>The mesh goes on a child at the root's origin, free to leave the hand's hold; the root keeps the collider.</summary>
        private static void MoveVisualToChild(GameObject root, Mesh mesh, Material[] materials)
        {
            if (root.TryGetComponent(out MeshRenderer renderer)) Object.DestroyImmediate(renderer, true);
            if (root.TryGetComponent(out MeshFilter filter)) Object.DestroyImmediate(filter, true);
            Transform visual = ImportedItemPrefab.EnsureMeshChild(root, VisualName, mesh, materials, Vector3.zero);
            visual.gameObject.layer = root.layer;
            visual.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void SetContainer(GameObject root, float millilitres, bool poursByHand)
        {
            SerializedObject data = new(root.GetComponent<SubstanceContainer>());
            data.FindProperty("_defaultVolumeMl").floatValue = millilitres;
            data.FindProperty("_poursByHand").boolValue = poursByHand;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetHold(GameObject root, HoldStyle style)
        {
            SerializedObject data = new(Ensure<ItemHoldStyle>(root));
            data.FindProperty("_style").intValue = (int)style;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>A flat disc a metre in radius, facing up.</summary>
        private static Mesh SurfaceMesh()
        {
            const string path = SurfaceArt + ".asset";
            const int sides = 24;
            Mesh mesh = DB.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
            {
                return mesh;
            }

            List<Vector3> vertices = new() { Vector3.zero };
            List<int> triangles = new();
            for (int i = 0; i < sides; i++)
            {
                float angle = i * 2f * Mathf.PI / sides;
                vertices.Add(new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)));
                triangles.AddRange(new[] { 0, i + 1, ((i + 1) % sides) + 1 });
            }

            mesh = new Mesh { name = "LiquidSurface" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(Enumerable.Repeat(Vector3.up, vertices.Count).ToList());
            mesh.SetUVs(0, Enumerable.Repeat(Vector2.zero, vertices.Count).ToList());
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            DB.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>The station's plain material, coloured per container (<see cref="LiquidSurface"/>).</summary>
        private static Material SurfaceMaterial()
        {
            const string path = SurfaceArt + ".mat";
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("SS3D/Station"));
                DB.CreateAsset(material, path);
            }

            return material;
        }

        private static float WeightOf(string prefabPath) =>
            ItemSizeWeightTable.WeightOf(prefabPath.Substring(ItemSizeWeightTable.ItemsRoot.Length).Replace(".prefab", string.Empty));

        private static T Ensure<T>(GameObject root) where T : Component =>
            root.TryGetComponent(out T component) ? component : root.AddComponent<T>();

        private static void Remove<T>(GameObject root) where T : Component
        {
            if (root.TryGetComponent(out T component))
            {
                Object.DestroyImmediate(component, true);
            }
        }
    }
}
#endif
