#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.Connections;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Electricity.Editor
{
    /// <summary>
    /// Wires power cells as real batteries (tier B, electricity.md §4): the cell item holds charge, the APC gets a cell slot,
    /// a starting cell and a cover, and the cell charger becomes a grid-only machine with a slot. Safe to run again; it
    /// overwrites the values it owns and keeps the slot objects it already made.
    /// </summary>
    public static class PowerCellPrefabSetup
    {
        public const string CellPath = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCell.prefab";
        public const string AdminCellPath = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCellAdmin.prefab";
        public const string ApcPath = "Assets/Content/WorldObjects/Structures/WallMounts/APC.prefab";
        public const string ChargerPath = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/PowerCellCharger.prefab";

        private const string SlotName = "CellSlot";

        /// <summary>The Admin cell never runs down; these are the finite stand-ins every readout shows instead of infinity.</summary>
        private const float AdminCapacityKwh = 1000f;
        private const float AdminRateKw = 1000f;

        /// <summary>/tg/ cell_charger: a 0.01 kW trickle idle (an unplugged-looking machine), 10 kW while a cell fills.</summary>
        private const float ChargerIdleKw = 0.01f;
        private const float ChargerInUseKw = 10f;

        public static int SetupAll()
        {
            // The variant reads its base, so the cell goes first.
            int done = SetupCell() + SetupAdminCell();
            done += SetupApc();
            done += SetupCharger();
            DB.SaveAssets();
            return done;
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Electricity.Editor.PowerCellPrefabSetup.RunBatch</c></summary>
        public static void RunBatch()
        {
            int done = SetupAll();
            Debug.Log($"[PowerCellPrefabSetup] {done} prefab(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        private static int SetupCell()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(CellPath);
            try
            {
                if (!root.TryGetComponent(out PowerCellItem _))
                {
                    root.AddComponent<PowerCellItem>();
                }

                RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, CellPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        private static int SetupAdminCell()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(AdminCellPath);
            try
            {
                SerializedObject cell = new(root.GetComponent<PowerCellItem>());
                cell.FindProperty("_infinite").boolValue = true;
                cell.FindProperty("_maxCapacityKwh").floatValue = AdminCapacityKwh;
                cell.FindProperty("_maxDischargeRateKw").floatValue = AdminRateKw;
                cell.FindProperty("_maxChargeRateKw").floatValue = AdminRateKw;
                cell.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, AdminCellPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        private static int SetupApc()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ApcPath);
            try
            {
                AttachedContainer slot = EnsureSlot(root.transform);
                if (!root.TryGetComponent(out ApcCover _))
                {
                    root.AddComponent<ApcCover>();
                }

                SerializedObject apc = new(root.GetComponent<ApcController>());
                apc.FindProperty("_cellSlot").objectReferenceValue = slot;
                apc.FindProperty("_startingCell").objectReferenceValue = DB.LoadAssetAtPath<GameObject>(CellPath);
                apc.ApplyModifiedPropertiesWithoutUndo();

                RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, ApcPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        private static int SetupCharger()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ChargerPath);
            try
            {
                if (!root.TryGetComponent(out PowerCellCharger charger))
                {
                    charger = root.AddComponent<PowerCellCharger>();
                }

                if (!root.TryGetComponent(out ElectricDeviceAdjacencyConnector _))
                {
                    root.AddComponent<ElectricDeviceAdjacencyConnector>();
                }

                AttachedContainer slot = EnsureSlot(root.transform);
                SerializedObject so = new(charger);
                so.FindProperty("_cellSlot").objectReferenceValue = slot;
                so.FindProperty("_powerConsumptionIdle").floatValue = ChargerIdleKw;
                so.FindProperty("_powerConsumptionInUse").floatValue = ChargerInUseKw;
                so.FindProperty("isIdle").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();

                RebuildNetworkBehaviours(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, ChargerPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        /// <summary>
        /// One 1x1 slot, hidden and attached to its machine, with no UI and no default interactions: the cover (or the charger)
        /// is the only way in. The cell is the only thing that fits, enforced by the interactions, not a filter.
        /// </summary>
        private static AttachedContainer EnsureSlot(Transform parent)
        {
            Transform existing = parent.Find(SlotName);
            GameObject slotObject = existing != null ? existing.gameObject : new GameObject(SlotName);
            if (existing == null)
            {
                slotObject.transform.SetParent(parent, false);
            }

            if (!slotObject.TryGetComponent(out AttachedContainer slot))
            {
                slot = slotObject.AddComponent<AttachedContainer>();
            }

            SerializedObject so = new(slot);
            so.FindProperty("_size").vector2IntValue = new Vector2Int(1, 1);
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = true;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_hasCustomDisplay").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            // The starting cell is packed on spawn, so saving the slot would stack a second one on load (electricity.md §4).
            so.FindProperty("_saveContents").boolValue = false;
            so.FindProperty("_startFilter").objectReferenceValue = null;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Small;
            so.FindProperty("_maxWeight").floatValue = 1f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return slot;
        }

        /// <summary>FishNet's UpdateNetworkBehaviours for prefab assets (as the dual-grid wall and girder recipes do).</summary>
        private static void RebuildNetworkBehaviours(NetworkObject networkObject)
        {
            List<NetworkBehaviour> behaviours = new();
            CollectNetworkBehaviours(networkObject.transform, behaviours);

            SerializedObject nobSo = new(networkObject);
            SerializedProperty listProp = nobSo.FindProperty("NetworkBehaviours") ?? nobSo.FindProperty("_networkBehaviours");
            listProp.arraySize = behaviours.Count;
            for (int i = 0; i < behaviours.Count; i++)
            {
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = behaviours[i];

                SerializedObject behaviourSo = new(behaviours[i]);
                behaviourSo.FindProperty("_addedNetworkObject").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_networkObjectCache").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_componentIndexCache").intValue = i;
                behaviourSo.ApplyModifiedPropertiesWithoutUndo();
            }

            nobSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CollectNetworkBehaviours(Transform transform, List<NetworkBehaviour> behaviours)
        {
            behaviours.AddRange(transform.GetComponents<NetworkBehaviour>());
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (!child.TryGetComponent(out NetworkObject _))
                {
                    CollectNetworkBehaviours(child, behaviours);
                }
            }
        }
    }
}
#endif
