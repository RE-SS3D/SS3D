#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Editor.PrefabKit;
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
        public const string SmesPath = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab";

        private const string CellFolder = "Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells";
        private const string CellModelPath = "Assets/Art/Models/Items/Functional/Parts/PowerCells.fbx";
        private const string MegacellModelPath = "Assets/Art/Models/Items/Functional/Parts/MegaCells.fbx";
        private const string MegacellLightModel = "MegaCellLight";
        private const string CellDataFolder = "Items/Functional/Parts/PowerCells";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/" + CellDataFolder;
        private const string TileItemFolder = "Assets/Content/Data/TileMap/Resources/" + CellDataFolder;
        private const string AssetReferenceFolder = "Assets/Content/Data/ObjectAssetReferences";

        private const float KjToKwh = 1f / 3600f;
        /// <summary>/tg/ STANDARD_BATTERY_RATE, more than any APC asks: its 1% a second is the limit that counts.</summary>
        private const float MegacellChargeRateKw = 1000f;

        /// <summary>A small cell the charger takes, or a megacell for an APC; the capacities are /tg/'s.</summary>
        public readonly struct CellKind
        {
            public CellKind(string name, string key, string model, float capacityKj, bool megacell)
            {
                Name = name;
                Key = key;
                Model = model;
                CapacityKwh = capacityKj * KjToKwh;
                IsMegacell = megacell;
            }

            public string Name { get; }

            public string Key { get; }

            public string Model { get; }

            public float CapacityKwh { get; }

            public bool IsMegacell { get; }
        }

        public static readonly CellKind Standard = new("PowerCell", "power_cell", "PowerCell", 10f, false);

        /// <summary>/tg/'s APC starts with an upgraded megacell.</summary>
        public const string ApcCellName = "MegacellUpgraded";

        /// <summary>/tg/'s SMES is built with high-capacity ones.</summary>
        public const string SmesCellName = "MegacellHigh";

        private const string SmesBankName = "CellBank";

        /// <summary>What a megacell of any tier is called in a hand or a slot; a small cell stays "PowerCell".</summary>
        private const string MegacellItemName = "MegaCell";

        /// <summary>
        /// Every other cell, each a variant of the standard one.
        /// </summary>
        public static readonly CellKind[] Variants =
        {
            new("PowerCellHigh", "power_cell_high", "PowerCellHigh", 100f, false),
            new("PowerCellSuper", "power_cell_super", "PowerCellSuper", 200f, false),
            new("PowerCellHyper", "power_cell_hyper", "PowerCellHyper", 300f, false),
            new("PowerCellBluespace", "power_cell_bluespace", "PowerCellBluespace", 400f, false),
            new("Megacell", "megacell", "MegaCell", 1000f, true),
            new(ApcCellName, "megacell_upgraded", "MegaCell", 2500f, true),
            new("MegacellHigh", "megacell_high", "MegaCellHigh", 10000f, true),
            new("MegacellSuper", "megacell_super", "MegaCellSuper", 20000f, true),
            new("MegacellHyper", "megacell_hyper", "MegaCellHyper", 30000f, true),
            new("MegacellBluespace", "megacell_bluespace", "MegaCellBluespace", 40000f, true),
        };

        private const string SlotName = "CellSlot";
        private const string ChargerCellPoint = "PowerCellSlot";
        private const string ChargerLeads = "PowerCellChargerWires";

        /// <summary>The Admin cell never runs down; these are the finite stand-ins every readout shows instead of infinity.</summary>
        private const float AdminCapacityKwh = 1000f;
        private const float AdminRateKw = 1000f;

        /// <summary>/tg/ cell_charger: 2.5 kW while a cell fills; ours trickles 0.01 kW idle (an unplugged-looking machine).</summary>
        private const float ChargerIdleKw = 0.01f;
        private const float ChargerInUseKw = 2.5f;

        public static int SetupAll()
        {
            // The variant reads its base, so the cell goes first.
            int done = SetupCell() + SetupAdminCell();
            foreach (CellKind kind in Variants)
            {
                done += SetupVariant(kind);
            }

            done += SetupApc();
            done += SetupCharger();
            done += SetupSmes();
            done += SetupDispenserCells();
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

                SerializedObject cell = new(root.GetComponent<PowerCellItem>());
                cell.FindProperty("_maxCapacityKwh").floatValue = Standard.CapacityKwh;
                cell.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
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

        /// <summary>
        /// Run twice around registering a new cell: the first pass makes the variant; once the Items database has generated
        /// its asset reference, the second points the cell at it and adds its map editor entry.
        /// </summary>
        private static int SetupVariant(CellKind kind)
        {
            string name = kind.Name;
            string path = $"{CellFolder}/{name}.prefab";
            if (DB.LoadAssetAtPath<GameObject>(path) == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(DB.LoadAssetAtPath<GameObject>(CellPath));
                instance.name = name;
                PrefabUtility.SaveAsPrefabAsset(instance, path);
                Object.DestroyImmediate(instance);
            }

            string modelPath = kind.IsMegacell ? MegacellModelPath : CellModelPath;
            GameObject modelAsset = DB.LoadAssetAtPath<GameObject>(modelPath);
            Transform model = modelAsset.transform.Find(kind.Model);
            Mesh mesh = model.GetComponent<MeshFilter>().sharedMesh;
            Material[] materials = model.GetComponent<MeshRenderer>().sharedMaterials;
            Object examine = EnsureTierExamine(name, kind.Key);
            Object assetReference = DB.LoadAssetAtPath<Object>($"{AssetReferenceFolder}/{name}.asset");

            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    filter.sharedMesh = mesh;
                    filter.GetComponent<MeshRenderer>().sharedMaterials = materials;
                    if (kind.IsMegacell)
                    {
                        filter.transform.localRotation = model.localRotation;
                        filter.transform.localScale = model.localScale;
                    }
                }

                foreach (MeshCollider meshCollider in root.GetComponentsInChildren<MeshCollider>(true))
                {
                    meshCollider.sharedMesh = mesh;
                }

                if (kind.IsMegacell)
                {
                    SkinnedMeshRenderer sourceLight = modelAsset.transform.Find(MegacellLightModel).GetComponent<SkinnedMeshRenderer>();
                    foreach (SkinnedMeshRenderer light in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        light.sharedMesh = sourceLight.sharedMesh;
                        light.sharedMaterials = sourceLight.sharedMaterials;
                        light.transform.localRotation = sourceLight.transform.localRotation;
                        light.transform.localScale = sourceLight.transform.localScale;
                        light.localBounds = BoundsInLocalSpace(sourceLight.bounds, sourceLight.transform);
                    }
                }

                SerializedObject cell = new(root.GetComponent<PowerCellItem>());
                cell.FindProperty("_maxCapacityKwh").floatValue = kind.CapacityKwh;
                cell.FindProperty("_isMegacell").boolValue = kind.IsMegacell;
                if (kind.IsMegacell)
                {
                    cell.FindProperty("_maxChargeRateKw").floatValue = MegacellChargeRateKw;
                }

                cell.ApplyModifiedPropertiesWithoutUndo();
                root.transform.localScale = Vector3.one;

                if (kind.IsMegacell)
                {
                    SerializedObject item = new(root.GetComponent<Item>());
                    item.FindProperty("_name").stringValue = MegacellItemName;
                    item.ApplyModifiedPropertiesWithoutUndo();
                }

                Repoint(root, DB.LoadAssetAtPath<Object>($"{ExamineFolder}/PowerCell.asset"), examine);
                if (assetReference != null)
                {
                    Repoint(root, DB.LoadAssetAtPath<Object>($"{AssetReferenceFolder}/PowerCell.asset"), assetReference);
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            if (assetReference != null)
            {
                EnsureTierMapEntry(name, assetReference);
            }

            return 1;
        }

        private static Bounds BoundsInLocalSpace(Bounds worldBounds, Transform target)
        {
            Vector3 min = worldBounds.min;
            Vector3 max = worldBounds.max;
            Vector3[] corners =
            {
                new(min.x, min.y, min.z),
                new(min.x, min.y, max.z),
                new(min.x, max.y, min.z),
                new(min.x, max.y, max.z),
                new(max.x, min.y, min.z),
                new(max.x, min.y, max.z),
                new(max.x, max.y, min.z),
                new(max.x, max.y, max.z)
            };

            Bounds localBounds = new(target.InverseTransformPoint(corners[0]), Vector3.zero);
            for (int i = 1; i < corners.Length; i++)
            {
                localBounds.Encapsulate(target.InverseTransformPoint(corners[i]));
            }

            return localBounds;
        }

        private static Object EnsureTierExamine(string name, string key)
        {
            string path = $"{ExamineFolder}/{name}.asset";
            if (DB.LoadAssetAtPath<Object>(path) == null)
            {
                DB.CopyAsset($"{ExamineFolder}/PowerCell.asset", path);
            }

            Object data = DB.LoadAssetAtPath<Object>(path);
            SerializedObject so = new(data);
            so.FindProperty("Name.m_TableEntryReference.m_Key").stringValue = $"items.parts.power_cells.{key}.name";
            so.FindProperty("Description.m_TableEntryReference.m_Key").stringValue = $"items.parts.power_cells.{key}.desc";
            so.ApplyModifiedPropertiesWithoutUndo();
            return data;
        }

        private static void EnsureTierMapEntry(string name, Object assetReference)
        {
            string path = $"{TileItemFolder}/{name}.asset";
            if (DB.LoadAssetAtPath<Object>(path) == null)
            {
                DB.CopyAsset($"{TileItemFolder}/PowerCell.asset", path);
            }

            SerializedObject so = new(DB.LoadAssetAtPath<Object>(path));
            so.FindProperty("PrefabAsset").objectReferenceValue = assetReference;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Every component field in the prefab that holds <paramref name="from"/> now holds <paramref name="to"/>.</summary>
        private static void Repoint(GameObject root, Object from, Object to)
        {
            foreach (Component component in root.GetComponentsInChildren<Component>(true))
            {
                SerializedObject so = new(component);
                SerializedProperty property = so.GetIterator();
                while (property.Next(true))
                {
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == from)
                    {
                        property.objectReferenceValue = to;
                    }
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static int SetupApc()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ApcPath);
            try
            {
                AttachedContainer slot = EnsureSlot(root.transform);
                if (!root.TryGetComponent(out ApcCover cover))
                {
                    cover = root.AddComponent<ApcCover>();
                }

                SerializedObject coverObject = new(cover);
                coverObject.FindProperty("_cellSlot").objectReferenceValue = slot;
                coverObject.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject apc = new(root.GetComponent<ApcController>());
                apc.FindProperty("_cellSlot").objectReferenceValue = slot;
                apc.FindProperty("_startingCell").objectReferenceValue =
                    DB.LoadAssetAtPath<GameObject>($"{CellFolder}/{ApcCellName}.prefab");
                apc.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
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

                AttachedContainer slot = EnsureSlot(root.transform, hidden: false);
                // The model's own marker for where the cell sits, so the charger shows what it holds.
                Transform marker = root.transform.Find(ChargerCellPoint);
                if (marker != null)
                {
                    slot.transform.SetLocalPositionAndRotation(marker.localPosition, marker.localRotation);
                }

                SerializedObject so = new(charger);
                so.FindProperty("_cellSlot").objectReferenceValue = slot;
                // The model's leads stay off until a cell is in.
                GameObject leads = root.transform.Find(ChargerLeads).gameObject;
                leads.SetActive(false);
                so.FindProperty("_leads").objectReferenceValue = leads;
                so.FindProperty("_powerConsumptionIdle").floatValue = ChargerIdleKw;
                so.FindProperty("_powerConsumptionInUse").floatValue = ChargerInUseKw;
                so.FindProperty("isIdle").boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, ChargerPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        private static int SetupSmes()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(SmesPath);
            try
            {
                AttachedContainer bank = EnsureSlot(root.transform, name: SmesBankName, count: SmesBattery.CellCount);
                GameObject cell = DB.LoadAssetAtPath<GameObject>($"{CellFolder}/{SmesCellName}.prefab");
                float capacityKwh = SmesBattery.CellCount * cell.GetComponent<PowerCellItem>().MaxCapacityKwh;

                SerializedObject smes = new(root.GetComponent<SmesBattery>());
                smes.FindProperty("_cellBank").objectReferenceValue = bank;
                smes.FindProperty("_startingCell").objectReferenceValue = cell;
                // What the cells add up to, so the prefab reads right before they spawn.
                smes.FindProperty("_maxCapacityKwh._value").floatValue = capacityKwh;
                smes.FindProperty("_storedEnergyKwh._value").floatValue = capacityKwh;
                smes.ApplyModifiedPropertiesWithoutUndo();

                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, SmesPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            return 1;
        }

        /// <summary>/tg/'s chem and booze dispenser boards each take a power cell, which the machine keeps.</summary>
        public static readonly string[] CellDispenserPaths =
        {
            "Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableBoozeDispenser.prefab",
            "Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab",
        };

        private static int SetupDispenserCells()
        {
            GameObject cell = DB.LoadAssetAtPath<GameObject>($"{CellFolder}/PowerCell.prefab");
            int done = 0;
            foreach (string path in CellDispenserPaths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    AttachedContainer slot = EnsureSlot(root.transform);
                    if (!root.TryGetComponent(out MachineCellStock stock))
                    {
                        stock = root.AddComponent<MachineCellStock>();
                    }

                    SerializedObject so = new(stock);
                    so.FindProperty("_slot").objectReferenceValue = slot;
                    so.FindProperty("_startingCell").objectReferenceValue = cell;
                    so.ApplyModifiedPropertiesWithoutUndo();

                    NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    done++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return done;
        }

        /// <summary>
        /// One row of slots attached to its machine, with no UI and no default interactions: the cover (or the charger)
        /// is the only way in. The APC hides its cell behind the cover. The cell is the only thing that fits, enforced by the interactions, not a filter.
        /// </summary>
        private static AttachedContainer EnsureSlot(Transform parent, bool hidden = true, string name = SlotName, int count = 1)
        {
            Transform existing = parent.Find(name);
            GameObject slotObject = existing != null ? existing.gameObject : new GameObject(name);
            if (existing == null)
            {
                slotObject.transform.SetParent(parent, false);
            }

            if (!slotObject.TryGetComponent(out AttachedContainer slot))
            {
                slot = slotObject.AddComponent<AttachedContainer>();
            }

            SerializedObject so = new(slot);
            so.FindProperty("_size").vector2IntValue = new Vector2Int(count, 1);
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_hideItems").boolValue = hidden;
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
    }
}
#endif
