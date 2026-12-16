#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
    /// the destination tagger that labels them. None has art yet, so each is a simple stand-in mesh. Idempotent. No MenuItem:
    /// call <see cref="SetupAll"/>, or <c>-executeMethod
    /// SS3D.Systems.Inventory.Containers.Editor.DisposalParcelPrefabSetup.SetupAll</c>.
    /// </summary>
    public static class DisposalParcelPrefabSetup
    {
        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/";
        private const string SizeTableFolder = "Functional/Tools/Logistics/";
        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Logistics";
        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Logistics/";
        private const string ContainerChild = "Container";
        private const string GripChild = "Attachment";
        private const int Sheets = 25;

        // By name: the window lives in the UI assembly, which references this one.
        private const string WindowType = "SS3D.UI.MachineInterface.DestinationTaggerInterfaceController, SS3D.UI.MachineInterface";

        private static readonly Color Paper = new(0.55f, 0.36f, 0.18f);

        public static void SetupAll()
        {
            ObjectAssetReference small = BuildParcel("ParcelSmall", 0.18f);
            ObjectAssetReference normal = BuildParcel("Parcel", 0.28f);
            ObjectAssetReference bulky = BuildParcel("ParcelBulky", 0.42f);
            ObjectAssetReference huge = BuildParcel("ParcelHuge", 0.6f);

            // By size class: tiny and small things make the same parcel.
            BuildWrapper(new[] { small, small, normal, bulky, huge });
            BuildTagger();
            DB.SaveAssets();
        }

        private static ObjectAssetReference BuildParcel(string name, float edge)
        {
            Mesh mesh = SaveMesh(name, Boxes((new Vector3(0f, edge * 0.35f, 0f), new Vector3(edge, edge * 0.7f, edge * 0.8f))));
            return Build(name, "Parcel", "items.tools.parcel", "A wrapped parcel.", mesh, Paper, keepContainer: true,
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

                    SerializedObject parcel = new(GetOrAdd<Parcel>(root));
                    parcel.FindProperty("_contents").objectReferenceValue = contents;
                    parcel.ApplyModifiedPropertiesWithoutUndo();
                });
        }

        private static void BuildWrapper(IReadOnlyList<ObjectAssetReference> parcels)
        {
            Mesh mesh = SaveMesh("PackageWrapper", Roll(0.05f, 0.3f));
            Build("PackageWrapper", "Package Wrapper", "items.tools.package_wrapper",
                "A roll of brown paper for wrapping things to send through the disposal pipes.", mesh, Paper,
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
            // A body with a grip under the back of it.
            Mesh mesh = SaveMesh("DestinationTagger", Boxes(
                (new Vector3(0f, 0.1f, 0f), new Vector3(0.07f, 0.06f, 0.2f)),
                (new Vector3(0f, 0.035f, -0.05f), new Vector3(0.05f, 0.07f, 0.06f))));
            Build("DestinationTagger", "Destination Tagger", "items.tools.destination_tagger",
                "Sets where a wrapped parcel is bound.", mesh, new Color(0.85f, 0.55f, 0.08f), keepContainer: false,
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
            Color color, bool keepContainer, Action<GameObject, ObjectAssetReference> configure)
        {
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            Material material = SaveMaterial(name, color);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, new[] { material },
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

        private static Material SaveMaterial(string name, Color color)
        {
            ImportedItemPrefab.EnsureFolder(Art);
            string path = Art + "/" + name + ".mat";
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                DB.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.2f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh SaveMesh(string name, Mesh mesh)
        {
            ImportedItemPrefab.EnsureFolder(Art);
            mesh.name = name;
            string path = Art + "/" + name + "Mesh.asset";
            Mesh existing = DB.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                DB.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            return existing;
        }

        /// <summary>Flat-shaded boxes in one mesh, each given by its centre and size.</summary>
        private static Mesh Boxes(params (Vector3 centre, Vector3 size)[] boxes)
        {
            List<Vector3> vertices = new();
            List<int> triangles = new();
            foreach ((Vector3 centre, Vector3 size) in boxes)
            {
                Vector3 half = size * 0.5f;
                foreach (Vector3 normal in new[]
                {
                    Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back,
                })
                {
                    Vector3 across = Mathf.Abs(normal.y) > 0f ? Vector3.right : Vector3.up;
                    Vector3 along = Vector3.Cross(normal, across);
                    Vector3 Corner(float a, float b) =>
                        centre + Vector3.Scale(normal + (across * a) + (along * b), half);
                    Quad(vertices, triangles, Corner(-1f, -1f), Corner(1f, -1f), Corner(1f, 1f), Corner(-1f, 1f), normal);
                }
            }

            return Finish(vertices, triangles);
        }

        /// <summary>A roll lying on its side, along x.</summary>
        private static Mesh Roll(float radius, float length)
        {
            const int Sides = 10;
            List<Vector3> vertices = new();
            List<int> triangles = new();
            Vector3 Rim(float x, int side)
            {
                float angle = side * Mathf.PI * 2f / Sides;
                return new Vector3(x, radius + (Mathf.Sin(angle) * radius), Mathf.Cos(angle) * radius);
            }

            float end = length * 0.5f;
            for (int side = 0; side < Sides; side++)
            {
                Vector3 outward = ((Rim(0f, side) + Rim(0f, side + 1)) * 0.5f) - new Vector3(0f, radius, 0f);
                Quad(vertices, triangles, Rim(-end, side), Rim(end, side), Rim(end, side + 1), Rim(-end, side + 1), outward);
                Vector3 left = new(-end, radius, 0f);
                Vector3 right = new(end, radius, 0f);
                Quad(vertices, triangles, left, Rim(-end, side), Rim(-end, side + 1), left, Vector3.left);
                Quad(vertices, triangles, right, Rim(end, side), Rim(end, side + 1), right, Vector3.right);
            }

            return Finish(vertices, triangles);
        }

        /// <summary>A face wound to look along <paramref name="outward"/>.</summary>
        private static void Quad(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Vector3 outward)
        {
            int first = vertices.Count;
            vertices.AddRange(new[] { a, b, c, d });
            bool facing = Vector3.Dot(Vector3.Cross(b - a, c - a), outward) >= 0f;
            triangles.AddRange(facing
                ? new[] { first, first + 1, first + 2, first, first + 2, first + 3 }
                : new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
        }

        private static Mesh Finish(List<Vector3> vertices, List<int> triangles)
        {
            Mesh mesh = new();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, new Vector2[vertices.Count]);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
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
