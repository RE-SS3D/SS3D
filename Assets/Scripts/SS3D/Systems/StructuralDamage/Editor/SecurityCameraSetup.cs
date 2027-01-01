#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Security;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the security camera (design/ai-cyborgs.md §3) on the shell <see cref="FireSafetySetup"/> gives its fixtures.
    /// The model comes from SS3D-Art by <c>Tools/export_security_camera.py</c>: the bracket, the head that turns on it, the wire, and the wire cut.
    /// Rerunning rebuilds it in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class SecurityCameraSetup
    {
        public const string CameraPrefab = FireSafetySetup.MountFolder + "SecurityCamera.prefab";

        private const string CameraFbx = "Assets/Art/Models/Structures/WallMounts/SecurityCamera.fbx";

        // As the gas sensor: a couple of blows.
        private const float MaxIntegrity = 8f;

        // The dual-grid walls end about 0.5 m under the wall it was modelled on; this keeps it under their top edge and off the alarms and switches below.
        private static readonly Vector3 ShortWallPosition = new(0f, -0.43f, 0f);

        public static void Run()
        {
            FireSafetySetup.RemapMaterials(CameraFbx);
            ExamineData examine = FireSafetySetup.WireExamine("WallMounts/SecurityCamera", "structures.wall_mounts.security_camera", "Security Camera",
                "It shows the station's AI who is here. The light is on while it watches.");
            FireSafetySetup.EnsureFrom(FireSafetySetup.FireAlarmPrefab, CameraPrefab, "SecurityCamera");
            FireSafetySetup.Edit(CameraPrefab, root => Build(root, examine));
            FireSafetySetup.RegisterTile("WallMounts/SecurityCamera", CameraPrefab, tile => tile.layer = TileLayer.WallMountHigh);
            AssetDatabase.SaveAssets();
        }

        private static void Build(GameObject root, ExamineData examine)
        {
            // It requires the power consumer, which the strip takes off.
            if (root.TryGetComponent(out SecurityCamera old)) Object.DestroyImmediate(old);
            FireSafetySetup.StripToFixture(root, keepStandoff: true);
            for (int i = root.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);

            GameObject mount = new("Root");
            mount.transform.SetParent(root.transform, false);
            GameObject model = FireSafetySetup.AddModel(mount, CameraFbx);
            MeshRenderer[] parts = model.GetComponentsInChildren<MeshRenderer>(true);
            foreach (MeshRenderer part in parts)
            {
                part.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                part.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }

            MeshRenderer body = parts.Single(part => part.name == "SecurityCamera");
            MeshRenderer head = parts.Single(part => part.name == "SecurityCameraHead");
            head.name = "Head";
            head.transform.localRotation = Quaternion.Euler(SecurityCameraHead.Tilt, 0f, 0f);
            GameObject wire = parts.Single(part => part.name == "SecurityCameraWire").gameObject;
            GameObject cutWire = parts.Single(part => part.name == "SecurityCameraWireCut").gameObject;
            wire.name = "Wire";
            cutWire.name = "WireCut";
            cutWire.SetActive(false);
            // Not on the root child: ClassicWallHeight holds a collider's own object in place.
            Bounds whole = body.bounds;
            whole.Encapsulate(head.bounds);
            FireSafetySetup.FitCollider(model, whole);
            FireSafetySetup.Ensure<ClassicWallHeight>(root).EditorSet(ClassicWallMode.Lower, mount.transform, ShortWallPosition);
            FireSafetySetup.Set(root.GetComponent<SimpleExaminable>(), ("key", examine));

            BasicPowerConsumer consumer = FireSafetySetup.Ensure<BasicPowerConsumer>(root);
            SerializedObject power = new(consumer);
            power.FindProperty("_powerConsumption").floatValue = 0.1f;
            power.FindProperty("_channel").intValue = (int)PowerChannel.Equipment;
            power.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<ElectricDeviceAdjacencyConnector>(root);

            ConsumerPowerVisual light = FireSafetySetup.Ensure<ConsumerPowerVisual>(root);
            FireSafetySetup.Set(light, ("_consumerBehaviour", consumer));
            FireSafetySetup.SetArray(light, "_renderers", body, head);
            FireSafetySetup.Set(FireSafetySetup.Ensure<SecurityCamera>(root),
                ("_powerConsumer", consumer), ("_light", light), ("_wire", wire), ("_cutWire", cutWire));
            FireSafetySetup.Set(FireSafetySetup.Ensure<SecurityCameraHead>(head.gameObject), ("_camera", root.GetComponent<SecurityCamera>()));

            SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
            casing.FindProperty("_maxIntegrity").floatValue = MaxIntegrity;
            casing.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
