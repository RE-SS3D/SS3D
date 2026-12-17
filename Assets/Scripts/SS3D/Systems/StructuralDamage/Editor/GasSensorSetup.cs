#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the gas sensor an air alarm reads a chamber through (design/atmospherics.md §4), on the shell
    /// <see cref="FireSafetySetup"/> gives its fixtures. The model is <c>GasSensor</c> in SS3D-Art's
    /// <c>GasSensor&amp;Igniter.blend</c>. Rerunning rebuilds it in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class GasSensorSetup
    {
        public const string SensorPrefab = FireSafetySetup.MountFolder + "GasSensor.prefab";

        private const string SensorFbx = "Assets/Art/Models/Structures/WallMounts/GasSensor.fbx";

        // As the emergency beacon: a couple of blows.
        private const float MaxIntegrity = 8f;

        public static void Run()
        {
            FireSafetySetup.RemapMaterials(SensorFbx);
            ExamineData examine = FireSafetySetup.WireExamine("WallMounts/GasSensor", "structures.wall_mounts.gas_sensor", "Gas Sensor",
                "It reads the air in front of it for the air alarm of the same room, wherever that alarm hangs.");
            FireSafetySetup.EnsureFrom(FireSafetySetup.FireAlarmPrefab, SensorPrefab, "GasSensor");
            FireSafetySetup.Edit(SensorPrefab, root => Build(root, examine));
            FireSafetySetup.RegisterTile("WallMounts/GasSensor", SensorPrefab, tile => tile.layer = TileLayer.WallMountHigh);
            AssetDatabase.SaveAssets();
        }

        private static void Build(GameObject root, ExamineData examine)
        {
            FireSafetySetup.StripToFixture(root, keepStandoff: true);
            MeshRenderer body = FireSafetySetup.AddModel(root, SensorFbx).GetComponentsInChildren<MeshRenderer>().Single();
            body.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            body.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            FireSafetySetup.FitCollider(root, body.bounds);
            FireSafetySetup.Set(root.GetComponent<SimpleExaminable>(), ("key", examine));

            BasicPowerConsumer consumer = FireSafetySetup.Ensure<BasicPowerConsumer>(root);
            SerializedObject power = new(consumer);
            power.FindProperty("_powerConsumption").floatValue = 0.1f;
            power.FindProperty("_channel").intValue = (int)PowerChannel.Environment;
            power.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<ElectricDeviceAdjacencyConnector>(root);
            FireSafetySetup.Set(FireSafetySetup.Ensure<GasSensorController>(root), ("_powerConsumer", consumer));

            ConsumerPowerVisual light = FireSafetySetup.Ensure<ConsumerPowerVisual>(root);
            FireSafetySetup.Set(light, ("_consumerBehaviour", consumer));
            FireSafetySetup.SetArray(light, "_renderers", body);

            SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
            casing.FindProperty("_maxIntegrity").floatValue = MaxIntegrity;
            casing.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<GasSensorDamageLink>(root);
        }
    }
}
#endif
