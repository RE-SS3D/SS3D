using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile.Connections;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Furniture.Medical.Editor
{
    /// <summary>
    /// Makes the sleeper work as a stasis bed (health.md §6): the <see cref="StasisBed"/> with its cover, its solid box and
    /// the spot a patient lies on, its readout, and machine power on the Equipment channel.
    /// </summary>
    public static class StasisBedPrefabSetup
    {
        public const string PrefabPath = "Assets/Content/WorldObjects/Furniture/Machines/Medical/SleeperBed.prefab";

        public const string LayAnchorName = "LayAnchor";

        // The bed's parts, as the prefab names them.
        private const string BedName = "Sleeper";
        private const string CoverPath = "Sleeper/SleeperCover";

        // A lying body's soles: near the foot end of the mattress, half a body's depth above it.
        private static readonly Vector3 LaySpot = new(0f, 0.54f, 1.36f);

        private const float IdleKw = 0.05f;
        private const float StasisKw = 0.35f;

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Furniture.Medical.Editor.StasisBedPrefabSetup.RunBatch</c></summary>
        public static void RunBatch()
        {
            Setup();
            Debug.Log("[StasisBedPrefabSetup] Set up " + PrefabPath);
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        public static void Setup()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (!root.TryGetComponent(out ElectricDeviceAdjacencyConnector _))
                {
                    root.AddComponent<ElectricDeviceAdjacencyConnector>();
                }

                if (!root.TryGetComponent(out MachinePowerConsumer power))
                {
                    power = root.AddComponent<MachinePowerConsumer>();
                }

                SerializedObject powerSo = new(power);
                powerSo.FindProperty("_powerConsumptionIdle").floatValue = IdleKw;
                powerSo.FindProperty("_powerConsumptionInUse").floatValue = StasisKw;
                powerSo.FindProperty("_isIdle").boolValue = true;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out StasisBed bed))
                {
                    bed = root.AddComponent<StasisBed>();
                }

                if (!root.TryGetComponent(out StasisBedInterfaceController _))
                {
                    root.AddComponent<StasisBedInterfaceController>();
                }

                Transform anchor = root.transform.Find(LayAnchorName);
                if (anchor == null)
                {
                    anchor = new GameObject(LayAnchorName).transform;
                    anchor.SetParent(root.transform, false);
                }

                // A standing body's up toward the head end of the bed (-z), its forward up off the mattress.
                anchor.SetLocalPositionAndRotation(LaySpot, Quaternion.LookRotation(Vector3.up, Vector3.back));

                SerializedObject bedSo = new(bed);
                bedSo.FindProperty("_layAnchor").objectReferenceValue = anchor;
                bedSo.FindProperty("_cover").objectReferenceValue = root.transform.Find(CoverPath);
                bedSo.FindProperty("_solid").objectReferenceValue = root.transform.Find(BedName).GetComponent<BoxCollider>();
                bedSo.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
