#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Roles;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The doctor's own belt, as /tg/ has a medical belt apart from the utility belt (<c>belt/medical</c>): a copy of the
    /// toolbelt with its own identity, name and kind filter (<see cref="StorageContainerPrefabSetup"/> sets the grid and
    /// the <c>MedicalBelt</c> filter, which takes only <c>Medical</c> items). It wears the toolbelt's model until a
    /// medical belt is modelled. Runs from <see cref="InventoryContentPrefabRecipes"/>, before the storage hook-up.
    /// </summary>
    public static class MedicalBeltPrefabSetup
    {
        public const string BeltPath = "Assets/Content/WorldObjects/Items/Clothing/MedicalBelt.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Clothing/Toolbelt.prefab";
        private const string ExamineData = "Assets/Content/Data/Examine/String/Items/Clothing/MedicalBelt.asset";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/Clothing";
        private const string DoctorLoadout = "Assets/Content/Data/Roles/Loadouts/DoctorLoadout.asset";
        private const string Name = "MedicalBelt";

        public static int SetupAll()
        {
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, BeltPath, Name);
            GameObject root = PrefabUtility.LoadPrefabContents(BeltPath);
            try
            {
                root.name = Name;
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_asset").objectReferenceValue = reference;
                item.FindProperty("_name").stringValue = "Medical Belt";
                item.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, "items.clothing.medical_belt", ExamineData, "Medical Belt",
                    "A belt for a health scanner and medical patches.");
                PrefabUtility.SaveAsPrefabAsset(root, BeltPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, BeltPath, Name, MapFolder);

            // The doctor wears it; the belt's contents (scanner and patches) stay as the loadout lists them.
            RoleLoadout doctor = DB.LoadAssetAtPath<RoleLoadout>(DoctorLoadout);
            doctor.EquipmentAssets[ContainerType.Belt] = reference;
            EditorUtility.SetDirty(doctor);
            DB.SaveAssets();
            return 1;
        }
    }
}
#endif
