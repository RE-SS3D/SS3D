#if UNITY_EDITOR
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances.Editor;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable build of the lab and bar vessels (liquid-transfer plan, <c>vessels</c>): beaker, large beaker, drinking glass
    /// and cocktail shaker, from SS3D-Art through Tools/export_item_meshes.py. Each starts as a copy of the mug, the open container
    /// there already was, and gets its mesh, name, examine text, hold and registration here. How it pours (capacity, steps, drink,
    /// the liquid's surface) is <c>SubstancesContentPrefabSetup</c>'s, which runs after this. A rebuild keeps the poses and grips
    /// set in the Item Pose Editor. Runs from <see cref="InventoryContentPrefabRecipes"/>, before the size/weight recipe.
    /// </summary>
    public static class VesselPrefabSetup
    {
        public const string BeakerPath = Folder + "Beaker.prefab";
        public const string LargeBeakerPath = Folder + "BeakerLarge.prefab";
        public const string DrinkingGlassPath = Folder + "DrinkingGlass.prefab";
        public const string ShakerPath = Folder + "CocktailShaker.prefab";

        private const string Folder = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/";
        private const string Template = Folder + "Mug.prefab";
        private const string Art = "Assets/Art/Models/Items/Functional/Storage/Substances/";
        private const string GlassMaterial = "Assets/Content/WorldObjects/World/Materials/PaletteGlass.mat";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/Storage/Substances/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Storage/Substances";
        private const string GripName = "Attachment";

        private const string Beaker = "Beaker";
        private const string LargeBeaker = "BeakerLarge";
        private const string DrinkingGlass = "DrinkingGlass";
        private const string Shaker = "CocktailShaker";

        // The mug's grip, turned the same way: a hand round the side of an upright vessel.
        private static readonly Quaternion GripRotation = new(-0.5285597f, 0.39819458f, 0.5988024f, 0.4511113f);

        private static readonly (string Name, string Path, string Key, string Title, string Description)[] Vessels =
        {
            (Beaker, BeakerPath, "items.storage.beaker", "Beaker", "A glass beaker, marked up to 50 mL."),
            (LargeBeaker, LargeBeakerPath, "items.storage.beaker_large", "Large beaker", "A large glass beaker, marked up to 100 mL."),
            (DrinkingGlass, DrinkingGlassPath, "items.storage.drinking_glass", "Drinking glass", "A plain drinking glass."),
            (Shaker, ShakerPath, "items.storage.cocktail_shaker", "Cocktail shaker", "A steel shaker for mixing drinks."),
        };

        public static int SetupAll()
        {
            foreach ((string name, string path, string key, string title, string description) in Vessels)
            {
                Build(name, path, key, title, description);
            }

            DB.SaveAssets();
            return Vessels.Length;
        }

        private static void Build(string name, string path, string key, string title, string description)
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + name + ".fbx", name, Art + name + "Mesh.asset", true, out _, out Material[] source);
            Material[] materials = WithGlass(source);
            bool existed = DB.LoadAssetAtPath<GameObject>(path) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                SerializedObject saved = new(root.GetComponent<Item>());
                Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : Vector3.zero;
                Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                    ? saved.FindProperty("_iconRotation").vector3Value
                    : null;

                // The mug's surface goes too: SubstancesContentPrefabSetup fits a new one to this mesh.
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, GripName);
                Transform grip = ImportedItemPrefab.EnsureChild(root, GripName);
                if (!existed)
                {
                    grip.SetLocalPositionAndRotation(Vector3.zero, GripRotation);
                }

                SerializedObject hold = new(root.TryGetComponent(out ItemHoldStyle style) ? style : root.AddComponent<ItemHoldStyle>());
                hold.FindProperty("_style").intValue = (int)HoldStyle.Soda;
                hold.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, key, ExamineFolder + name + ".asset", title, description);
                ImportedItemPrefab.SetItem(root, reference, title, WeightOf(path), grip, rest, true, icon);
                // The left hand takes the same grip mirrored; the size is the table's, as the size/weight recipe would set it.
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("AttachmentPointAlt").objectReferenceValue = null;
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(ItemPath(path));
                item.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>The palette materials, with the source's glass slot drawn in the station's palette glass.</summary>
        private static Material[] WithGlass(Material[] source)
        {
            Material glass = DB.LoadAssetAtPath<Material>(GlassMaterial);
            Material[] palette = ImportedItemPrefab.PaletteMaterials(source);
            return source.Select((material, i) => material != null && material.name.Contains("Glass") ? glass : palette[i]).ToArray();
        }

        private static float WeightOf(string prefabPath) => ItemSizeWeightTable.WeightOf(ItemPath(prefabPath));

        private static string ItemPath(string prefabPath) =>
            prefabPath.Substring(ItemSizeWeightTable.ItemsRoot.Length).Replace(".prefab", string.Empty);

        /// <summary>
        /// BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.VesselPrefabSetup.RunBatch</c>. Builds the vessels
        /// and sets how they pour, without the rest of the inventory recipes, whose re-saves churn unrelated prefabs.
        /// </summary>
        public static void RunBatch()
        {
            int built = SetupAll();
            int poured = SubstancesContentPrefabSetup.SetupAll();
            DB.SaveAssets();
            Debug.Log($"[VesselPrefabSetup] built {built} vessel(s); substances recipe updated {poured} prefab(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }
    }
}
#endif
