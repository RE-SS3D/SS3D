#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Data.AssetDatabases;
using SS3D.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Supermatter.Editor
{
    /// <summary>
    /// Tier-B recipe for the engine's machines (plan <c>prefab-recipes</c>): the supermatter crystal, the emitter, the
    /// tesla coil, the grounding rod and the supermatter monitor console. Models are the SS3D-Art
    /// <c>SupermaterCrystal</c>, <c>Emitter</c> and <c>TeslaCoil</c> exports under
    /// <c>Art/Models/Furniture/Machines/Engineering/</c>; the rod is a primitive stand-in; the console is the
    /// <c>ClassicComputerBasic</c> screen. Each prefab is a copy of the gas pump stripped to its machine base, so it
    /// keeps a networked, selectable tile object. Run by <see cref="SupermatterContentPrefabRecipes"/>. Idempotent.
    /// </summary>
    public static class SupermatterMachineSetup
    {
        public const string CrystalName = "SupermatterCrystal";
        public const string EmitterName = "Emitter";
        public const string CoilName = "TeslaCoil";
        public const string RodName = "GroundingRod";
        public const string MonitorName = "SupermatterMonitorConsole";

        private const string Template = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/GasPump/GasPump.prefab";
        private const string ConsoleTemplate = "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorHotDrinks.prefab";
        private const string PrefabFolder = "Assets/Content/WorldObjects/Furniture/Machines/Engineering/";
        private const string TileFolder = "Assets/Content/Data/TileMap/Resources/Furniture/Machines/Engineering/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Furniture/Machines/Engineering/";
        private const string Art = "Assets/Art/Models/Furniture/Machines/Engineering/";
        private const string ConsoleModel = "Assets/Art/Models/Furniture/Machines/Computers/ClassicComputers.fbx";
        private const string Sound = "Assets/Art/Sound/Furniture/Machines/Supermatter/";
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string EmissionMaterial = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";
        private const string CrystalMaterialPath = Art + "SupermatterCrystal.mat";
        private const string ConsoleScreenOff = "Assets/Art/Models/Furniture/Machines/Computers/ConsoleScreenOff.mat";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";

        /// <summary>How high the crystal stops beams and touches (m): a quarter metre over the emitter's muzzle.</summary>
        private static readonly float CrystalHitHeight = EmitterController.MuzzleOffset.y + 0.25f;

        /// <summary>/tg/ supermatter: a yellow crystal that lights the room orange-yellow.</summary>
        private static readonly Color CrystalColour = new(1f, 0.82f, 0.25f);

        private static readonly string[] MachineBase =
        {
            nameof(MeshFilter), nameof(MeshRenderer), "NetworkObject", "NetworkObserver", "Selectable", nameof(PlacedTileObject),
        };

        public static void SetupAll()
        {
            BuildCrystal();
            BuildEmitter();
            BuildCoil();
            BuildRod();
            BuildMonitor();
            DB.SaveAssets();
        }

        private static void BuildCrystal()
        {
            Mesh mesh = Bake(CrystalName, out _);
            Build(CrystalName, Template, MachineBase, root =>
            {
                Material crystal = CrystalMaterial();
                MeshRenderer renderer = SetMesh(root, mesh, new Material[] { crystal });

                // On Default so a gun's cover cast sees it (supermatter map, Pitfalls); the contact shell follows it. The
                // shard is shorter than the emitter's lens, so the box reaches above the beam, or the beam would pass over.
                FitBox(root, CrystalBox(mesh.bounds));
                root.layer = 0;

                Light light = Child(root, "Light").gameObject.GetOrAdd<Light>();
                light.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.enabled = false;

                AudioSource hum = Speaker(root, "Hum", loop: true, maxDistance: 12f);
                hum.clip = Clip("SupermatterHum");
                AudioSource alarm = Speaker(root, "Alarm", loop: false, maxDistance: 40f);

                root.GetOrAdd<SupermatterCrystal>();
                SerializedObject view = new(root.GetOrAdd<SupermatterCrystalView>());
                view.FindProperty("_light").objectReferenceValue = light;
                view.FindProperty("_crystalRenderer").objectReferenceValue = renderer;
                view.FindProperty("_hum").objectReferenceValue = hum;
                view.FindProperty("_alarmSource").objectReferenceValue = alarm;
                view.FindProperty("_calmHum").objectReferenceValue = Clip("SupermatterHum");
                view.FindProperty("_delammingHum").objectReferenceValue = Clip("SupermatterHumDelamming");
                view.FindProperty("_zapClip").objectReferenceValue = Clip("SupermatterZap");
                SerializedProperty alarms = view.FindProperty("_alarmClips");
                string[] alarmClips = { null, "SupermatterAlarmWarning", "SupermatterAlarmDanger", "SupermatterAlarmEmergency", "SupermatterAlarmDelaminating" };
                alarms.arraySize = alarmClips.Length;
                for (int i = 0; i < alarmClips.Length; i++)
                    alarms.GetArrayElementAtIndex(i).objectReferenceValue = alarmClips[i] == null ? null : Clip(alarmClips[i]);
                view.ApplyModifiedPropertiesWithoutUndo();

                ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.supermatter_crystal",
                    ExamineFolder + CrystalName + ".asset", "Supermatter Crystal",
                    "A strangely translucent and iridescent crystal. Touching it is a very bad idea.");
            }, tile =>
            {
                // /tg/: the shard is immovable and indestructible to plain damage; its tile can't take a wall.
                tile.blocksWalls = true;
                tile.indestructible = true;
                tile.holdsPlating = true;
                tile.structuralDamageEnabled = false;
                tile.airtight = false;
                tile.blocksVision = false;
                // Solid machines: a corgi or carp walks around them, not through.
                tile.blocksWalkers = true;
            });
        }

        private static void BuildEmitter()
        {
            Mesh mesh = Bake(EmitterName, out Material[] source);
            Build(EmitterName, Template, MachineBase.Concat(new string[] { "BasicPowerConsumer", "ElectricDeviceAdjacencyConnector", "AuthLogDeviceBehaviour" }).ToArray(), root =>
            {
                SetMesh(root, mesh, Palette(source));
                FitBox(root, mesh.bounds);

                SerializedObject power = new(root.GetComponent<BasicPowerConsumer>());
                power.FindProperty("_powerConsumption").floatValue = 0.3f;
                power.FindProperty("_channel").enumValueIndex = (int)PowerChannel.Equipment;
                power.ApplyModifiedPropertiesWithoutUndo();

                root.GetOrAdd<GenericToggleInteractionTarget>();
                root.GetOrAdd<EmitterController>();
                Bolt(root);

                ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.emitter",
                    ExamineFolder + EmitterName + ".asset", "Emitter",
                    "A heavy-duty industrial laser, often used in containment fields and power generation. "
                    + "A wrench bolts it down; an engineer's ID locks its controls.");
            }, tile =>
            {
                tile.airtight = false;
                tile.blocksVision = false;
                // Solid machines: a corgi or carp walks around them, not through.
                tile.blocksWalkers = true;
            });
        }

        private static void BuildCoil()
        {
            Mesh mesh = Bake(CoilName, out Material[] source);
            Build(CoilName, Template, MachineBase.Concat(new string[] { "ElectricDeviceAdjacencyConnector" }).ToArray(), root =>
            {
                SetMesh(root, mesh, Palette(source));
                FitBox(root, mesh.bounds);
                root.GetOrAdd<TeslaCoil>();
                Bolt(root);

                ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.tesla_coil",
                    ExamineFolder + CoilName + ".asset", "Tesla Coil",
                    "For the union! It catches arcs and puts their power on the wire it stands on, once a wrench bolts it down.");
            }, tile =>
            {
                tile.airtight = false;
                tile.blocksVision = false;
                // Solid machines: a corgi or carp walks around them, not through.
                tile.blocksWalkers = true;
            });
        }

        /// <summary>
        /// The grounding rod. SS3D-Art has no model yet (art wishlist), so the mesh is a stand-in built from Unity's
        /// cube, cylinder and sphere: a floor plate, a pole and a ball at <see cref="SupermatterArcWorld.GroundingRodTop"/>.
        /// </summary>
        private static void BuildRod()
        {
            Mesh mesh = RodMesh();
            Material metal = RodMaterial();
            Build(RodName, Template, MachineBase, root =>
            {
                SetMesh(root, mesh, new Material[] { metal });
                FitBox(root, mesh.bounds);
                root.GetOrAdd<GroundingRod>();
                Bolt(root);

                ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.grounding_rod",
                    ExamineFolder + RodName + ".asset", "Grounding Rod",
                    "Keeps an area from being fried by Edison's Bolts. Bolt it down near the coils and it catches the arcs they pass on.");
            }, tile =>
            {
                tile.airtight = false;
                tile.blocksVision = false;
                // Solid machines: a corgi or carp walks around them, not through.
                tile.blocksWalkers = true;
            });
        }

        private static Mesh RodMesh()
        {
            const float top = SupermatterArcWorld.GroundingRodTop;
            const float plate = 0.1f;
            const float pole = (top - plate) / 2f;
            CombineInstance[] parts =
            {
                Part("Cube.fbx", new Vector3(0f, plate / 2f, 0f), new Vector3(0.5f, plate, 0.5f)),
                Part("Cylinder.fbx", new Vector3(0f, plate + pole, 0f), new Vector3(0.08f, pole, 0.08f)),
                Part("Sphere.fbx", new Vector3(0f, top, 0f), Vector3.one * 0.16f),
            };

            const string path = Art + RodName + "Mesh.asset";
            Mesh mesh = DB.LoadAssetAtPath<Mesh>(path);
            if (mesh == null)
            {
                mesh = new Mesh { name = RodName };
                DB.CreateAsset(mesh, path);
            }

            mesh.Clear();
            mesh.CombineMeshes(parts, true, true);
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static CombineInstance Part(string builtin, Vector3 position, Vector3 scale) => new()
        {
            mesh = Resources.GetBuiltinResource<Mesh>(builtin),
            transform = Matrix4x4.TRS(position, Quaternion.identity, scale),
        };

        private static Material RodMaterial()
        {
            const string path = Art + RodName + ".mat";
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                DB.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", new Color(0.45f, 0.47f, 0.5f));
            material.SetFloat("_Metallic", 0.8f);
            material.SetFloat("_Smoothness", 0.5f);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void BuildMonitor()
        {
            DB.ImportAsset(ConsoleModel, ImportAssetOptions.ForceSynchronousImport);
            Mesh mesh = ImportedItemPrefab.BakeMesh(ConsoleModel, "ClassicComputerBasic", Art + "SupermatterMonitorMesh.asset", false,
                out _, out Material[] source);
            Material screenOff = DB.LoadAssetAtPath<Material>(ConsoleScreenOff);
            Build(MonitorName, ConsoleTemplate,
                MachineBase.Concat(new string[] { "ElectricDeviceAdjacencyConnector", nameof(ConsumerPowerVisual) }).ToArray(), root =>
            {
                Material[] materials = Palette(source);
                for (int i = 0; i < source.Length; i++)
                {
                    if (source[i] != null && source[i].name.StartsWith("Monitor", StringComparison.Ordinal) && screenOff != null)
                        materials[i] = screenOff;
                }

                MeshRenderer renderer = SetMesh(root, mesh, materials);
                // Without a collider the interaction point never resolves and range checks pass from anywhere
                // (machine-interface map, Pitfalls).
                FitBox(root, mesh.bounds);

                BasicPowerConsumer power = root.GetOrAdd<BasicPowerConsumer>();
                SerializedObject powerSo = new(power);
                powerSo.FindProperty("_powerConsumption").floatValue = 0.5f;
                powerSo.FindProperty("_channel").enumValueIndex = (int)PowerChannel.Equipment;
                powerSo.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject visual = new(root.GetComponent<ConsumerPowerVisual>());
                visual.FindProperty("_consumerBehaviour").objectReferenceValue = power;
                SerializedProperty renderers = visual.FindProperty("_renderers");
                renderers.arraySize = 1;
                renderers.GetArrayElementAtIndex(0).objectReferenceValue = renderer;
                visual.ApplyModifiedPropertiesWithoutUndo();

                root.GetOrAdd<SupermatterMonitorController>();
                ImportedItemPrefab.WireExamine(root, "furniture.machines.engineering.supermatter_monitor",
                    ExamineFolder + MonitorName + ".asset", "Supermatter Monitor",
                    "A console that reads the engine's crystal: its integrity, energy, arcs and the gas around it.");
            }, tile =>
            {
                tile.airtight = false;
                tile.blocksVision = false;
                // Solid machines: a corgi or carp walks around them, not through.
                tile.blocksWalkers = true;
            });
        }

        // --- shared steps ----------------------------------------------------------------------------------------------

        private static void Build(string name, string template, string[] keep, Action<GameObject> wire, Action<TileObjectSo> tileSetup)
        {
            string path = PrefabFolder + name + ".prefab";
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(template, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                StripTo(root, keep);
                wire(root);
                SerializedObject placed = new(root.GetComponent<PlacedTileObject>());
                placed.FindProperty("_asset").objectReferenceValue = null;
                placed.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = name;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(database);

            TileObjectSo tile = ImportedItemPrefab.EnsureAsset<TileObjectSo>(TileFolder + name + ".asset");
            tile.PrefabAsset = reference;
            tile.layer = TileLayer.FurnitureBase;
            tile.width = 1;
            tile.height = 1;
            tile.placementYOffset = 0f;
            tileSetup(tile);
            EditorUtility.SetDirty(tile);
        }

        /// <summary>Drops child objects and every component not named in <paramref name="keep"/>; repeats for [RequireComponent] chains.</summary>
        private static void StripTo(GameObject root, string[] keep)
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                Object.DestroyImmediate(child.gameObject);

            HashSet<string> kept = new(keep) { nameof(Transform) };
            for (int pass = 0; pass < 8; pass++)
            {
                bool removed = false;
                Component[] components = root.GetComponents<Component>();
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    if (components[i] != null && !kept.Contains(components[i].GetType().Name))
                    {
                        Object.DestroyImmediate(components[i], true);
                        removed = true;
                    }
                }

                if (!removed)
                    break;
            }
        }

        private static Mesh Bake(string name, out Material[] source)
        {
            string model = Art + name + ".fbx";
            DB.ImportAsset(model, ImportAssetOptions.ForceSynchronousImport);
            return ImportedItemPrefab.BakeMesh(model, name, Art + name + "Mesh.asset", false, out _, out source);
        }

        private static MeshRenderer SetMesh(GameObject root, Mesh mesh, Material[] materials)
        {
            root.GetOrAdd<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = root.GetOrAdd<MeshRenderer>();
            renderer.sharedMaterials = materials;
            return renderer;
        }

        /// <summary>The shard's bounds, raised to <see cref="CrystalHitHeight"/> from the floor.</summary>
        private static Bounds CrystalBox(Bounds bounds)
        {
            float top = Mathf.Max(bounds.max.y, CrystalHitHeight);
            Bounds box = new();
            box.SetMinMax(bounds.min, new Vector3(bounds.max.x, top, bounds.max.z));
            return box;
        }

        private static void FitBox(GameObject root, Bounds bounds)
        {
            BoxCollider box = root.GetOrAdd<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
        }

        private static Material[] Palette(Material[] source)
        {
            Material palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
            Material emission = DB.LoadAssetAtPath<Material>(EmissionMaterial);
            return source.Select(m => m != null && m.name.Contains("Emission") ? emission : palette).ToArray();
        }

        /// <summary>The crystal's own palette copy with emission on, so the view can drive its glow per renderer.</summary>
        private static Material CrystalMaterial()
        {
            Material material = DB.LoadAssetAtPath<Material>(CrystalMaterialPath);
            if (material == null)
            {
                material = new Material(DB.LoadAssetAtPath<Material>(PaletteMaterial));
                DB.CreateAsset(material, CrystalMaterialPath);
            }

            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            material.SetColor("_EmissionColor", Color.black);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", CrystalColour);
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>/tg/ maps its emitters and coils anchored; a wrench frees them and they drag like other machines.</summary>
        private static void Bolt(GameObject root)
        {
            FurnitureDragPrefabSetup.Apply(root);
            if (root.TryGetComponent(out FishNet.Component.Transforming.NetworkTransform sync))
            {
                SerializedObject syncSo = new(sync);
                syncSo.FindProperty("_synchronizeRotation").boolValue = false;
                syncSo.ApplyModifiedPropertiesWithoutUndo();
            }

            SerializedObject bolts = new(root.GetOrAdd<FloorBolts>());
            bolts.FindProperty("_boltedByDefault").boolValue = true;
            bolts.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Child(GameObject root, string name)
        {
            Transform child = root.transform.Find(name);
            if (child != null)
                return child;

            child = new GameObject(name).transform;
            child.SetParent(root.transform, false);
            return child;
        }

        private static AudioSource Speaker(GameObject root, string name, bool loop, float maxDistance)
        {
            AudioSource source = Child(root, name).gameObject.GetOrAdd<AudioSource>();
            source.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = maxDistance;
            return source;
        }

        private static AudioClip Clip(string name) => Require(DB.LoadAssetAtPath<AudioClip>(Sound + name + ".ogg"), Sound + name + ".ogg");

        private static T Require<T>(T asset, string what) where T : Object =>
            asset != null ? asset : throw new InvalidOperationException("Missing " + what);

        private static T GetOrAdd<T>(this GameObject go) where T : Component =>
            go.TryGetComponent(out T existing) ? existing : go.AddComponent<T>();
    }
}
#endif
