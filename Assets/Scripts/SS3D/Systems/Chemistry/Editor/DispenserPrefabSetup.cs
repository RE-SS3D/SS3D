using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Electricity;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances.Editor;
using SS3D.Systems.Tile.Connections;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Chemistry.Editor
{
    /// <summary>
    /// Makes the chem and drinks dispensers work (liquid-transfer-foundation PR3): a slot for one vessel where the model
    /// holds it, the <see cref="ReagentDispenser"/> with its taps and its panel, and machine power on the Equipment channel. The
    /// bar's taps are /tg/'s (<see cref="DrinkSeeds"/>); the chem ones are still the owner's starter list.
    /// </summary>
    public static class DispenserPrefabSetup
    {
        public const string ChemPath = "Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab";
        public const string DrinksPath = "Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableBoozeDispenser.prefab";

        public const string SodaPath = "Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableSodaDispenser.prefab";

        public const string SlotName = "VesselSlot";

        /// <summary>
        /// The chem model's reservoir: the canister in the ring, with a window onto its liquid. The 2023 import left a second
        /// copy loose at the prefab root, on top of the model's own; the loose one goes, the model's stays.
        /// </summary>
        public const string LooseReservoirName = "ChemicalDispenserContainer";

        // Idle draw, and idle plus the store's 300 W refill (/tg/'s recharge_amount).
        private const float IdleKw = 0.05f;
        private const float RechargingKw = 0.35f;

        public static readonly string[] ChemTaps = { "water", "precursor_a", "precursor_b", "heat_precursor" };

        // /tg/'s soda dispenser: 274.5 K, where ice doesn't melt and water doesn't freeze.
        public const float DrinksKelvin = 274.5f;

        // On top of the drip tray, whose surface is 6 cm up.
        private static readonly Vector3 DrinksSlot = new(0.03f, 0.06f, 0.22f);

        public static int SetupAll()
        {
            // On the drip tray in front of the reservoir, as a cup under a coffee machine's spout.
            Setup(ChemPath, ChemTaps, 0f, new Vector3(-0.24f, 1.107f, 0.195f), string.Empty);
            SetupDrinks();
            return 3;
        }

        /// <summary>The booze dispenser and the soda one, which wears its model until the art has its own.</summary>
        public static void SetupDrinks()
        {
            Setup(DrinksPath, DrinkSeeds.BoozeTaps, DrinksKelvin, DrinksSlot, "Booze dispenser");
            Setup(SodaPath, DrinkSeeds.SodaTaps, DrinksKelvin, DrinksSlot, "Soda dispenser");
        }

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Chemistry.Editor.DispenserPrefabSetup.RunBatch</c></summary>
        public static void RunBatch()
        {
            int done = SetupAll();
            Debug.Log($"[DispenserPrefabSetup] {done} prefab(s).");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(0);
            }
        }

        private static void Setup(string path, string[] taps, float kelvin, Vector3 slotAt, string drinksTitle)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (!root.TryGetComponent(out ElectricDeviceAdjacencyConnector _))
                {
                    root.AddComponent<ElectricDeviceAdjacencyConnector>();
                }

                if (!root.TryGetComponent(out ReagentDispenser dispenser))
                {
                    dispenser = root.AddComponent<ReagentDispenser>();
                }

                RemoveLooseReservoir(root.transform);
                AttachedContainer slot = EnsureSlot(root.transform, slotAt);

                SerializedObject so = new(dispenser);
                so.FindProperty("_vesselSlot").objectReferenceValue = slot;
                SerializedProperty tapIds = so.FindProperty("_tapIds");
                tapIds.arraySize = taps.Length;
                for (int i = 0; i < taps.Length; i++)
                {
                    tapIds.GetArrayElementAtIndex(i).stringValue = taps[i];
                }

                so.FindProperty("_dispenseKelvin").floatValue = kelvin;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (!root.TryGetComponent(out ReagentDispenserInterfaceController panel))
                {
                    panel = root.AddComponent<ReagentDispenserInterfaceController>();
                }

                SerializedObject panelSo = new(panel);
                panelSo.FindProperty("_drinks").boolValue = drinksTitle.Length > 0;
                panelSo.FindProperty("_drinksTitle").stringValue = drinksTitle;
                panelSo.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject power = new(root.GetComponent<MachinePowerConsumer>());
                power.FindProperty("_powerConsumptionIdle").floatValue = IdleKw;
                power.FindProperty("_powerConsumptionInUse").floatValue = RechargingKw;
                power.FindProperty("isIdle").boolValue = true;
                power.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void RemoveLooseReservoir(Transform root)
        {
            Transform loose = root.Find(LooseReservoirName);
            if (loose != null)
            {
                Object.DestroyImmediate(loose.gameObject);
            }
        }

        // One slot the vessel sits in, shown, with no UI or default interactions: the dispenser's verbs are the only way in.
        private static AttachedContainer EnsureSlot(Transform parent, Vector3 at)
        {
            Transform existing = parent.Find(SlotName);
            GameObject slotObject = existing != null ? existing.gameObject : new GameObject(SlotName);
            if (existing == null)
            {
                slotObject.transform.SetParent(parent, false);
            }

            slotObject.transform.SetLocalPositionAndRotation(at, Quaternion.identity);
            if (!slotObject.TryGetComponent(out AttachedContainer slot))
            {
                slot = slotObject.AddComponent<AttachedContainer>();
            }

            SerializedObject so = new(slot);
            so.FindProperty("_size").vector2IntValue = Vector2Int.one;
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = false;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_hasCustomInteraction").boolValue = false;
            so.FindProperty("_hasCustomDisplay").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_saveContents").boolValue = true;
            so.FindProperty("_startFilter").objectReferenceValue = null;
            so.FindProperty("_type").intValue = (int)ContainerType.None;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Small;
            so.FindProperty("_maxWeight").floatValue = 2f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return slot;
        }
    }
}
