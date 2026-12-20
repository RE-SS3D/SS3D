#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Audio;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Construction;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for one pipe item per wrenchable pipe (pipe-wrenching plan, <see cref="PipeItems.Kinds"/>): a copy of the
    /// floor tile item drawing its pipe's own straight piece, in its colour, with a <see cref="PipeFitting"/> naming the pipe
    /// it fits back as. Registers each (Items database, Addressables, map editor, examine) and regenerates the map editor
    /// catalog. Idempotent. New items need their <c>Items.cs</c> constants added by hand (data-codegen pitfall).
    /// </summary>
    public static class PipeItemRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Items/Functional/Parts/Pipes/";
        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Generic/FloorTile.prefab";
        private const string PipeFolder = "Assets/Content/WorldObjects/Structures/Pipes/Atmospherics/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Parts/Pipes/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Parts/Pipes/";
        private const string VisualName = "PipeVisual";
        private const string GripName = "Attachment";

        /// <summary>A pipe comes out a metre long; this many stack, as /tg/'s RPD lays them one at a time.</summary>
        private const int MaxStack = 10;

        public static int SetupAll()
        {
            foreach ((string pipe, string item, string display) in PipeItems.Kinds)
                Build(pipe, item, display);

            DB.SaveAssets();
            MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            if (catalog != null)
            {
                catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
                EditorUtility.SetDirty(catalog);
                DB.SaveAssets();
            }

            return PipeItems.Kinds.Length;
        }

        /// <summary>The pipe prefab a tile name is drawn by, painted ones included.</summary>
        public static GameObject PipePrefab(string pipe)
        {
            GameObject plain = DB.LoadAssetAtPath<GameObject>(PipeFolder + pipe + ".prefab");
            return plain != null ? plain : DB.LoadAssetAtPath<GameObject>(PipeFolder + "SurfacePaint/" + pipe + ".prefab");
        }

        private static void Build(string pipe, string name, string display)
        {
            GameObject source = PipePrefab(pipe);
            MeshFilter sourceFilter = source != null ? source.GetComponent<MeshFilter>() : null;
            if (sourceFilter == null || sourceFilter.sharedMesh == null)
            {
                Debug.LogError($"[PipeItemRecipe] No pipe prefab with a mesh for {pipe}");
                return;
            }

            Mesh mesh = sourceFilter.sharedMesh;
            Material[] materials = source.GetComponent<MeshRenderer>().sharedMaterials;
            string path = Folder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                foreach (ConstructionMaterial material in root.GetComponents<ConstructionMaterial>())
                    Object.DestroyImmediate(material);

                // The straight piece sits off the tile's centre on its line; the item draws it centred on itself.
                if (root.TryGetComponent(out MeshRenderer rootRenderer))
                    Object.DestroyImmediate(rootRenderer);
                if (root.TryGetComponent(out MeshFilter rootFilter))
                    Object.DestroyImmediate(rootFilter);

                ImportedItemPrefab.EnsureMeshChild(root, VisualName, mesh, materials, -mesh.bounds.center);
                BoxCollider box = root.GetComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = mesh.bounds.size;

                if (!root.TryGetComponent(out PipeFitting fitting))
                    fitting = root.AddComponent<PipeFitting>();
                SerializedObject fit = new(fitting);
                fit.FindProperty("_pipe").stringValue = pipe;
                fit.ApplyModifiedPropertiesWithoutUndo();

                if (root.TryGetComponent(out NoisyCollision noisy))
                {
                    SerializedObject noise = new(noisy);
                    noise.FindProperty("_material").enumValueIndex = (int)ItemCollisionMaterial.Metal;
                    noise.ApplyModifiedPropertiesWithoutUndo();
                }

                string key = "item.pipe_" + name.Substring("PipeItem".Length).ToLowerInvariant();
                ImportedItemPrefab.WireExamine(root, key, ExamineFolder + name + ".asset", display,
                    "A length of " + display.ToLowerInvariant() + ". Lay it on bare plating and wrench it down to join a line.");

                Transform grip = ImportedItemPrefab.EnsureChild(root, GripName);
                grip.localPosition = Vector3.zero;
                string itemPath = path.Substring(ItemSizeWeightTable.ItemsRoot.Length).Replace(".prefab", string.Empty);
                ImportedItemPrefab.SetItem(root, reference, display, ItemSizeWeightTable.WeightOf(itemPath), grip, Vector3.zero, false, null);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(itemPath);
                item.FindProperty("_maxStackSize").intValue = MaxStack;
                item.FindProperty("_initialStackCount").intValue = 1;
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>Every built item prefab, for tests.</summary>
        public static GameObject[] Items() =>
            PipeItems.Kinds.Select(kind => DB.LoadAssetAtPath<GameObject>(Folder + kind.Item + ".prefab")).ToArray();
    }
}
#endif
