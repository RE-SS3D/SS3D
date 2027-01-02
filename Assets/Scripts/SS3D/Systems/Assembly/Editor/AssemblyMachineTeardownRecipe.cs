#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe: adds <see cref="MaintenancePanel"/>, <see cref="MachineTeardown"/> and <see cref="MachineComponentParts"/>
    /// to every machine in <see cref="AssemblyMachineBoards"/> so both built and mapped machines keep their parts and can be
    /// torn down back into a bolted wired machine frame (construction.md §9a, decision 15). An SMES's parts holder is its
    /// cell bank, so its megacells sit with its board and capacitor.
    /// </summary>
    public static class AssemblyMachineTeardownRecipe
    {
        public static readonly (string Path, string MachineAssetName)[] Targets =
        {
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/PowerCellCharger.prefab", AssemblyNames.PowerCellCharger),
            ("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/Microwave.prefab", AssemblyNames.Microwave),
            ("Assets/Content/WorldObjects/Furniture/Generic/JukeboxBlueGreen.prefab", AssemblyNames.JukeboxBlueGreen),
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/PacManGenerator.prefab", AssemblyNames.PacManGenerator),
            ("Assets/Content/WorldObjects/Furniture/Machines/Supply/CargoPad.prefab", AssemblyNames.CargoPad),
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/Emitter.prefab", AssemblyNames.Emitter),
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/SMES.prefab", AssemblyNames.Smes),
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/TeslaCoil.prefab", AssemblyNames.TeslaCoil),
            ("Assets/Content/WorldObjects/Furniture/Machines/Engineering/GroundingRod.prefab", AssemblyNames.GroundingRod),
            ("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/Gibber.prefab", AssemblyNames.Gibber),
            ("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/Blender.prefab", AssemblyNames.Blender),
            ("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableBoozeDispenser.prefab", AssemblyNames.BoozeDispenser),
            ("Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableSodaDispenser.prefab", AssemblyNames.SodaDispenser),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab", AssemblyNames.ChemicalDispenser),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalHeater.prefab", AssemblyNames.ChemicalHeater),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemMaster.prefab", AssemblyNames.ChemMaster),
            ("Assets/Content/WorldObjects/Furniture/Machines/Supply/BountyPad.prefab", AssemblyNames.BountyPad),
            ("Assets/Content/WorldObjects/Furniture/Machines/Generic/Photocopier.prefab", AssemblyNames.Photocopier),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/Cryotube.prefab", AssemblyNames.Cryotube),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/SleeperBed.prefab", AssemblyNames.Sleeper),
        };

        /// <summary>Slots in a machine's parts container: the most any board lists (SMES: 5 cells, capacitor, board) and a free one.</summary>
        public const int PartsSlots = 8;

        private const string PartsHolderName = "ComponentParts";

        /// <summary>Parts a mapped machine starts with instead of the basic ones (/tg/'s smes/full: high-capacity megacells).</summary>
        private static readonly Dictionary<string, string[]> StartingParts = new()
        {
            { AssemblyNames.Smes, new string[] { "MegacellHigh" } },
        };

        private const string CargoPadExamineSource = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/CargoOrderingConsole.asset";
        private const string CargoPadExaminePath = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/CargoPad.asset";

        public static int SetupAll()
        {
            ExamineData cargoPadExamine = AssemblyPrefabHelper.EnsureExamineData(
                CargoPadExamineSource,
                CargoPadExaminePath,
                AssemblyExamineKeys.CargoPadNameKey,
                AssemblyExamineKeys.CargoPadDescKey);

            int updated = 0;
            foreach ((string path, string machineName) in Targets)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                if (root == null)
                {
                    Debug.LogError($"[AssemblyMachineTeardownRecipe] Missing prefab: {path}");
                    continue;
                }

                try
                {
                    SetupMachine(root, machineName);

                    if (machineName == AssemblyNames.CargoPad && cargoPadExamine != null)
                    {
                        AssemblyPrefabHelper.SetSimpleExaminable(root, cargoPadExamine);
                    }

                    if (root.TryGetComponent(out NetworkObject networkObject))
                    {
                        NetworkPrefabBehaviours.Rebuild(networkObject);
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    updated++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            return updated;
        }

        /// <summary>Gives an open machine prefab its panel, its teardown and the parts it starts with.</summary>
        public static void SetupMachine(GameObject root, string machineName)
        {
            AssemblyPrefabHelper.GetOrAdd<Selectable>(root);
            AssemblyPrefabHelper.GetOrAdd<MaintenancePanel>(root);
            SerializedObject so = new(AssemblyPrefabHelper.GetOrAdd<MachineTeardown>(root));
            so.FindProperty("_machineAssetName").stringValue = machineName;
            so.ApplyModifiedPropertiesWithoutUndo();
            SetupParts(root, machineName);
        }

        private static void SetupParts(GameObject root, string machineName)
        {
            AttachedContainer container = FindCellBank(root);
            if (container == null)
            {
                container = EnsurePartsContainer(root.transform);
            }

            SerializedObject containerSo = new(container);
            containerSo.FindProperty("_size").vector2IntValue = new Vector2Int(PartsSlots, 1);
            containerSo.FindProperty("_hideItems").boolValue = true;
            containerSo.FindProperty("_attachItems").boolValue = true;
            containerSo.FindProperty("_isInteractive").boolValue = false;
            containerSo.FindProperty("_hasUi").boolValue = false;
            containerSo.FindProperty("_isOpenable").boolValue = false;
            containerSo.FindProperty("_saveContents").boolValue = true;
            containerSo.FindProperty("_startFilter").objectReferenceValue = null;
            containerSo.FindProperty("_type").intValue = (int)ContainerType.None;
            containerSo.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Huge;
            containerSo.FindProperty("_maxWeight").floatValue = 100f;
            containerSo.ApplyModifiedPropertiesWithoutUndo();

            MachineComponentParts parts = AssemblyPrefabHelper.GetOrAdd<MachineComponentParts>(container.gameObject);
            SerializedObject partsSo = new(parts);
            partsSo.FindProperty("_container").objectReferenceValue = container;
            SerializedProperty starting = partsSo.FindProperty("_startingParts");
            string[] names = StartingParts.TryGetValue(machineName, out string[] found) ? found : System.Array.Empty<string>();
            starting.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                starting.GetArrayElementAtIndex(i).stringValue = names[i];
            }

            partsSo.ApplyModifiedPropertiesWithoutUndo();
        }

        // An SMES already has a hidden cell bank (PowerCellPrefabSetup); it becomes the parts container, so saved cells stay.
        private static AttachedContainer FindCellBank(GameObject root)
        {
            foreach (MonoBehaviour behaviour in root.GetComponents<MonoBehaviour>())
            {
                if (behaviour == null)
                {
                    continue;
                }

                SerializedProperty bank = new SerializedObject(behaviour).FindProperty("_cellBank");
                if (bank != null && bank.objectReferenceValue is AttachedContainer container)
                {
                    return container;
                }
            }

            return null;
        }

        private static AttachedContainer EnsurePartsContainer(Transform parent)
        {
            Transform existing = parent.Find(PartsHolderName);
            GameObject holder = existing != null ? existing.gameObject : new GameObject(PartsHolderName);
            if (existing == null)
            {
                holder.transform.SetParent(parent, false);
            }

            return AssemblyPrefabHelper.GetOrAdd<AttachedContainer>(holder);
        }
    }
}
#endif
