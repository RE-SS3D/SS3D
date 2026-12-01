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
            "A handheld tracking device. Turn it on and hold it to see which way the target is and how close. "
            + "It is tracking: the nuclear authentication disk.";

        public static int SetupAll()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + Name + ".fbx", "Locator", Art + Name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            // A rebuild keeps the poses set in the Item Pose Editor (held grips, a split left-hand grip, rest and icon);
            // only the first build takes them from the template.
            bool existed = DB.LoadAssetAtPath<GameObject>(PrefabPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, PrefabPath, Name);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(Template).GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                Item item = root.GetComponent<Item>();
                Transform altGrip = existed && item.AttachmentPointAlt != null && item.AttachmentPointAlt != item.AttachmentPoint
                    ? item.AttachmentPointAlt
                    : null;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials),
                    altGrip != null ? new[] { "Attachment", altGrip.name } : new[] { "Attachment" });
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (!existed)
                {
                    grip.localPosition = Vector3.zero;
                    grip.localRotation = gripRotation;
                    // Lies on its back, screen up, like the health scanner it is copied from.
                    ImportedItemPrefab.SetItem(root, reference, Name, 0.3f, grip, new Vector3(270f, 0f, 0f), false, null);
                }
                else
                {
                    SerializedObject saved = new(item);
                    Vector3 rest = saved.FindProperty("_restRotation").vector3Value;
                    bool upright = saved.FindProperty("_restsUpright").boolValue;
                    Vector3? icon = saved.FindProperty("_overrideIconRotation").boolValue
                        ? saved.FindProperty("_iconRotation").vector3Value
                        : null;
                    ImportedItemPrefab.SetItem(root, reference, Name, 0.3f, grip, rest, upright, icon);
                    if (altGrip != null)
                    {
                        SerializedObject split = new(item);
                        split.FindProperty("AttachmentPointAlt").objectReferenceValue = altGrip;
                        split.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                // A pinpointer copied from a wired scanner must not scan.
                if (root.TryGetComponent(out HealthScannerInterfaceController scanner))
                    Object.DestroyImmediate(scanner, true);
                if (!root.TryGetComponent(out Pinpointer _))
                    root.AddComponent<Pinpointer>();
                StorageContainerPrefabSetup.RebuildNetworkBehaviours(root.GetComponent<FishNet.Object.NetworkObject>());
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
