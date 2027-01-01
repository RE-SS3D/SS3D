#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Health.Interactions;
using SS3D.Systems.Inventory.Items;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Repeatable import of the crew's survival kit: the epinephrine medipen (SS3D-Art AutoinjectorPen) and the survival
    /// box (SS3D-Art CardboardBoxes), both exported by Tools/export_item_meshes.py. The medipen's dose and use
    /// (<see cref="Medipen"/>) are set on the prefab, which a rerun keeps. The box copies the medkit without its lid or its medicine behaviour and comes packed with a
    /// gas mask, an emergency oxygen tank and a medipen, as /tg/'s <c>box/survival</c> does. Runs from
    /// <see cref="InventoryContentPrefabRecipes"/>, after the gas tank recipe and before the size/weight recipe.
    /// </summary>
    public static class SurvivalGearPrefabSetup
    {
        public const string MedipenPath =
            "Assets/Content/WorldObjects/Items/Consumable/Chemical/Medications/EpinephrineMedipen.prefab";

        public const string BoxPath = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";

        private const string MedipenTemplate = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/MatterBin.prefab";
        private const string BoxTemplate = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/Medkits/Medkit.prefab";
        private const string MedipenArt = "Assets/Art/Models/Items/Consumable/Chemical/Medications/";
        private const string BoxArt = "Assets/Art/Models/Items/Functional/Storage/Objects/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Items/";
        private const string MapFolder = "Assets/Content/Data/TileMap/Resources/Items/";
        private const string References = "Assets/Content/Data/ObjectAssetReferences/";
        private const string ContainerChild = "Container";

        private static readonly string[] BoxContents = { "FacewearGasMask", "EmergencyOxygenTank", "EpinephrineMedipen" };

        public static int SetupAll()
        {
            BuildMedipen();
            BuildBox();
            DB.SaveAssets();
            return 2;
        }

        private static void BuildMedipen()
        {
            const string name = "EpinephrineMedipen";
            Mesh mesh = ImportedItemPrefab.BakeMesh(MedipenArt + name + ".fbx", name, MedipenArt + name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            // Exported about the loaded one's middle, so it isn't centred again.
            Mesh spent = ImportedItemPrefab.BakeMesh(MedipenArt + name + "Spent.fbx", name + "Spent", MedipenArt + name + "SpentMesh.asset", false,
                out _, out _);
            bool existed = DB.LoadAssetAtPath<GameObject>(MedipenPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(MedipenTemplate, MedipenPath, name);
            GameObject root = PrefabUtility.LoadPrefabContents(MedipenPath);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (!existed)
                {
                    // The needle's end is the back of the model; in the hand it is in front.
                    grip.localPosition = Vector3.zero;
                    grip.localRotation = Quaternion.Euler(0f, 180f, 0f);
                }

                if (root.TryGetComponent(out Medipen pen))
                {
                    SerializedObject use = new(pen);
                    use.FindProperty("_spent").objectReferenceValue = spent;
                    use.ApplyModifiedPropertiesWithoutUndo();
                }

                SetItem(root, existed, reference, "Epinephrine Medipen",
                    ItemSizeWeightTable.WeightOf("Consumable/Chemical/Medications/" + name), grip, false);
                ImportedItemPrefab.WireExamine(root, "items.medical.epinephrine_medipen",
                    ExamineFolder + "Consumable/Chemical/Medications/" + name + ".asset", "Epinephrine Medipen",
                    "An epinephrine autoinjector from a survival box.");
                PrefabUtility.SaveAsPrefabAsset(root, MedipenPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, MedipenPath, name, MapFolder + "Consumables/Chemical");
        }

        private static void BuildBox()
        {
            const string name = "SurvivalBox";
            Mesh mesh = ImportedItemPrefab.BakeMesh(BoxArt + name + ".fbx", name, BoxArt + name + "Mesh.asset", true,
                out _, out Material[] sourceMaterials);
            bool existed = DB.LoadAssetAtPath<GameObject>(BoxPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(BoxTemplate, BoxPath, name);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(BoxTemplate).GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(BoxPath);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials),
                    "Attachment", ContainerChild);
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                if (!existed)
                {
                    // Held by its top face, hanging at the side like the medkit it is copied from.
                    grip.localPosition = new Vector3(0f, mesh.bounds.max.y, 0f);
                    grip.localRotation = gripRotation;
                }

                // Cardboard doesn't treat anyone, and has no lid to open.
                if (root.TryGetComponent(out TransfusionItemExtension transfusion))
                    Object.DestroyImmediate(transfusion, true);
                if (root.TryGetComponent(out AntitoxinItemExtension antitoxin))
                    Object.DestroyImmediate(antitoxin, true);
                root.GetComponent<Animator>().runtimeAnimatorController = null;

                // The one kind of storage package wrapper takes.
                if (!root.TryGetComponent(out SS3D.Systems.Furniture.Disposal.WrappableBox _))
                    root.AddComponent<SS3D.Systems.Furniture.Disposal.WrappableBox>();

                AttachedContainer container = root.transform.Find(ContainerChild).GetComponent<AttachedContainer>();
                SerializedObject settings = new(container);
                settings.FindProperty("_isOpenable").boolValue = false;
                settings.FindProperty("_onlyStoreWhenOpen").boolValue = false;
                // The box packs itself when spawned, so a saved station mustn't pack it again.
                settings.FindProperty("_saveContents").boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out ContainerStartingContents starting))
                    starting = root.AddComponent<ContainerStartingContents>();
                SerializedObject packed = new(starting);
                packed.FindProperty("_container").objectReferenceValue = container;
                SerializedProperty items = packed.FindProperty("_items");
                items.arraySize = BoxContents.Length;
                for (int i = 0; i < BoxContents.Length; i++)
                    items.GetArrayElementAtIndex(i).objectReferenceValue = Reference(BoxContents[i]);
                packed.ApplyModifiedPropertiesWithoutUndo();

                SetItem(root, existed, reference, "Survival Box",
                    ItemSizeWeightTable.WeightOf("Functional/Storage/Objects/" + name), grip, true);
                ImportedItemPrefab.WireExamine(root, "items.storage.survival_box",
                    ExamineFolder + "Functional/Storage/Objects/" + name + ".asset", "Survival Box",
                    "A plain cardboard box holding the emergency kit every crew member is issued.");
                PrefabUtility.SaveAsPrefabAsset(root, BoxPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, BoxPath, name, MapFolder + "Functional/Storage");
        }

        /// <summary>A rebuild keeps the rest and icon poses set in the animation viewer.</summary>
        private static void SetItem(GameObject root, bool existed, ObjectAssetReference reference, string displayName,
            float weight, Transform grip, bool firstUpright)
        {
            SerializedObject saved = new(root.GetComponent<Item>());
            Vector3 rest = existed ? saved.FindProperty("_restRotation").vector3Value : Vector3.zero;
            bool upright = existed ? saved.FindProperty("_restsUpright").boolValue : firstUpright;
            Vector3? icon = existed && saved.FindProperty("_overrideIconRotation").boolValue
                ? saved.FindProperty("_iconRotation").vector3Value
                : null;
            ImportedItemPrefab.SetItem(root, reference, displayName, weight, grip, rest, upright, icon);
        }

        private static ObjectAssetReference Reference(string name)
        {
            ObjectAssetReference reference = DB.LoadAssetAtPath<ObjectAssetReference>(References + name + ".asset");
            if (reference == null) throw new System.InvalidOperationException("Missing item reference " + name);
            return reference;
        }
    }
}
#endif
