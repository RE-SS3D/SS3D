#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable import of the banana and its peel from SS3D-Art's BananaOld, exported by Tools/export_item_meshes.py as
    /// <c>Banana.fbx</c> and <c>BananaPeel.fbx</c>. Both copy the donk pocket, the plain food item. The banana is
    /// food (its <c>EdibleItemExtension</c>, set on the prefab, leaves the peel); the peel draws its mesh on a <c>Visual</c> child so <see cref="SquishVisual"/> can squash it
    /// without touching the networked root, and carries <see cref="Slippery"/> (cleaning.md §3). A rebuild keeps the poses
    /// set in the Item Pose Editor. Runs from <see cref="InventoryContentPrefabRecipes"/>, before the size/weight recipe.
    /// </summary>
    public static class BananaPrefabSetup
    {
        public const string BananaPath = "Assets/Content/WorldObjects/Items/Consumable/Food/General/Fruit/Banana.prefab";
        public const string PeelPath = "Assets/Content/WorldObjects/Items/Consumable/Food/General/Fruit/BananaPeel.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Consumable/Food/General/Snacks/DonkPocket.prefab";
        private const string Art = "Assets/Art/Models/Items/Consumable/Food/General/Fruit/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/Consumable/Food/General/Fruit/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Consumables/Food/General/Fruit";
        private const string SquishSoundPath = "Assets/Art/Sound/World/Fluids/Splat.ogg";
        private const string SlipSoundPath = "Assets/Art/Sound/Entities/Humanoid/Footsteps/Slip.ogg";
        private const string VisualName = "Visual";

        public static int SetupAll()
        {
            ImportedItemPrefab.RegisterSound(SquishSoundPath);
            ImportedItemPrefab.RegisterSound(SlipSoundPath);
            // Lies on its side, curve flat on the floor: the model stands on its stem end.
            Build("Banana", BananaPath, 0.2f, new Vector3(0f, 0f, 90f), "items.food.banana",
                "A banana. Rich in potassium, and in comedic potential.", false);
            Build("BananaPeel", PeelPath, 0.1f, Vector3.zero, "items.food.banana_peel",
                "A banana peel. Watch your step.", true);
            DB.SaveAssets();
            return 2;
        }

        private static void Build(string name, string path, float weight, Vector3 firstRest, string examineKey,
            string description, bool slippery)
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + name + ".fbx", name, Art + name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            Material[] materials = ImportedItemPrefab.PaletteMaterials(sourceMaterials);
            bool existed = DB.LoadAssetAtPath<GameObject>(path) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                Item item = root.GetComponent<Item>();
                SerializedObject saved = new(item);
                Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : firstRest;
                bool upright = existed && saved.FindProperty("_restsUpright").boolValue;
                Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                    ? saved.FindProperty("_iconRotation").vector3Value
                    : null;

                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, "Attachment", VisualName);
                if (slippery)
                {
                    MoveVisualToChild(root, mesh, materials);
                }

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (!existed)
                {
                    grip.localPosition = Vector3.zero;
                    grip.localRotation = Quaternion.identity;
                }

                ImportedItemPrefab.SetItem(root, reference, name, weight, grip, rest, upright, icon);
                if (slippery)
                {
                    WireSlippery(root);
                }

                ImportedItemPrefab.WireExamine(root, examineKey, ExamineFolder + name + ".asset", Title(name), description);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, path, name, MapFolder);
        }

        /// <summary>The mesh goes on a child at the root's origin; the root keeps the collider fitted to it.</summary>
        private static void MoveVisualToChild(GameObject root, Mesh mesh, Material[] materials)
        {
            if (root.TryGetComponent(out MeshRenderer renderer)) Object.DestroyImmediate(renderer, true);
            if (root.TryGetComponent(out MeshFilter filter)) Object.DestroyImmediate(filter, true);
            Transform visual = ImportedItemPrefab.EnsureMeshChild(root, VisualName, mesh, materials, Vector3.zero);
            visual.localScale = Vector3.one;
            visual.gameObject.layer = root.layer;
            visual.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void WireSlippery(GameObject root)
        {
            if (!root.TryGetComponent(out SquishVisual squish)) squish = root.AddComponent<SquishVisual>();
            SerializedObject squishData = new(squish);
            squishData.FindProperty("_visual").objectReferenceValue = root.transform.Find(VisualName);
            squishData.ApplyModifiedPropertiesWithoutUndo();

            if (!root.TryGetComponent(out Slippery slippery)) slippery = root.AddComponent<Slippery>();
            SerializedObject slipperyData = new(slippery);
            slipperyData.FindProperty("_squish").objectReferenceValue = squish;
            slipperyData.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string Title(string name) => name == "BananaPeel" ? "Banana Peel" : "Banana";
    }
}
#endif
