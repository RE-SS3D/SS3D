#if UNITY_EDITOR
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe for building disposals (design disposal.md §3): the loose construct item, which wears the meshes of
    /// the piece it will become, the pipe dispenser (its model from <c>Tools/export_trash_room.py</c>) and the
    /// health of the disposal machines. Run after the unit and pipe recipes. Idempotent. No MenuItem: call
    /// <see cref="SetupAll"/>.
    /// </summary>
    public static class DisposalBuildingPrefabSetup
    {
        private const string Pipes = "Assets/Content/WorldObjects/Structures/Pipes/Disposals/";
        private const string Machines = "Assets/Content/WorldObjects/Furniture/Machines/Supply/";
        private const string Model = "Assets/Art/Models/Structures/Pipes/DisposalPipes.fbx";
        private const string ItemPath = "Assets/Content/WorldObjects/Items/Functional/Tools/Logistics/DisposalConstruct.prefab";
        private const string ItemTemplate = "Assets/Content/WorldObjects/Items/Functional/Storage/Objects/SurvivalBox.prefab";
        private const string ItemMapFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Tools";
        private const string ItemExamine = "Assets/Content/Data/Examine/String/Items/Functional/Tools/Logistics/DisposalConstruct.asset";
        private const string SizeName = "Functional/Tools/Logistics/DisposalConstruct";
        private const string BoozeDispenser = "Assets/Content/WorldObjects/Furniture/Machines/Kitchen/TableBoozeDispenser.prefab";
        private const string BoozeTile = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Kitchen/TableBoozeDispenser.asset";
        private const string MachineTiles = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Disposal/";
        private const string Dispenser = "DisposalPipeDispenser";

        private const string DispenserModel = "Assets/Art/Models/Furniture/Machines/Supply/DisposalPipeDispenser.fbx";

        /// <summary>/tg/'s disposal machines have twice the health of furniture (200 to 100).</summary>
        private const float MachineIntegrity = 32f;

        private const int Slots = 4;

        private const string Blocker = "Blocker";

        public static void SetupAll()
        {
            BuildConstruct();
            BuildDispenser();
            foreach (string name in new[] { "DisposalBin", "DisposalOutlet", "DeliveryChute", Dispenser })
            {
                TileObjectSo tile = Load<TileObjectSo>(MachineTiles + name + ".asset");
                SerializedObject data = new(tile);
                data.FindProperty("structuralMaxIntegrity").floatValue = MachineIntegrity;
                data.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(tile);
            }

            DB.SaveAssets();
        }

        private static void BuildConstruct()
        {
            DisposalConstruct.Look[] looks = Looks();
            const string name = DisposalConstruct.ItemName;
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(ItemTemplate, ItemPath, name);
            GameObject root = PrefabUtility.LoadPrefabContents(ItemPath);
            try
            {
                root.name = name;
                foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                {
                    if (child.name != "Attachment" && child.name != Blocker && !child.name.StartsWith("Part", StringComparison.Ordinal))
                    {
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                    }
                }

                Remove<ContainerStartingContents>(root);
                Remove<ContainerInteractive>(root);
                Remove<Animator>(root);
                Remove<MeshRenderer>(root);
                Remove<MeshFilter>(root);
                foreach (Collider collider in root.GetComponents<Collider>())
                {
                    UnityEngine.Object.DestroyImmediate(collider);
                }

                MeshFilter[] slots = new MeshFilter[Slots];
                for (int i = 0; i < Slots; i++)
                {
                    Transform slot = ImportedItemPrefab.EnsureChild(root, "Part" + i);
                    slot.gameObject.layer = root.layer;
                    slots[i] = GetOrAdd<MeshFilter>(slot.gameObject);
                    MeshRenderer renderer = GetOrAdd<MeshRenderer>(slot.gameObject);
                    renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }

                BoxCollider box = root.AddComponent<BoxCollider>();
                DisposalConstruct construct = GetOrAdd<DisposalConstruct>(root);
                Wear(slots, box, looks[0]);
                Write(construct, looks, slots, box);

                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = looks[0].centre;
                ImportedItemPrefab.SetItem(root, reference, "Disposal Pipe Segment", ItemSizeWeightTable.WeightOf(SizeName), grip,
                    Vector3.zero, true, null);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.Get(SizeName).Size;
                item.FindProperty("_tooHeavyToLift").boolValue = true;
                item.ApplyModifiedPropertiesWithoutUndo();

                // Items don't stop bodies; this box, in the default layer, does while a machine piece is wrenched down.
                Transform blocker = ImportedItemPrefab.EnsureChild(root, Blocker);
                blocker.gameObject.layer = 0;
                BoxCollider solid = GetOrAdd<BoxCollider>(blocker.gameObject);
                solid.center = looks[0].centre;
                solid.size = looks[0].size;
                blocker.gameObject.SetActive(false);
                SerializedObject data = new(construct);
                data.FindProperty("_blocker").objectReferenceValue = solid;
                data.ApplyModifiedPropertiesWithoutUndo();

                // A pipe piece is dragged and turned by hand; it doesn't tumble.
                root.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeRotation;
                ImportedItemPrefab.WireExamine(root, "items.tools.disposal_construct", ItemExamine, "Disposal Pipe Segment",
                    "A huge pipe segment used for constructing disposal systems.");
                PrefabUtility.SaveAsPrefabAsset(root, ItemPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            ImportedItemPrefab.Register(reference, ItemPath, name, ItemMapFolder);
        }

        /// <summary>What each piece looks like loose: the meshes of what it becomes.</summary>
        private static DisposalConstruct.Look[] Looks()
        {
            DisposalPipeAdjacencyConnector segment = Load<GameObject>(Pipes + "DisposalPipes.prefab")
                .GetComponent<DisposalPipeAdjacencyConnector>();
            Material pipe = segment.GetComponent<MeshRenderer>().sharedMaterial;
            DisposalConstruct.Look[] looks = new DisposalConstruct.Look[DisposalPieces.Count];

            // A loose straight pipe has its own mesh, with a collar at each end (/tg/ <c>conpipe</c>).
            (_, float straight) = segment.ShapeFor(DisposalPieces.Ends(DisposalPiece.Pipe, Direction.North));
            looks[(int)DisposalPiece.Pipe] = Plain(MeshNamed("DisposalPipeCon"), pipe, straight);
            (Mesh bend, float turned) = segment.ShapeFor(DisposalPieces.Ends(DisposalPiece.BentPipe, Direction.North));
            looks[(int)DisposalPiece.BentPipe] = Plain(bend, pipe, turned);

            // A junction's mesh is drawn facing its arrow; turn it so a piece facing north reads north.
            looks[(int)DisposalPiece.Junction] = From(Pipes + "DisposalJunction.prefab", -90f);
            looks[(int)DisposalPiece.JunctionFlipped] = From(Pipes + "DisposalJunctionFlipped.prefab", -270f);
            looks[(int)DisposalPiece.YJunction] = From(Pipes + "DisposalYJunction.prefab", -180f);
            looks[(int)DisposalPiece.Sorting] = From(Pipes + "DisposalSorting.prefab", -90f);
            looks[(int)DisposalPiece.SortingFlipped] = From(Pipes + "DisposalSortingFlipped.prefab", -270f);
            looks[(int)DisposalPiece.Rotator] = From(Pipes + "DisposalRotator.prefab", 0f);
            looks[(int)DisposalPiece.RotatorFlipped] = From(Pipes + "DisposalRotatorFlipped.prefab", 0f);
            looks[(int)DisposalPiece.Unit] = From(Machines + "DisposalBin.prefab", 0f);
            looks[(int)DisposalPiece.Outlet] = From(Machines + "DisposalOutlet.prefab", 0f);
            looks[(int)DisposalPiece.Chute] = From(Machines + "DeliveryChute.prefab", 0f);
            looks[(int)DisposalPiece.Broken] = Plain(MeshNamed("DisposalPipeBroken"), pipe, 0f);
            // The trunk's mesh is drawn opening the other way from the one it faces, and sits lower than it is drawn.
            looks[(int)DisposalPiece.Trunk] = Plain(DisposalPipePrefabSetup.TrunkMesh(segment), pipe, 180f,
                DisposalPipeAdjacencyConnector.VerticalMeshHeight);
            return looks;
        }

        private static Mesh MeshNamed(string name) =>
            DB.LoadAllAssetsAtPath(Model).OfType<Mesh>().First(mesh => mesh.name == name);

        private static DisposalConstruct.Look Plain(Mesh mesh, Material material, float yaw, float height = 0f) =>
            LookOf(new[] { Part(mesh, new[] { material }, Vector3.up * height, Quaternion.Euler(0f, yaw, 0f), Vector3.one) });

        /// <summary>Every mesh of a prefab, turned <paramref name="yaw"/> about its middle.</summary>
        private static DisposalConstruct.Look From(string path, float yaw)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                List<DisposalConstruct.Part> parts = new();
                foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(false))
                {
                    if (filter.sharedMesh == null || !filter.TryGetComponent(out MeshRenderer renderer) || !renderer.enabled)
                    {
                        continue;
                    }

                    Transform pose = filter.transform;
                    parts.Add(Part(filter.sharedMesh, renderer.sharedMaterials, turn * pose.position, turn * pose.rotation,
                        pose.lossyScale));
                }

                if (parts.Count == 0 || parts.Count > Slots)
                {
                    throw new InvalidOperationException($"{path} has {parts.Count} meshes; a construct holds 1 to {Slots}");
                }

                return LookOf(parts.ToArray());
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static DisposalConstruct.Part Part(Mesh mesh, Material[] materials, Vector3 position, Quaternion rotation,
            Vector3 scale) =>
            new() { mesh = mesh, materials = materials, position = position, rotation = rotation, scale = scale };

        private static DisposalConstruct.Look LookOf(DisposalConstruct.Part[] parts)
        {
            Bounds? bounds = null;
            foreach (DisposalConstruct.Part part in parts)
            {
                Matrix4x4 pose = Matrix4x4.TRS(part.position, part.rotation, part.scale);
                Bounds mesh = part.mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = pose.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, sign));
                    if (bounds is { } grown)
                    {
                        grown.Encapsulate(point);
                        bounds = grown;
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                    }
                }
            }

            return new DisposalConstruct.Look { parts = parts, centre = bounds.Value.center, size = bounds.Value.size };
        }

        /// <summary>What the saved prefab shows before the server says which piece it is.</summary>
        private static void Wear(MeshFilter[] slots, BoxCollider box, DisposalConstruct.Look look)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                bool used = i < look.parts.Length;
                slots[i].sharedMesh = used ? look.parts[i].mesh : null;
                if (!used)
                {
                    continue;
                }

                slots[i].transform.SetLocalPositionAndRotation(look.parts[i].position, look.parts[i].rotation);
                slots[i].transform.localScale = look.parts[i].scale;
                slots[i].GetComponent<MeshRenderer>().sharedMaterials = look.parts[i].materials;
            }

            box.center = look.centre;
            box.size = look.size;
        }

        private static void Write(DisposalConstruct construct, DisposalConstruct.Look[] looks, MeshFilter[] slots, BoxCollider box)
        {
            SerializedObject data = new(construct);
            SerializedProperty list = data.FindProperty("_looks");
            list.arraySize = looks.Length;
            for (int i = 0; i < looks.Length; i++)
            {
                SerializedProperty look = list.GetArrayElementAtIndex(i);
                look.FindPropertyRelative("centre").vector3Value = looks[i].centre;
                look.FindPropertyRelative("size").vector3Value = looks[i].size;
                SerializedProperty parts = look.FindPropertyRelative("parts");
                parts.arraySize = looks[i].parts.Length;
                for (int p = 0; p < looks[i].parts.Length; p++)
                {
                    DisposalConstruct.Part part = looks[i].parts[p];
                    SerializedProperty entry = parts.GetArrayElementAtIndex(p);
                    entry.FindPropertyRelative("mesh").objectReferenceValue = part.mesh;
                    SerializedProperty materials = entry.FindPropertyRelative("materials");
                    materials.arraySize = part.materials.Length;
                    for (int m = 0; m < part.materials.Length; m++)
                    {
                        materials.GetArrayElementAtIndex(m).objectReferenceValue = part.materials[m];
                    }

                    entry.FindPropertyRelative("position").vector3Value = part.position;
                    entry.FindPropertyRelative("rotation").quaternionValue = part.rotation;
                    entry.FindPropertyRelative("scale").vector3Value = part.scale;
                }
            }

            SerializedProperty used = data.FindProperty("_slots");
            used.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++)
            {
                used.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
            }

            data.FindProperty("_box").objectReferenceValue = box;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildDispenser()
        {
            string path = Machines + Dispenser + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(BoozeDispenser, path, Dispenser);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = Dispenser;
                foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                MeshFilter body = DispenserPart(root, Dispenser, "Body");
                MeshFilter lever = DispenserPart(root, "DisposalPipeDispenserLever", "Lever");
                BoxCollider solid = GetOrAdd<BoxCollider>(root);
                solid.center = body.sharedMesh.bounds.center;
                solid.size = body.sharedMesh.bounds.size;
                SerializedObject dispenser = new(GetOrAdd<DisposalPipeDispenser>(root));
                dispenser.FindProperty("_lever").objectReferenceValue = lever.transform;
                dispenser.ApplyModifiedPropertiesWithoutUndo();
                if (!root.TryGetComponent(out FloorBolts _))
                {
                    FurnitureDragPrefabSetup.Apply(root);
                    GetOrAdd<FloorBolts>(root);
                }

                // /tg/ pipedispenser/wrench_act takes twice as long as furniture.
                SerializedObject bolts = new(root.GetComponent<FloorBolts>());
                bolts.FindProperty("_wrenchSeconds").floatValue = 4f;
                bolts.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.disposal_pipe_dispenser",
                    "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/DisposalPipeDispenser.asset",
                    "Disposal Pipe Dispenser", "Dispenses pipes that will ultimately be used to move trash around.");
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            DisposalPipePrefabSetup.RegisterTile(reference, path, Dispenser, BoozeTile, MachineTiles + Dispenser + ".asset");
        }

        private static MeshFilter DispenserPart(GameObject root, string from, string name)
        {
            MeshFilter source = Load<GameObject>(DispenserModel).GetComponentsInChildren<MeshFilter>(true)
                .Single(filter => filter.sharedMesh.name == from);
            return ImportedItemPrefab.EnsureMeshChild(root, name, source.sharedMesh,
                ImportedItemPrefab.PaletteMaterials(source.GetComponent<MeshRenderer>().sharedMaterials), source.transform.position)
                .GetComponent<MeshFilter>();
        }

        private static T Load<T>(string path)
            where T : UnityEngine.Object
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new InvalidOperationException("Missing " + path);
        }

        private static void Remove<T>(GameObject root)
            where T : Component
        {
            if (root.TryGetComponent(out T component))
            {
                UnityEngine.Object.DestroyImmediate(component, true);
            }
        }

        private static T GetOrAdd<T>(GameObject root)
            where T : Component
        {
            T component = root.GetComponent<T>();
            return component != null ? component : root.AddComponent<T>();
        }
    }
}
#endif
