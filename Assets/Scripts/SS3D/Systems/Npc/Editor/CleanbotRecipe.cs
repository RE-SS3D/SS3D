using SS3D.Data.AssetDatabases;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Assembly;
using SS3D.Systems.Bots;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Navigation;
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using AssetDatabase = UnityEditor.AssetDatabase;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md) for the Cleanbot (bots.md §4): its parts as items, the half-built
    /// bot, the bucket that starts it, the bot and its patrolling twin, then the cargo catalog that sells the parts. Art
    /// from Tools/export_cleanbot.py and Tools/export_item_meshes.py. Safe to rerun; profiles and controller are filled
    /// only when first made.
    /// </summary>
    public static class CleanbotRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Silicon/Cleanbot";
        public const string ModelPath = "Assets/Art/Models/Entities/Sillicon/Robots/CleanBot.fbx";

        private const string SensorModel = "Assets/Art/Models/Items/Functional/Tools/Science/ProximitySensor.fbx";
        private const string ArmModel = "Assets/Art/Models/Entities/Sillicon/Cyborgs/RobotArm.fbx";
        private const string BucketMesh = "Assets/Art/Models/Items/Functional/Storage/Substances/BucketMesh.asset";
        private const string BucketPrefab = "Assets/Content/WorldObjects/Items/Functional/Storage/Substances/Bucket.prefab";
        private const string BucketReference = "Assets/Content/Data/ObjectAssetReferences/Bucket.asset";
        private const string ItemTemplate = "Assets/Content/WorldObjects/Items/Functional/Parts/MachineParts/MicroLaser.prefab";
        private const string ItemFolder = "Assets/Content/WorldObjects/Items/Functional/";
        private const string MapItemFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/";
        private const string ItemExamineFolder = "Assets/Content/Data/Examine/String/Items/Functional/";
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string Icon = "Assets/Art/Icons/External/delapouite/vacuum-cleaner.svg";
        private const string SupplyCatalogMenu = "SS3D/Cargo/Reseed Supply Catalog";

        /// <summary>/tg/ <c>cleanbot.dm</c>'s desc.</summary>
        private const string BotDescription = "A little cleaning robot, they look so excited!";

        [MenuItem("SS3D/NPC/Run Cleanbot Recipes")]
        public static void SetupAll()
        {
            ObjectAssetReference sensor = BuildItem("ProximitySensor", "Tools/Science", "Devices", SensorModel,
                "proximity sensor", "items.tools.proximity_sensor",
                "Used for scanning and alerting when someone enters a certain proximity.");
            ObjectAssetReference arm = BuildItem("RobotArm", "Parts/Robotics", "Parts/Robotics", ArmModel, "robot arm",
                "items.parts.robot_arm", "A skeletal limb wrapped in pseudomuscles, with a low-conductivity case.");
            BuildAssembly(sensor);
            AddAssemblyToBucket();

            ObjectAssetReference bucket = Load<ObjectAssetReference>(BucketReference);
            SetLooping("Clean", "Drive");
            NpcActor bot = NpcPrefabBuilder.Build(Spec("Cleanbot", "cleanbot", false, bucket, sensor, arm));
            NpcActor patrolling = NpcPrefabBuilder.Build(Spec("CleanbotPatrolling", "cleanbotpatrolling", true, bucket,
                sensor, arm));
            AssetDatabase.SaveAssets();
            Debug.Log($"[CleanbotRecipe] Built {bot.name} and {patrolling.name}");

            if (!EditorApplication.ExecuteMenuItem(SupplyCatalogMenu))
            {
                Debug.LogError($"[CleanbotRecipe] No menu item {SupplyCatalogMenu}");
            }
        }

        private static NpcPrefabSpec Spec(string name, string id, bool patrols, ObjectAssetReference bucket,
            ObjectAssetReference sensor, ObjectAssetReference arm) => new()
        {
            Name = name,
            Folder = Folder,
            ModelPath = ModelPath,
            ControllerName = "Cleanbot",
            CatalogId = id,
            IconPath = Icon,
            ExamineKey = "cleanbot",
            ExamineName = "Cleanbot",
            ExamineDescription = BotDescription,
            ModelOffset = Vector3.zero,
            Collider = NpcColliderShape.Capsule,
            ColliderCenter = new Vector3(0f, 0.25f, 0f),
            ColliderLength = 0.5f,
            InitProfile = InitProfile,
            BuildController = BuildController,
            Extend = root => Extend(root, patrols, bucket, sensor, arm),
        };

        /// <summary>
        /// The plan's numbers: 40 health, a 1.5 m/s walker, not solid, uncapped, never stunned, and nothing in the air or
        /// time changes its health (only a welder mends it).
        /// </summary>
        private static void InitProfile(NpcProfile profile)
        {
            profile.DisplayName = "Cleanbot";
            profile.ProperName = false;
            profile.NavMode = NavMode.Walker;
            profile.Temperament = NpcTemperament.Timid;
            profile.Solid = false;
            profile.BreaksObstacles = false;
            profile.CountsTowardCap = false;
            profile.MaxHealth = 40f;
            profile.Stuns = false;
            profile.CruiseSpeed = 1.5f;
            profile.ChaseSpeed = 1.5f;
            profile.HoverHeight = 0f;
            profile.LowHoverHeight = 0f;
            profile.CorpseHeight = 0f;
            profile.BodyRadius = 0.25f;
            profile.RegenPerSecond = 0f;
            profile.AtmosDamagePerSecond = 0f;
            profile.StepChancePerSecond = 0f;
            profile.SpinChancePerSecond = 0f;
            profile.BarkChancePerSecond = 0f;
        }

        /// <summary>Still, or driving by Speed, and the sweep whenever <c>Cleaning</c> (set by <see cref="CleanbotLook"/>).</summary>
        private static void BuildController(AnimatorController controller, NpcProfile profile, Func<string, AnimationClip> clip)
        {
            NpcPrefabBuilder.AddDriverParameters(controller);
            controller.AddParameter("Cleaning", AnimatorControllerParameterType.Bool);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState idle = machine.AddState("Idle");
            idle.motion = clip(ClipName("Idle"));
            AnimatorState drive = machine.AddState("Drive");
            drive.motion = clip(ClipName("Drive"));
            AnimatorState clean = machine.AddState("Clean");
            clean.motion = clip(ClipName("Clean"));
            machine.defaultState = idle;

            To(machine.AddAnyStateTransition(clean), AnimatorConditionMode.If, 0f, "Cleaning");
            To(clean.AddTransition(idle), AnimatorConditionMode.IfNot, 0f, "Cleaning");
            To(idle.AddTransition(drive), AnimatorConditionMode.Greater, 0.1f, "Speed");
            To(drive.AddTransition(idle), AnimatorConditionMode.Less, 0.1f, "Speed");
        }

        private static void To(AnimatorStateTransition transition, AnimatorConditionMode mode, float threshold, string name)
        {
            transition.hasExitTime = false;
            transition.duration = 0.1f;
            transition.canTransitionToSelf = false;
            transition.AddCondition(mode, threshold, name);
        }

        /// <summary>The importer names a take after the armature and the clip: <c>CleanBotArmature|Clean</c>.</summary>
        private static string ClipName(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
                .First(clip => !clip.name.StartsWith("__", StringComparison.Ordinal)
                    && (clip.name == name || clip.name.EndsWith("|" + name, StringComparison.Ordinal))).name;

        private static void SetLooping(params string[] names)
        {
            if (AssetImporter.GetAtPath(ModelPath) is not ModelImporter importer)
            {
                throw new InvalidOperationException("Missing model: " + ModelPath);
            }

            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.loopTime = names.Any(name => clip.name.EndsWith(name, StringComparison.Ordinal));
            }

            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static void Extend(GameObject root, bool patrols, ObjectAssetReference bucket, ObjectAssetReference sensor,
            ObjectAssetReference arm)
        {
            Transform visual = root.transform.Find("Visual");
            foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = ImportedItemPrefab.PaletteMaterials(renderer.sharedMaterials);
            }

            BotControls controls = root.AddComponent<BotControls>();
            SerializedObject controlsSo = new(controls);
            controlsSo.FindProperty("_patrolsAtStart").boolValue = patrols;
            controlsSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject mind = new(root.AddComponent<BotMind>());
            mind.FindProperty("_bucket").objectReferenceValue = bucket;
            mind.FindProperty("_sensor").objectReferenceValue = sensor;
            mind.FindProperty("_arm").objectReferenceValue = arm;
            SerializedProperty sounds = mind.FindProperty("_cleanSounds");
            sounds.arraySize = 1;
            sounds.GetArrayElementAtIndex(0).stringValue = FirefightingAudioTrackIds.Spray;
            mind.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject look = new(root.AddComponent<CleanbotLook>());
            look.FindProperty("_controls").objectReferenceValue = controls;
            look.FindProperty("_animator").objectReferenceValue = visual.GetComponent<Animator>();
            look.FindProperty("_light").objectReferenceValue = Part(visual, "CleanBotLight").GetComponent<Renderer>();
            look.FindProperty("_offMaterial").objectReferenceValue = Load<Material>(PaletteMaterial);
            look.FindProperty("_brush").objectReferenceValue = Part(visual, "brush");
            look.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Part(Transform visual, string name)
        {
            Transform found = Array.Find(visual.GetComponentsInChildren<Transform>(true), part => part.name == name);
            return found != null ? found : throw new InvalidOperationException($"{ModelPath} has no part called {name}");
        }

        private static ObjectAssetReference BuildItem(string name, string folder, string mapFolder, string modelPath,
            string displayName, string examineKey, string description)
        {
            string meshPath = $"{ItemFolder}{folder}/{name}Mesh.asset";
            NpcPrefabBuilder.EnsureFolder(ItemFolder + folder);
            Mesh mesh = ImportedItemPrefab.BakeMesh(modelPath, name, meshPath, true, out _, out Material[] sources);
            return SaveItem(name, folder, mapFolder, displayName, examineKey, description, mesh,
                ImportedItemPrefab.PaletteMaterials(sources), _ => { });
        }

        /// <summary>A bucket with the sensor stuck on its front, waiting for its arm.</summary>
        private static void BuildAssembly(ObjectAssetReference sensor)
        {
            Mesh bucket = Load<Mesh>(BucketMesh);
            Material[] bucketMaterials = Load<GameObject>(BucketPrefab).GetComponent<MeshRenderer>().sharedMaterials;
            GameObject sensorPrefab = Load<GameObject>(AssetDatabase.GUIDToAssetPath(sensor.Id));
            Mesh eye = sensorPrefab.GetComponent<MeshFilter>().sharedMesh;
            Material[] eyeMaterials = sensorPrefab.GetComponent<MeshRenderer>().sharedMaterials;
            Vector3 front = bucket.bounds.center + Vector3.forward * bucket.bounds.extents.z;

            SaveItem("CleanbotAssembly", "Parts/Robotics", "Parts/Robotics", "incomplete cleanbot assembly",
                "items.parts.cleanbot_assembly", "It's a bucket with a sensor attached.", bucket, bucketMaterials,
                root =>
                {
                    ImportedItemPrefab.EnsureMeshChild(root, "Sensor", eye, eyeMaterials, front);
                    AddAssembly(root);
                });
        }

        private static ObjectAssetReference SaveItem(string name, string folder, string mapFolder, string displayName,
            string examineKey, string description, Mesh mesh, Material[] materials, Action<GameObject> extend)
        {
            string path = $"{ItemFolder}{folder}/{name}.prefab";
            string sizeKey = $"Functional/{folder}/{name}";
            NpcPrefabBuilder.EnsureFolder(MapItemFolder + mapFolder);
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(ItemTemplate, path, name);
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                root.name = name;
                ImportedItemPrefab.ReplaceVisual(root, mesh, materials, "Attachment", "Sensor");
                Transform grip = ImportedItemPrefab.EnsureChild(root, "Attachment");
                grip.localPosition = mesh.bounds.center;
                grip.localRotation = Quaternion.identity;
                ImportedItemPrefab.SetItem(root, reference, displayName, ItemSizeWeightTable.WeightOf(sizeKey), grip,
                    Vector3.zero, restsUpright: true, null);
                SerializedObject item = new(root.GetComponent<Item>());
                item.FindProperty("_sizeClass").enumValueIndex = (int)ItemSizeWeightTable.SizeOf(sizeKey);
                item.FindProperty("_maxStackSize").intValue = 1;
                item.FindProperty("_initialStackCount").intValue = 1;
                item.ApplyModifiedPropertiesWithoutUndo();
                ImportedItemPrefab.WireExamine(root, examineKey, $"{ItemExamineFolder}{folder}/{name}.asset", displayName,
                    description);
                extend(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            GameObject saved = Load<GameObject>(path);
            if (!NetworkPrefabRegistration.Register(saved.GetComponent<FishNet.Object.NetworkObject>()))
            {
                Debug.LogError($"[CleanbotRecipe] No {NetworkPrefabRegistration.DefaultPrefabObjectsPath}");
            }

            ImportedItemPrefab.Register(reference, path, name, MapItemFolder + mapFolder);
            return reference;
        }

        private static void AddAssemblyToBucket()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BucketPrefab);
            try
            {
                AddAssembly(root);
                PrefabUtility.SaveAsPrefabAsset(root, BucketPrefab);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AddAssembly(GameObject root)
        {
            if (!root.TryGetComponent(out ItemAssembly _))
            {
                root.AddComponent<ItemAssembly>();
            }
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new InvalidOperationException("Missing asset: " + path);
        }
    }
}
