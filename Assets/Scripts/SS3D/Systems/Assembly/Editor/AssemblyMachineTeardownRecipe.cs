#if UNITY_EDITOR
using FishNet.Object;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Engineering;
using SS3D.Systems.Examine;
using SS3D.Systems.Selection;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe: adds <see cref="MaintenancePanel"/> and <see cref="MachineTeardown"/> to every
    /// machine in <see cref="AssemblyMachineBoards"/> so both built and mapped machines can be torn down
    /// back into a bolted wired machine frame (construction.md §9a, decision 15).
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
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/ChemicalDispenser.prefab", AssemblyNames.ChemicalDispenser),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/Cryotube.prefab", AssemblyNames.Cryotube),
            ("Assets/Content/WorldObjects/Furniture/Machines/Medical/SleeperBed.prefab", AssemblyNames.Sleeper),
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
                    AssemblyPrefabHelper.GetOrAdd<Selectable>(root);
                    AssemblyPrefabHelper.GetOrAdd<MaintenancePanel>(root);
                    MachineTeardown teardown = AssemblyPrefabHelper.GetOrAdd<MachineTeardown>(root);
                    SerializedObject so = new(teardown);
                    so.FindProperty("_machineAssetName").stringValue = machineName;
                    so.ApplyModifiedPropertiesWithoutUndo();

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
    }
}
#endif
