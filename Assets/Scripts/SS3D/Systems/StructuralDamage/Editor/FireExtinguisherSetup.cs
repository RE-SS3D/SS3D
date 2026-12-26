#if UNITY_EDITOR
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Editor;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the fire extinguisher and its wall cabinet from SS3D-Art's <c>FireExtinguisherCabinet.blend</c>, and puts
    /// water in the water tank. Rerunning rebuilds them in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class FireExtinguisherSetup
    {
        public const string ExtinguisherPrefab = "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/FireExtinguisher.prefab";
        public const string CabinetPrefab = FireSafetySetup.MountFolder + "FireExtinguisherCabinet.prefab";
        public const string WaterTankPrefab = "Assets/Content/WorldObjects/Furniture/Machines/Generic/Tanks/WaterTank.prefab";

        private const string Template = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Crowbar.prefab";
        private const string Art = "Assets/Art/Models/Structures/WallMounts/";
        private const string Sounds = "Assets/Art/Sound/Items/Functional/TG/";
        private const string DoorMesh = "FireExtinguisherCabinetDoor";
        private const string SlotChild = "Slot";
        private const string HoseChild = "Hose";
        private const string WallPoint = "WallPoint";
        private const float CabinetMaxIntegrity = 10f;

        /// <summary>As the full-size gas tanks (<c>GasTankSetup</c>).</summary>
        private const float BottleMaxIntegrity = 16f;

        /// <summary>Where the extinguisher's middle hangs, as the source file has it.</summary>
        private static readonly Vector3 HangsAt = new(-0.005f, 1.436f, 0.371f);

        public static void Run()
        {
            ImportedItemPrefab.RegisterSound(Sounds + "Extinguish.ogg");
            ImportedItemPrefab.RegisterSound(Sounds + "Refill.ogg");
            ObjectAssetReference extinguisher = BuildExtinguisher();
            BuildCabinet(extinguisher);
            FillWaterTank();
            DB.SaveAssets();
        }

        private static ObjectAssetReference BuildExtinguisher()
        {
            Mesh mesh = ImportedItemPrefab.BakeMesh(Art + "FireExtinguisher.fbx", "FireExtinguisher", Art + "FireExtinguisherMesh.asset",
                true, out _, out Material[] sourceMaterials);
            Mesh hoseMesh = SplitHose(mesh);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(Template, ExtinguisherPrefab, "FireExtinguisher");
            FireSafetySetup.Edit(ExtinguisherPrefab, root =>
            {
                root.name = "FireExtinguisher";
                if (root.TryGetComponent(out ConstructionTool tool))
                    Object.DestroyImmediate(tool);

                ImportedItemPrefab.ReplaceVisual(root, mesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), "Attachment", "Nozzle", HoseChild, WallPoint);
                Transform hose = ImportedItemPrefab.EnsureMeshChild(root, HoseChild, hoseMesh, ImportedItemPrefab.PaletteMaterials(sourceMaterials), Vector3.zero);
                // Carried by its levers, hanging at the side.
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = new Vector3(-0.11f, 0.3f, 0f);
                grip.localRotation = Quaternion.Euler(0f, 90f, 95.67f);
                Transform nozzle = ImportedItemPrefab.EnsureChild(root, "Nozzle");
                ExtinguisherHose bends = FireSafetySetup.Ensure<ExtinguisherHose>(root);
                FireSafetySetup.Set(bends, ("_mesh", hose.GetComponent<MeshFilter>()), ("_nozzle", nozzle));
                bends.PlaceNozzleAtRest();
                ImportedItemPrefab.EnsureChild(root, WallPoint);

                ImportedItemPrefab.SetItem(root, reference, "Fire Extinguisher", 6f, grip, Vector3.zero, true, null);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)SizeClass.Bulky;
                item.ApplyModifiedPropertiesWithoutUndo();
                FireSafetySetup.Set(FireSafetySetup.Ensure<FireExtinguisher>(root), ("_hose", bends));
                ImportedItemPrefab.WireExamine(root, "items.tools.fire_extinguisher",
                    "Assets/Content/Data/Examine/String/Items/Functional/Tools/Generic/FireExtinguisher.asset", "Fire Extinguisher",
                    "A steel bottle of water under pressure. Take the safety off, aim at the fire and squeeze. Any water tank refills it.");
            });
            WirePuncture();
            MeleePrefabSetup.EnsureWeapon(ExtinguisherPrefab, MeleeWeaponProfile.FireExtinguisher);
            ImportedItemPrefab.Register(reference, ExtinguisherPrefab, "FireExtinguisher", "Assets/Content/Data/TileMap/Resources/Items/Functional/Devices");
            return reference;
        }

        /// <summary>Gives the bottle a casing that rounds and blades hole, and its jets. Safe to run on its own.</summary>
        public static void WirePuncture() => FireSafetySetup.Edit(ExtinguisherPrefab, root =>
        {
            FireSafetySetup.Ensure<ExtinguisherLeak>(root);
            SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
            casing.FindProperty("_maxIntegrity").floatValue = BottleMaxIntegrity;
            casing.FindProperty("_sparksOnBreak").boolValue = false;
            casing.FindProperty("_throwsHardware").boolValue = false;
            casing.FindProperty("_ownerDescribesDamage").boolValue = true;
            casing.FindProperty("_debrisKind").enumValueIndex = (int)DebrisKind.Metal;
            casing.ApplyModifiedPropertiesWithoutUndo();
            FireSafetySetup.Ensure<ExtinguisherDamageLink>(root);
            FireSafetySetup.Ensure<CanisterLeakVfx>(root);
            SerializedObject loop = new(FireSafetySetup.Ensure<AmbientLoopSource>(root));
            loop.FindProperty("_kind").enumValueIndex = (int)AmbientLoopKind.GasLeak;
            loop.ApplyModifiedPropertiesWithoutUndo();
        });

        /// <summary>
        /// Takes the hose and its horn, one loose piece of the model, out of <paramref name="mesh"/> into a mesh of its own,
        /// so the hose can bend. The bottle keeps the whole model's bounds.
        /// </summary>
        private static Mesh SplitHose(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            int Weld(int v) => System.Array.FindIndex(vertices, other => (other - vertices[v]).sqrMagnitude < 1e-9f);
            int[] welded = Enumerable.Range(0, vertices.Length).Select(Weld).ToArray();

            // Flood from the horn's mouth over shared corners.
            Vector3 mouth = ExtinguisherHose.RestMouth;
            float nearest = vertices.Min(v => (v - mouth).sqrMagnitude);
            System.Collections.Generic.HashSet<int> piece = new() { welded[System.Array.FindIndex(vertices, v => (v - mouth).sqrMagnitude <= nearest)] };
            for (int before = 0; before != piece.Count;)
            {
                before = piece.Count;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    int[] faces = mesh.GetTriangles(s);
                    for (int i = 0; i < faces.Length; i += 3)
                    {
                        int[] corners = { welded[faces[i]], welded[faces[i + 1]], welded[faces[i + 2]] };
                        if (corners.Any(piece.Contains))
                            piece.UnionWith(corners);
                    }
                }
            }

            int[] kept = Enumerable.Range(0, vertices.Length).Where(v => piece.Contains(welded[v])).ToArray();
            const string path = Art + "FireExtinguisherHoseMesh.asset";
            Mesh hose = DB.LoadAssetAtPath<Mesh>(path);
            if (hose == null)
            {
                hose = new Mesh();
                DB.CreateAsset(hose, path);
            }

            Vector3[] normals = mesh.normals;
            Vector2[] uv = mesh.uv;
            hose.Clear();
            hose.name = "FireExtinguisherHose";
            hose.vertices = kept.Select(v => vertices[v]).ToArray();
            hose.normals = kept.Select(v => normals[v]).ToArray();
            hose.uv = kept.Select(v => uv[v]).ToArray();
            hose.subMeshCount = mesh.subMeshCount;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                ILookup<bool, int> faces = Enumerable.Range(0, mesh.GetTriangles(s).Length / 3).SelectMany(t => mesh.GetTriangles(s).Skip(t * 3).Take(3))
                    .ToLookup(v => piece.Contains(welded[v]));
                hose.SetTriangles(faces[true].Select(v => System.Array.IndexOf(kept, v)).ToArray(), s);
                mesh.SetTriangles(faces[false].ToArray(), s, false);
            }

            hose.RecalculateBounds();
            EditorUtility.SetDirty(hose);
            EditorUtility.SetDirty(mesh);
            return hose;
        }

        private static void BuildCabinet(ObjectAssetReference extinguisher)
        {
            FireSafetySetup.RemapMaterials(Art + "FireExtinguisherCabinet.fbx");
            SS3D.Systems.Examine.ExamineData examine = FireSafetySetup.WireExamine("WallMounts/FireExtinguisherCabinet",
                "structures.wall_mounts.fire_extinguisher_cabinet", "Fire Extinguisher Cabinet",
                "A glass-fronted cabinet with room for one fire extinguisher.");
            FireSafetySetup.EnsureFrom(FireSafetySetup.FireAlarmPrefab, CabinetPrefab, "FireExtinguisherCabinet");
            FireSafetySetup.Edit(CabinetPrefab, root =>
            {
                FireSafetySetup.StripToFixture(root, keepStandoff: true);
                GameObject model = FireSafetySetup.AddModel(root, Art + "FireExtinguisherCabinet.fbx");
                MeshRenderer[] renderers = model.GetComponentsInChildren<MeshRenderer>();
                foreach (MeshRenderer renderer in renderers)
                {
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                Transform door = renderers.Single(r => r.name == DoorMesh).transform;
                FireSafetySetup.FitCollider(root, renderers.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; }));
                FireSafetySetup.Set(root.GetComponent<SS3D.Systems.Examine.SimpleExaminable>(), ("key", examine));

                Transform slot = ImportedItemPrefab.EnsureChild(root, SlotChild);
                slot.localPosition = HangsAt;
                AttachedContainer container = FireSafetySetup.Ensure<AttachedContainer>(slot.gameObject);
                ContainerItemDisplay display = FireSafetySetup.Ensure<ContainerItemDisplay>(slot.gameObject);
                display.attachedContainer = container;
                display.ItemPoint = WallPoint;
                ConfigureSlot(container, display, slot);

                ExtinguisherCabinet cabinet = FireSafetySetup.Ensure<ExtinguisherCabinet>(root);
                FireSafetySetup.Set(cabinet, ("_container", container), ("_door", door), ("_doorLeaf", BuildDoorLeaf(door)));
                FireSafetySetup.Set(FireSafetySetup.Ensure<ExtinguisherCabinetSlot>(slot.gameObject), ("_cabinet", cabinet));

                ContainerStartingContents contents = FireSafetySetup.Ensure<ContainerStartingContents>(root);
                FireSafetySetup.Set(contents, ("_container", container));
                FireSafetySetup.SetArray(contents, "_items", extinguisher);

                SerializedObject casing = new(FireSafetySetup.Ensure<BreakableDevice>(root));
                casing.FindProperty("_maxIntegrity").floatValue = CabinetMaxIntegrity;
                casing.FindProperty("_sparksOnBreak").boolValue = false;
                casing.FindProperty("_throwsHardware").boolValue = false;
                casing.ApplyModifiedPropertiesWithoutUndo();
            });
            FireSafetySetup.RegisterTile("WallMounts/FireExtinguisherCabinet", CabinetPrefab, tile => tile.layer = TileLayer.WallMountHigh);
        }

        /// <summary>Takes clicks only: a trigger, on a layer raycasts skip, so it stops no bodies, shots or reach.</summary>
        private static Collider BuildDoorLeaf(Transform door)
        {
            Transform leaf = ImportedItemPrefab.EnsureChild(door.gameObject, "Leaf");
            leaf.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            Bounds bounds = door.GetComponent<MeshFilter>().sharedMesh.bounds;
            BoxCollider box = FireSafetySetup.Ensure<BoxCollider>(leaf.gameObject);
            box.isTrigger = true;
            box.center = bounds.center;
            box.size = bounds.size;
            return box;
        }

        /// <summary>One bulky thing, in plain view, worked only through the cabinet, never saved (a map spawns it full).</summary>
        private static void ConfigureSlot(AttachedContainer container, ContainerItemDisplay display, Transform slot)
        {
            SerializedObject so = new(container);
            so.FindProperty("ContainerItemDisplay").objectReferenceValue = display;
            so.FindProperty("_hasCustomInteraction").boolValue = true;
            so.FindProperty("_hasCustomDisplay").boolValue = true;
            so.FindProperty("_isInteractive").boolValue = false;
            so.FindProperty("_isOpenable").boolValue = false;
            so.FindProperty("_hasUi").boolValue = false;
            so.FindProperty("_hideItems").boolValue = false;
            so.FindProperty("_attachItems").boolValue = true;
            so.FindProperty("_saveContents").boolValue = false;
            so.FindProperty("_size").vector2IntValue = Vector2Int.one;
            so.FindProperty("_maxSizeClass").enumValueIndex = (int)SizeClass.Bulky;
            so.FindProperty("_numberDisplay").intValue = 1;
            SerializedProperty displays = so.FindProperty("_displays");
            displays.arraySize = 1;
            displays.GetArrayElementAtIndex(0).objectReferenceValue = slot;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The water tank is a variant of the fuel tank, and came with its diesel.</summary>
        private static void FillWaterTank() => FireSafetySetup.Edit(WaterTankPrefab, root =>
        {
            SerializedObject tank = new(root.GetComponentInChildren<SubstanceContainer>());
            tank.FindProperty("_initialMixture").GetArrayElementAtIndex(0).FindPropertyRelative("ReagentId").stringValue = FireExtinguisher.WaterId;
            tank.ApplyModifiedPropertiesWithoutUndo();
        });
    }
}
#endif
