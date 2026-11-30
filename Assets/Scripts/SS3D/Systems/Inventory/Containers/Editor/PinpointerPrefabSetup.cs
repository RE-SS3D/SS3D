#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Gamemodes;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable import of the disk pinpointer (MVP1 M14, plan <c>disk-pinpointer.plan.md</c> todo <c>item-import</c>)
    /// from the SS3D-Art Locator, exported by Tools/export_item_meshes.py as <c>Pinpointer.fbx</c>. It copies the health
    /// scanner, the closest handheld device, drops the scanner's vitals screen and adds <see cref="Pinpointer"/>.
    /// Runs from <see cref="InventoryContentPrefabRecipes"/>, before the size/weight recipe that sets its tier.
    /// </summary>
    public static class PinpointerPrefabSetup
    {
        public const string Name = "Pinpointer";
        public const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/Pinpointer.prefab";

        private const string Template = MedicalItemPrefabSetup.HealthScannerPath;
        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Generic/";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Generic/Pinpointer.asset";

        /// <summary>SS14's <c>pinpointer.ftl</c> examine line, without the live band (Decision 10).</summary>
        public const string Description =
            "A handheld tracking device. Hold it to see which way the target is and how close. "
            + "It is tracking: the nuclear authentication disk.";

        public static int SetupAll()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + Name + ".fbx", "Locator", Art + Name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, PrefabPath, Name);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(Template).GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = Vector3.zero;
                grip.localRotation = gripRotation;
                // Lies on its back, screen up, like the health scanner it is copied from.
                ImportedItemPrefab.SetItem(root, reference, Name, 0.3f, grip, new Vector3(270f, 0f, 0f), false, null);
                // A pinpointer copied from a wired scanner must not scan.
                if (root.TryGetComponent(out HealthScannerInterfaceController scanner))
                    Object.DestroyImmediate(scanner, true);
                if (!root.TryGetComponent(out Pinpointer _))
                    root.AddComponent<Pinpointer>();
                ImportedItemPrefab.RebuildNetworkBehaviours(root);
                ImportedItemPrefab.WireExamine(root, "items.tools.pinpointer", ExaminePath, Name, Description);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, PrefabPath, Name, "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools");
            DB.SaveAssets();
            return 1;
        }
    }
}
#endif
