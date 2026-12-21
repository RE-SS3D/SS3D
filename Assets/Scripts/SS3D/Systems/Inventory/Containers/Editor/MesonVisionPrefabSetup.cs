#if UNITY_EDITOR
using System.IO;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Abilities;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for meson vision and the T-ray scanner (<c>fov.md</c> §6a, §6b; plan <c>meson-vision.plan.md</c>
    /// todo <c>recipes</c>): the <see cref="MesonGoggles"/> marker on GogglesMeson, the T-ray scanner's ability-bar
    /// definition, and the scanner item built from SS3D-Art's TRayScanner (exported by Tools/export_item_meshes.py) on
    /// a copy of the health scanner, the closest handheld device. Runs from <see cref="InventoryContentPrefabRecipes"/>,
    /// before the size/weight recipe. Idempotent.
    /// </summary>
    public static class MesonVisionPrefabSetup
    {
        public const string Name = "TRayScanner";
        public const string PrefabPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/TRayScanner.prefab";
        public const string GogglesPath = "Assets/Content/WorldObjects/Items/Clothing/GogglesMeson.prefab";
        public const string AbilityPath = "Assets/Content/Systems/Abilities/TRay.asset";

        private const string Art = "Assets/Art/Models/Items/Functional/Tools/Engineering/";
        private const string IconPath = "Assets/Art/Icons/External/lorc/radar-sweep.svg";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Engineering/TRayScanner.asset";
        private const string TablePath = "Functional/Tools/Engineering/" + Name;

        /// <summary>/tg/ <c>/obj/item/t_scanner</c> desc.</summary>
        public const string Description =
            "A terahertz-ray emitter and scanner used to detect underfloor objects such as cables and pipes.";

        public static int SetupAll()
        {
            int changed = MarkGoggles() ? 1 : 0;
            changed += EnsureAbility(out AbilityDefinition ability) ? 1 : 0;
            BuildScanner(ability);
            DB.SaveAssets();
            return changed + 1;
        }

        private static bool MarkGoggles()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(GogglesPath);
            try
            {
                if (root.TryGetComponent(out MesonGoggles _))
                    return false;

                root.AddComponent<MesonGoggles>();
                PrefabUtility.SaveAsPrefabAsset(root, GogglesPath);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool EnsureAbility(out AbilityDefinition definition)
        {
            const string id = "t-ray";
            const string displayName = "T-ray Scanner";
            const string description = "Switch your T-ray scanner: see the cable, pipes and disposal under the floor around you.";
            definition = DB.LoadAssetAtPath<AbilityDefinition>(AbilityPath);
            VectorImage icon = DB.LoadAssetAtPath<VectorImage>(IconPath);
            if (definition != null && definition.Id == id && definition.DisplayName == displayName
                && definition.Description == description && definition.Icon == icon)
                return false;

            if (definition == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AbilityPath));
                definition = ScriptableObject.CreateInstance<AbilityDefinition>();
                definition.Configure(id, displayName, description, icon, null);
                DB.CreateAsset(definition, AbilityPath);
            }
            else
            {
                definition.Configure(id, displayName, description, icon, null);
                EditorUtility.SetDirty(definition);
            }

            return true;
        }

        private static void BuildScanner(AbilityDefinition ability)
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + Name + ".fbx", Name, Art + Name + "Mesh.asset", true,
                out _, out Material[] source);
            string template = MedicalItemPrefabSetup.HealthScannerPath;
            bool existed = DB.LoadAssetAtPath<GameObject>(PrefabPath) != null;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(template, PrefabPath, Name);
            Quaternion gripRotation = DB.LoadAssetAtPath<GameObject>(template).GetComponent<Item>().AttachmentPoint.localRotation;
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(source), "Attachment");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                Item item = root.GetComponent<Item>();
                float weight = ItemSizeWeightTable.WeightOf(TablePath);
                if (!existed)
                {
                    grip.localPosition = Vector3.zero;
                    grip.localRotation = gripRotation;
                    ImportedItemPrefab.SetItem(root, reference, "T-ray Scanner", weight, grip, new Vector3(270f, 0f, 0f), false, null);
                }
                else
                {
                    // A rebuild keeps the poses set in the Item Pose Editor.
                    SerializedObject saved = new(item);
                    Vector3 rest = saved.FindProperty("_restRotation").vector3Value;
                    bool upright = saved.FindProperty("_restsUpright").boolValue;
                    Vector3? icon = saved.FindProperty("_overrideIconRotation").boolValue ? saved.FindProperty("_iconRotation").vector3Value : null;
                    ImportedItemPrefab.SetItem(root, reference, "T-ray Scanner", weight, grip, rest, upright, icon);
                }

                SerializedObject size = new(item);
                size.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(TablePath);
                size.ApplyModifiedPropertiesWithoutUndo();

                // A scanner copied from the health scanner must not read vitals.
                if (root.TryGetComponent(out HealthScannerInterfaceController scanner))
                    Object.DestroyImmediate(scanner, true);

                TRayScanner tRay = root.TryGetComponent(out TRayScanner found) ? found : root.AddComponent<TRayScanner>();
                tRay.SetAbility(ability);
                EditorUtility.SetDirty(tRay);
                ImportedItemPrefab.WireExamine(root, "items.tools.t_ray_scanner", ExaminePath, "T-ray Scanner", Description);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, PrefabPath, Name, "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools");
        }
    }
}
#endif
