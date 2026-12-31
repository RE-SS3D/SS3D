#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Assembly;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Builds the trash room's machines (design disposal.md "The trash room") from the models
    /// <c>Tools/export_trash_room.py</c> exports: the conveyor and its lever, recycler, stacking machine, mass driver, blast
    /// door, wall button, air shield generator and the two consoles. The door's sight blocker and doorway clip come from
    /// their own recipes, run at the end. Rerunning rebuilds everything in place.
    /// </summary>
    public static class TrashRoomPrefabSetup
    {
        private const string Models = "Assets/Art/Models/";
        private const string MachineModels = Models + "Furniture/Machines/Supply/";
        private const string MountModels = Models + "Structures/WallMounts/";
        private const string Machines = "Assets/Content/WorldObjects/Furniture/Machines/Supply/";
        private const string Mounts = "Assets/Content/WorldObjects/Structures/WallMounts/";
        private const string Doors = "Assets/Content/WorldObjects/Structures/Doors/";
        private const string MachineTiles = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Disposal/";
        private const string MountTiles = "Assets/Content/Data/TileMap/Resources/Structures/WallMounts/";
        private const string DoorTiles = "Assets/Content/Data/TileMap/Resources/Structures/Doors/";
        private const string MachineExamine = "Assets/Content/Data/Examine/String/Furniture/Machines/Supply/";
        private const string StructureExamine = "Assets/Content/Data/Examine/String/Structures/";
        private const string FloorTemplate = Machines + "CargoPad.prefab";
        private const string MountTemplate = Mounts + "FireAlarm.prefab";
        private const string DoorTemplate = Doors + "Airlock.prefab";
        private const string Sounds = "Assets/Art/Sound/Furniture/Machines/TG/";
        private const string Palette = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string Emission = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";

        /// <summary>/tg/'s disposal machines have twice the health of furniture; a blast door's 600 is twice an airlock's, which has 80 here.</summary>
        private const float MachineIntegrity = 32f;
        private const float DoorIntegrity = 160f;

        /// <summary>The recycler's and stacker's belts run along x in the models; a machine takes things in at its back.</summary>
        private static readonly Quaternion BeltAlongZ = Quaternion.Euler(0f, 90f, 0f);

        public static void SetupAll()
        {
            ImportedItemPrefab.RegisterSound(Sounds + "LeverStart.ogg");
            // Not its file name: the door itself has that reference.
            ImportedItemPrefab.RegisterSound(Sounds + "BlastDoor.ogg", "BlastDoorMoving");
            BuildConveyor();
            BuildLever();
            BuildRecycler();
            BuildStacker();
            BuildDriver();
            BuildBlastDoor();
            BuildButton();
            BuildConsole("StackingConsole", "RequestConsole", "Stacking Machine Console",
                "Controls a stacking machine. Lets out whatever it still holds.", root => root.AddComponent<StackingConsole>());
            BuildConsole("LaunchConsole", "AirlockSensor", "Mass Driver Controller",
                "Opens the blast doors, sets off the mass driver and shuts them again.",
                root => Wire(root.AddComponent<LaunchConsole>(), ("_power", root.GetComponent<BasicPowerConsumer>())));
            DB.SaveAssets();
            SS3D.Systems.Tile.Editor.VisionOccluderRecipe.SetupAll();
            SS3D.Systems.Furniture.Editor.AirlockDoorwayClipRecipe.SetupAll();
            DB.SaveAssets();
        }

        private static void BuildConveyor()
        {
            const string source = MachineModels + "Conveyors.fbx";
            BuildMachine("ConveyorBelt", "Conveyor Belt", "A conveyor belt. A lever with the same link number runs it.", root =>
            {
                Transform body = Part(root.transform, source, "ConveyorO", "Body");
                Transform ribs = Part(root.transform, source, "ConveyorRibs", "Ribs");
                Box(root, new Vector3(0f, 0.135f, 0f), new Vector3(1f, 0.27f, 1f));
                MachinePowerConsumer power = Power(root, 0.01f, 0.1f);
                Link(root);
                root.AddComponent<FurnitureAssembly>();
                ConveyorBelt belt = root.AddComponent<ConveyorBelt>();
                Wire(belt, ("_power", power));
                Wire(root.AddComponent<ConveyorBeltView>(), ("_belt", belt), ("_body", body.GetComponent<MeshFilter>()),
                    ("_ribs", ribs.GetComponent<MeshFilter>()), ("_through", MeshOf(source, "ConveyorI")),
                    ("_openBehind", MeshOf(source, "ConveyorU")), ("_alone", MeshOf(source, "ConveyorO")),
                    ("_corner", MeshOf(source, "ConveyorL")), ("_straightRibs", MeshOf(source, "ConveyorRibs")),
                    ("_innerRibs", MeshOf(source, "ConveyorRibsInner")),
                    ("_cornerRibs", MeshOf(source, "ConveyorRibsCorner")));
            }, low: true);
        }

        private static void BuildLever()
        {
            const string source = MachineModels + "Conveyors.fbx";
            BuildMachine("ConveyorLever", "Conveyor Switch", "A lever that runs the conveyor belts it's linked to.", root =>
            {
                Part(root.transform, source, "LeverBase", "Base");
                Transform handle = Part(root.transform, source, "Lever", "Handle");
                Box(root, new Vector3(0f, 0.45f, 0f), new Vector3(0.24f, 0.9f, 0.48f));
                Link(root);
                root.AddComponent<FurnitureAssembly>();
                Wire(root.AddComponent<ConveyorLever>(), ("_handle", handle));
                root.AddComponent<MachinePanelInterfaceController>();
            });
        }

        private static void BuildRecycler()
        {
            const string source = MachineModels + "Recycler.fbx";
            BuildMachine("Recycler", "Recycler",
                "A large crushing machine that grinds trash into sheets, at a loss.", root =>
            {
                Transform model = Model(root);
                Part(model, source, "Recycler", "Body");
                foreach (string knob in new string[] { "RecyclerButton", "RecyclerLeverC", "RecyclerLeverL", "RecyclerLeverR" })
                {
                    Part(model, source, knob, knob);
                }

                Transform wheel = Part(model, source, "RecyclerWheel", "Wheel");
                // A belt with a wall down either side: what the wheel leaves goes on through.
                Box(root, new Vector3(0f, 0.135f, 0f), new Vector3(1f, 0.27f, 1f));
                Box(root, new Vector3(-0.44f, 0.6f, 0f), new Vector3(0.06f, 0.68f, 0.9f));
                Box(root, new Vector3(0.44f, 0.6f, 0f), new Vector3(0.06f, 0.68f, 0.9f));
                MachinePowerConsumer power = Power(root, 0.05f, 0.5f);
                Link(root);
                Wire(root.AddComponent<ConveyorBelt>(), ("_power", power));
                Wire(root.AddComponent<Recycler>(), ("_power", power), ("_mouth", Mouth(root)), ("_wheel", wheel), ("_out", Out(root)));
            }, low: true);
        }

        private static void BuildStacker()
        {
            const string source = MachineModels + "StackingMachine.fbx";
            BuildMachine("StackingMachine", "Stacking Machine", "A machine that automatically stacks acquired materials.", root =>
            {
                Transform model = Model(root);
                Part(model, source, "StackingMachine", "Body");
                Transform press = Part(model, source, "StackingMachinePress", "Press");
                Transform light = Part(model, source, "StackingMachineLight", "Light");
                Box(root, new Vector3(0f, 0.6f, 0f), new Vector3(0.82f, 1.2f, 0.9f));
                Link(root);
                Wire(root.AddComponent<StackingMachine>(), ("_power", Power(root, 0.05f, 0.3f)), ("_mouth", StackerMouth(root)),
                    ("_press", press), ("_light", light.gameObject), ("_out", Out(root)));
            });
        }

        private static void BuildDriver()
        {
            const string source = MachineModels + "MassDriver.fbx";
            BuildMachine("MassDriver", "Mass Driver", "The finest in spring-loaded piston toy technology, now on a space station near you.", root =>
            {
                Part(root.transform, source, "MassDriver", "Body");
                Transform pusher = Part(root.transform, source, "MassDriverPusher", "Pusher");
                Box(root, new Vector3(0f, 0.08f, 0f), new Vector3(0.9f, 0.16f, 1f));
                Link(root);
                Wire(root.AddComponent<MassDriver>(), ("_power", Power(root, 0.05f, 1f)), ("_pusher", pusher),
                    ("_plate", Trigger(root, "Plate", new Vector3(0f, 1.2f, 0.17f), new Vector3(1f, 2.4f, 1.3f))),
                    ("_throw", Trigger(root, "Throw", new Vector3(0f, 1.2f, 0.51f), new Vector3(1f, 2.4f, 1.98f))));
            }, low: true);
        }

        private static void BuildBlastDoor()
        {
            const string source = Models + "Structures/Doors/BlastDoor.fbx";
            SerializedObject joints = new(DB.LoadAssetAtPath<GameObject>(DoorTemplate).GetComponent<DoorAdjacencyConnector>());
            UnityEngine.Object floor = joints.FindProperty("floorPrefab").objectReferenceValue;
            UnityEngine.Object cap = joints.FindProperty("wallCapPrefab").objectReferenceValue;
            Build("BlastDoor", Doors, FloorTemplate, StructureExamine + "Doors/", "structures.doors.", "Blast Door",
                "A heavy duty blast door that opens mechanically.", root =>
            {
                // The names the doorway clip looks for on a sliding door; its left is −x.
                Transform left = Part(root.transform, source, "BlastDoorR", "LeftDoor");
                Transform right = Part(root.transform, source, "BlastDoorL", "RightDoor");
                Transform holder = Child(root, "Blocker");
                BoxCollider blocker = holder.gameObject.AddComponent<BoxCollider>();
                blocker.center = new Vector3(0f, 1f, 0f);
                blocker.size = new Vector3(1f, 2f, 0.3f);
                BasicPowerConsumer power = BasicPower(root, 0.05f);
                Link(root);
                Wire(root.AddComponent<DoorAdjacencyConnector>(), ("floorPrefab", floor), ("wallCapPrefab", cap));
                Wire(root.AddComponent<BlastDoor>(), ("_power", power), ("_blocker", blocker), ("_leftLeaf", left), ("_rightLeaf", right));
            }, reference =>
            {
                TileObjectSo tile = CargoRecipeKit.EnsureTileObject(DoorTiles + "BlastDoor.asset", reference, TileLayer.Turf, 0f);
                tile.genericType = TileObjectGenericType.Door;
                tile.airtight = true;
                tile.blocksVision = true;
                Health(tile, DoorIntegrity);
            });
        }

        private static void BuildButton() =>
            BuildMount("DoorButton", "Door Button", "A remote control switch. It works what it's linked to.", root =>
            {
                Transform body = Part(root.transform, MountModels + "WallButton.fbx", "WallButton", "Body");
                Fit(root, body);
                Link(root);
                root.AddComponent<FurnitureAssembly>();
                Wire(root.AddComponent<DoorButton>(), ("_power", BasicPower(root, 0.02f)));
            });

        private static void BuildConsole(string name, string model, string title, string description, Action<GameObject> panel) =>
            BuildMount(name, title, description, root =>
            {
                Fit(root, Part(root.transform, MountModels + model + ".fbx", model, "Body"));
                Link(root);
                BasicPower(root, 0.1f);
                panel(root);
                root.AddComponent<MachinePanelInterfaceController>();
            });

        /// <param name="low">A belt or the driver's plate: creatures walk over it.</param>
        private static void BuildMachine(string name, string title, string description, Action<GameObject> fill, bool low = false) =>
            Build(name, Machines, FloorTemplate, MachineExamine, "furniture.machines.supply.", title, description, fill, reference =>
            {
                TileObjectSo tile = CargoRecipeKit.EnsureTileObject(MachineTiles + name + ".asset", reference, TileLayer.FurnitureBase, 0f);
                tile.hasMechanism = true;
                tile.blocksWalkers = !low;
                Health(tile, MachineIntegrity);
            });

        private static void BuildMount(string name, string title, string description, Action<GameObject> fill) =>
            Build(name, Mounts, MountTemplate, StructureExamine + "WallMounts/", "structures.wall_mounts.", title, description, fill,
                reference =>
                {
                    TileObjectSo tile = CargoRecipeKit.EnsureTileObject(MountTiles + name + ".asset", reference, TileLayer.WallMountHigh, 0f);
                    tile.isLarge = false;
                    EditorUtility.SetDirty(tile);
                });

        private static void Build(string name, string folder, string template, string examineFolder, string key, string title,
            string description, Action<GameObject> fill, Action<ObjectAssetReference> tile)
        {
            string path = folder + name + ".prefab";
            ObjectAssetReference reference = CargoRecipeKit.RegisterPrefab(template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                CargoRecipeKit.StripTo(root, nameof(NetworkObject), nameof(NetworkObserver), nameof(PlacedTileObject),
                    nameof(WallMountStandoff));
                bool mount = template == MountTemplate;
                if (!mount)
                {
                    root.AddComponent<StructuralIntegrityExaminable>();
                    root.AddComponent<StructuralIntegrityPresenter>();
                }

                fill(root);
                ImportedItemPrefab.WireExamine(root, key + Snake(name), examineFolder + name + ".asset", title, description);
                NetworkPrefabBehaviours.Rebuild(root.GetComponent<NetworkObject>());
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            tile(reference);
        }

        private static void Health(TileObjectSo tile, float integrity)
        {
            tile.structuralDamageEnabled = true;
            tile.structuralMaxIntegrity = integrity;
            EditorUtility.SetDirty(tile);
        }

        /// <summary>A child drawing one object of a model where the model has it, in the game's palette.</summary>
        private static Transform Part(Transform parent, string source, string from, string name)
        {
            MeshFilter filter = Array.Find(DB.LoadAssetAtPath<GameObject>(source).GetComponentsInChildren<MeshFilter>(true),
                found => found.sharedMesh.name == from);
            if (filter == null)
            {
                throw new InvalidOperationException($"{source} has no {from}; run Tools/export_trash_room.py");
            }

            // The world's materials, not the items' ones: a door's leaves only have doorway copies of these.
            Material[] materials = filter.GetComponent<MeshRenderer>().sharedMaterials
                .Select(slot => DB.LoadAssetAtPath<Material>(slot != null && slot.name.Contains("Emission") ? Emission : Palette)).ToArray();
            return ImportedItemPrefab.EnsureMeshChild(parent.gameObject, name, filter.sharedMesh, materials, filter.transform.position);
        }

        private static Mesh MeshOf(string source, string name) =>
            DB.LoadAllAssetsAtPath(source).OfType<Mesh>().Single(mesh => mesh.name == name);

        private static Transform Model(GameObject root)
        {
            Transform model = Child(root, "Model");
            model.localRotation = BeltAlongZ;
            return model;
        }

        private static Transform Child(GameObject root, string name) => ImportedItemPrefab.EnsureChild(root, name);

        /// <summary>From the end of the belt that runs up to the machine's back to its wheel.</summary>
        private static BoxCollider Mouth(GameObject root) =>
            Trigger(root, "Mouth", new Vector3(0f, 0.65f, -0.4f), new Vector3(0.96f, 0.8f, 0.8f));

        /// <summary>The half of the belt nearest the stacker, so it also takes what only passes by round a bend, as /tg/'s takes all that enters the tile.</summary>
        private static BoxCollider StackerMouth(GameObject root) =>
            Trigger(root, "Mouth", new Vector3(0f, 0.65f, -0.8f), new Vector3(0.9f, 0.8f, 0.8f));

        private static Transform Out(GameObject root)
        {
            Transform spot = Child(root, "Out");
            spot.localPosition = new Vector3(0f, 0.4f, 0.75f);
            return spot;
        }

        private static BoxCollider Trigger(GameObject root, string name, Vector3 center, Vector3 size)
        {
            BoxCollider box = Child(root, name).gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = center;
            box.size = size;

            // Only the machine reads it; a click goes past it to what lies there.
            box.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            return box;
        }

        private static void Box(GameObject root, Vector3 center, Vector3 size)
        {
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }

        private static void Fit(GameObject root, Transform body)
        {
            Bounds bounds = body.GetComponent<MeshFilter>().sharedMesh.bounds;
            Box(root, bounds.center, bounds.size);
        }

        private static void Link(GameObject root)
        {
            if (!root.TryGetComponent(out MachineLink _))
            {
                root.AddComponent<MachineLink>();
            }
        }

        private static MachinePowerConsumer Power(GameObject root, float idleKw, float inUseKw)
        {
            MachinePowerConsumer power = root.AddComponent<MachinePowerConsumer>();
            SerializedObject data = new(power);
            data.FindProperty("_powerConsumptionIdle").floatValue = idleKw;
            data.FindProperty("_powerConsumptionInUse").floatValue = inUseKw;
            data.ApplyModifiedPropertiesWithoutUndo();
            return power;
        }

        private static BasicPowerConsumer BasicPower(GameObject root, float kw)
        {
            BasicPowerConsumer power = root.AddComponent<BasicPowerConsumer>();
            SerializedObject data = new(power);
            data.FindProperty("_powerConsumption").floatValue = kw;
            data.ApplyModifiedPropertiesWithoutUndo();
            return power;
        }

        private static void Wire(Component target, params (string Field, UnityEngine.Object Value)[] values)
        {
            SerializedObject data = new(target);
            foreach ((string field, UnityEngine.Object value) in values)
            {
                data.FindProperty(field).objectReferenceValue = value;
            }

            data.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>MassDriver as mass_driver, how the examine table spells its keys.</summary>
        private static string Snake(string name) =>
            string.Concat(name.Select((letter, i) => i > 0 && char.IsUpper(letter) ? "_" + letter : letter.ToString())).ToLowerInvariant();
    }
}
#endif
