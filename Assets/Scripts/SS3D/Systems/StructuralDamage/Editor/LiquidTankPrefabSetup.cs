#if UNITY_EDITOR
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Tier-B recipe wiring liquid storage tank prefabs (welding fuel tank and its water tank variant) with
    /// <see cref="BreakableDevice"/>, <see cref="LiquidContainerDamageLink"/>, <see cref="LeakableLiquidContainer"/>,
    /// and <see cref="LiquidLeakVfx"/>. Registered on <see cref="StructuralDamageContentPrefabRecipes"/>.
    /// </summary>
    public static class LiquidTankPrefabSetup
    {
        public const string FuelTankPrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/FuelTank.prefab";
        public const string WaterTankPrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/WaterTank.prefab";

        /// <summary>Steel casing integrity (~7 M4 rounds for a water tank; fuel tanks detonate on damaging projectiles).</summary>
        public const float TankMaxIntegrity = 24f;

        public static int SetupAll()
        {
            int updated = 0;
            if (ConfigureBaseTank(FuelTankPrefabPath))
                updated++;

            if (EnsureWaterTankReagent(WaterTankPrefabPath))
                updated++;

            AssetDatabase.SaveAssets();
            return updated;
        }

        private static bool ConfigureBaseTank(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
                return false;

            try
            {
                if (!root.TryGetComponent(out BreakableDevice device))
                    device = root.AddComponent<BreakableDevice>();

                SerializedObject deviceSo = new(device);
                deviceSo.FindProperty("_maxIntegrity").floatValue = TankMaxIntegrity;
                deviceSo.FindProperty("_sparksOnBreak").boolValue = false;
                deviceSo.FindProperty("_throwsHardware").boolValue = false;
                deviceSo.FindProperty("_ownerDescribesDamage").boolValue = true;
                deviceSo.FindProperty("_debrisKind").enumValueIndex = (int)DebrisKind.Metal;
                deviceSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out LiquidContainerDamageLink _))
                    root.AddComponent<LiquidContainerDamageLink>();

                SubstanceContainer container = root.GetComponentInChildren<SubstanceContainer>(true);
                GameObject body = container != null ? container.gameObject : root;

                // Keep LeakableLiquidContainer + LiquidLeakVfx on the NetworkObject root so server CmdRunInteraction
                // revalidation always discovers ToggleTap; if the Selectable mesh lives on a child, add the forwarder.
                if (body != root)
                {
                    if (body.TryGetComponent(out LiquidLeakVfx childVfx))
                        Object.DestroyImmediate(childVfx);
                    if (body.TryGetComponent(out LeakableLiquidContainer childLeak))
                        Object.DestroyImmediate(childLeak);
                    if (!body.TryGetComponent(out LiquidTapTargetForwarder _))
                        body.AddComponent<LiquidTapTargetForwarder>();
                }

                if (!root.TryGetComponent(out LeakableLiquidContainer leak))
                    leak = root.AddComponent<LeakableLiquidContainer>();

                Vector3 tapPoint = new(0f, 0.28f, 0.29f);
                if (body.TryGetComponent(out BoxCollider box))
                {
                    Vector3 localCenter = root.transform.InverseTransformPoint(body.transform.TransformPoint(box.center));
                    tapPoint = new Vector3(
                        localCenter.x,
                        localCenter.y - (box.size.y * 0.12f),
                        localCenter.z + (box.size.z * 0.5f) + 0.01f);
                }

                SerializedObject leakSo = new(leak);
                leakSo.FindProperty("_hasTap").boolValue = true;
                leakSo.FindProperty("_tapLocalPoint").vector3Value = tapPoint;
                leakSo.FindProperty("_tapLocalDirection").vector3Value = new Vector3(0f, -0.35f, 1f);
                leakSo.FindProperty("_ruptureSplashSpeed").floatValue = 2.1f;
                leakSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out LiquidLeakVfx _))
                    root.AddComponent<LiquidLeakVfx>();

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool EnsureWaterTankReagent(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
                return false;

            try
            {
                SubstanceContainer container = root.GetComponentInChildren<SubstanceContainer>(true);
                if (container == null)
                    return false;

                SerializedObject so = new(container);
                SerializedProperty initial = so.FindProperty("_initialMixture");
                if (initial.arraySize < 1)
                    initial.arraySize = 1;

                SerializedProperty entry = initial.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("ReagentId").stringValue = ReagentIds.Water;
                entry.FindPropertyRelative("VolumeMl").floatValue = 5000f;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
