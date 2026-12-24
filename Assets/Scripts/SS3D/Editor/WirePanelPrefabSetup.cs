#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Engineering;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Editor
{
    /// <summary>
    /// Gives every airlock and vending machine prefab a maintenance panel and the wires behind it: a
    /// <see cref="MaintenancePanel"/> (screwdriver), <see cref="MachineWiring"/> and the <c>WirePanelController</c>
    /// window. The hatch covers the screwdriver takes off are a vending machine's <c>MaintPanel</c> mesh and the panel on
    /// each airlock leaf (<c>AirlockPanel</c>). Behind each cover on a department door goes the one shared
    /// <c>AirlockWires</c> mesh, off until the hatch opens. Airlocks also get the weld beads a welded door shows (<c>AirlockWeld</c>).
    /// Idempotent: rerunning only fills in what's missing and resets the covers and welds. Tier B recipe, no MenuItem: call <see cref="Run"/>, or
    /// <c>-executeMethod SS3D.Editor.WirePanelPrefabSetup.RunBatch</c>.
    /// </summary>
    public static class WirePanelPrefabSetup
    {
        private const string DoorFolder = "Assets/Content/WorldObjects/Structures/Doors";
        private const string VendorFolder = "Assets/Content/WorldObjects/Furniture/Machines/Vendors";
        private const string VendorCoverName = "MaintPanel";
        private const string AirlockPanelMesh = "AirlockPanel";
        private const string AirlockFbx = "Assets/Art/Models/Structures/Doors/SS13Airlocks.fbx";
        private const string WeldMesh = "AirlockWeld";
        private const string WiresMesh = "AirlockWires";
        private static readonly string[] WeldMarkNames = { "WeldFront", "WeldBack" };

        // By name: this editor assembly doesn't reference SS3D.Interactions, which the machine-interface controllers
        // derive through, so it can't name their types directly.
        private static readonly Type VendingControllerType = Type.GetType("SS3D.UI.MachineInterface.VendingMachineController, SS3D.UI.MachineInterface");
        private static readonly Type WirePanelControllerType = Type.GetType("SS3D.UI.MachineInterface.WirePanelController, SS3D.UI.MachineInterface");

        public static void RunBatch()
        {
            Debug.Log(Run());
        }

        /// <summary>Sets up every prefab it finds; returns a one-line-per-prefab report.</summary>
        public static string Run()
        {
            List<string> report = new();
            foreach (string path in PrefabsIn(DoorFolder))
            {
                report.Add(SetUp(path, WireKind.Airlock));
            }

            foreach (string path in PrefabsIn(VendorFolder))
            {
                report.Add(SetUp(path, WireKind.Vending));
            }

            AssetDatabase.SaveAssets();
            return string.Join("\n", report);
        }

        private static IEnumerable<string> PrefabsIn(string folder)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                yield return AssetDatabase.GUIDToAssetPath(guid);
            }
        }

        /// <summary>
        /// The hatch covers: a vending machine's MaintPanel child; on an airlock, the panel on each leaf (the AirlockPanel
        /// mesh, whose blend shapes are also the door light).
        /// </summary>
        private static List<GameObject> Covers(GameObject root, WireKind kind)
        {
            List<GameObject> covers = new();
            if (kind == WireKind.Vending)
            {
                Transform cover = root.transform.Find(VendorCoverName);
                if (cover != null)
                {
                    covers.Add(cover.gameObject);
                }

                return covers;
            }

            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (renderer.sharedMesh != null && renderer.sharedMesh.name == AirlockPanelMesh)
                {
                    covers.Add(renderer.gameObject);
                }
            }

            return covers;
        }

        /// <summary>
        /// The board, wires and bolts behind each cover: the fbx's AirlockWires mesh beside the cover, in the cover's place
        /// (they share an origin), drawn with the leaf's own body material. LeftPanel gets LeftWires, RightPanel RightWires.
        /// Only leaves from the same fbx and the shuttle's single door have the empty hatch for them.
        /// </summary>
        private static List<GameObject> SetUpInsides(List<GameObject> covers)
        {
            HashSet<string> leafMeshes = new() { "AirlockShuttleL", "AirlockShuttleR" };
            Mesh wires = null;
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(AirlockFbx))
            {
                if (asset is Mesh mesh)
                {
                    leafMeshes.Add(mesh.name);
                    wires = mesh.name == WiresMesh ? mesh : wires;
                }
            }

            List<GameObject> insides = new();
            foreach (GameObject cover in covers)
            {
                Transform leaf = cover.transform.parent;
                if (wires == null || leaf == null || !leaf.TryGetComponent(out MeshFilter leafFilter) || leafFilter.sharedMesh == null
                    || !leafMeshes.Contains(leafFilter.sharedMesh.name))
                {
                    continue;
                }

                string name = cover.name.Replace("Panel", "Wires");
                Transform existing = leaf.Find(name);
                GameObject inside = existing != null ? existing.gameObject : new GameObject(name);
                inside.layer = leaf.gameObject.layer;
                inside.transform.SetParent(leaf, false);
                inside.transform.localPosition = cover.transform.localPosition;
                inside.transform.localRotation = cover.transform.localRotation;
                inside.transform.localScale = cover.transform.localScale;
                GetOrAdd<MeshFilter>(inside).sharedMesh = wires;
                MeshRenderer renderer = GetOrAdd<MeshRenderer>(inside);
                renderer.sharedMaterial = leaf.GetComponent<MeshRenderer>().sharedMaterials[0];
                // Station structures keep probes off (SrpBatcherInstancingTests).
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                inside.SetActive(false);
                insides.Add(inside);
            }

            return insides;
        }

        /// <summary>
        /// The weld beads a welded door shows: the fbx's AirlockWeld strip down the seam between the leaves, once on each
        /// face, hidden until the door is welded. A door without the standard leaves (the external airlock) gets none.
        /// </summary>
        private static string SetUpWeldMarks(GameObject root)
        {
            AirLockOpener opener = root.GetComponent<AirLockOpener>();
            Transform leaf = root.transform.Find("LeftDoor");
            Mesh mesh = null;
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(AirlockFbx))
            {
                if (asset is Mesh candidate && candidate.name == WeldMesh)
                {
                    mesh = candidate;
                }
            }

            if (opener == null || leaf == null || mesh == null || !leaf.TryGetComponent(out MeshRenderer leafRenderer))
            {
                return ", no weld";
            }

            GameObject[] marks = new GameObject[WeldMarkNames.Length];
            for (int i = 0; i < WeldMarkNames.Length; i++)
            {
                Transform existing = root.transform.Find(WeldMarkNames[i]);
                GameObject mark = existing != null ? existing.gameObject : new GameObject(WeldMarkNames[i]);
                mark.transform.SetParent(root.transform, false);
                mark.transform.localPosition = leaf.localPosition;
                mark.transform.localRotation = Quaternion.Euler(0f, i == 0 ? 0f : 180f, 0f);
                mark.transform.localScale = Vector3.one;
                GetOrAdd<MeshFilter>(mark).sharedMesh = mesh;
                MeshRenderer markRenderer = GetOrAdd<MeshRenderer>(mark);
                // The leaves draw a *Doorway copy, clipped to the doorway; a mark stays put and keeps the plain material it has.
                if (markRenderer.sharedMaterial == null)
                {
                    markRenderer.sharedMaterial = leafRenderer.sharedMaterials[0];
                }

                // Station structures keep probes off (SrpBatcherInstancingTests).
                markRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                markRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                mark.SetActive(false);
                marks[i] = mark;
            }

            SerializedObject openerData = new(opener);
            SerializedProperty list = openerData.FindProperty("_weldMarks");
            list.arraySize = marks.Length;
            for (int i = 0; i < marks.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = marks[i];
            }

            openerData.ApplyModifiedPropertiesWithoutUndo();
            return ", weld";
        }

        /// <summary>
        /// Which machines share wire colours each round, after /tg/'s airlock wire sets (maintenance, command, security,
        /// engineering, medbay, science, cargo for supply and service for civilian, each its own; the rest generic). /tg/
        /// picks the set by the door's room; SS3D by the prefab's department prefix. All vending machines share one set,
        /// as in /tg/.
        /// </summary>
        private static string WireGroupFor(string path, WireKind kind)
        {
            if (kind == WireKind.Vending)
            {
                return "vending";
            }

            string name = System.IO.Path.GetFileNameWithoutExtension(path);
            (string prefix, string group)[] groups =
            {
                ("Maintenance", "maintenance"), ("SecureMaintenance", "maintenance"), ("Command", "command"), ("Security", "security"),
                ("Engineering", "engineering"), ("Atmospherics", "engineering"),
                ("Medical", "medbay"), ("Chemistry", "medbay"), ("Genetics", "medbay"), ("Surgery", "medbay"), ("Virology", "medbay"),
                ("Science", "science"), ("Supply", "cargo"), ("Civillian", "service"), ("Civilian", "service"),
            };
            foreach ((string prefix, string group) in groups)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return group;
                }
            }

            return SS3D.Systems.Engineering.WireSchemes.DefaultGroup;
        }

        private static T GetOrAdd<T>(GameObject root)
            where T : Component
        {
            T component = root.GetComponent<T>();
            return component != null ? component : root.AddComponent<T>();
        }

        private static string SetUp(string path, WireKind kind)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool machine = kind == WireKind.Airlock ? root.GetComponent<AirLockOpener>() != null : root.GetComponent(VendingControllerType) != null;
                if (!machine)
                {
                    return $"skip {path} (no {(kind == WireKind.Airlock ? "AirLockOpener" : "VendingMachineController")} on the root)";
                }

                MaintenancePanel panel = GetOrAdd<MaintenancePanel>(root);
                List<GameObject> covers = Covers(root, kind);
                SerializedObject panelData = new(panel);
                SerializedProperty coverList = panelData.FindProperty("_covers");
                coverList.arraySize = covers.Count;
                for (int i = 0; i < covers.Count; i++)
                {
                    coverList.GetArrayElementAtIndex(i).objectReferenceValue = covers[i];
                }

                List<GameObject> insides = kind == WireKind.Airlock ? SetUpInsides(covers) : new List<GameObject>();
                SerializedProperty insideList = panelData.FindProperty("_insides");
                insideList.arraySize = insides.Count;
                for (int i = 0; i < insides.Count; i++)
                {
                    insideList.GetArrayElementAtIndex(i).objectReferenceValue = insides[i];
                }

                panelData.ApplyModifiedPropertiesWithoutUndo();

                MachineWiring wiring = GetOrAdd<MachineWiring>(root);
                SerializedObject wiringData = new(wiring);
                wiringData.FindProperty("_kind").enumValueIndex = (int)kind;
                wiringData.FindProperty("_panel").objectReferenceValue = panel;
                string group = WireGroupFor(path, kind);
                wiringData.FindProperty("_wireGroup").stringValue = group;
                wiringData.ApplyModifiedPropertiesWithoutUndo();

                Component controller = root.GetComponent(WirePanelControllerType);
                if (controller == null)
                {
                    controller = root.AddComponent(WirePanelControllerType);
                }

                SerializedObject controllerData = new(controller);
                string label = kind == WireKind.Airlock ? "Airlock" : "Vending machine";
                controllerData.FindProperty("_title").stringValue = label;
                controllerData.FindProperty("_deviceKind").stringValue = label;
                controllerData.ApplyModifiedPropertiesWithoutUndo();

                string welds = kind == WireKind.Airlock ? SetUpWeldMarks(root) : string.Empty;

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return $"ok   {path} ({covers.Count} cover{(covers.Count == 1 ? string.Empty : "s")}{welds}, wires: {group})";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
