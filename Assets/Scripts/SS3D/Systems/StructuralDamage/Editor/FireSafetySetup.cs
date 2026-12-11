#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Animations;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the fire-safety fixtures (design/atmospherics.md §5): the firelocks and the emergency beacon from scratch, and
    /// the working parts of the fire alarm on its existing prefab. The firelocks are SS3D-Art's <c>Firelock.blend</c>
    /// (exported by <c>Tools/export_firelock.py</c>): two shutters around the airlock that sink into the floor, solid or
    /// with a window. The windowed one lets sight through and is the Glass variant beside the Standard one in the Map
    /// Editor's Firelock family. Rerunning rebuilds them in place. Tier B recipe, no MenuItem: call <see cref="Run"/>.
    /// </summary>
    public static class FireSafetySetup
    {
        public const string FirelockPrefab = DoorFolder + "Firelock.prefab";
        public const string FirelockGlassPrefab = DoorFolder + "FirelockGlass.prefab";
        public const string FireAlarmPrefab = MountFolder + "FireAlarm.prefab";
        public const string BeaconPrefab = MountFolder + "EmergencyBeacon.prefab";

        internal const string MountFolder = "Assets/Content/WorldObjects/Structures/WallMounts/";
        private const string DoorFolder = "Assets/Content/WorldObjects/Structures/Doors/";
        private const string TileFolder = "Assets/Content/Data/TileMap/Resources/Structures/";
        private const string ExamineFolder = "Assets/Content/Data/Examine/String/Structures/";
        private const string ReferenceFolder = "Assets/Content/Data/ObjectAssetReferences/";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";
        private const string ItemsDatabaseGuid = "c2644d7b34e956743a0bc485e7ca5e37";
        private const string MaterialFolder = "Assets/Content/WorldObjects/World/Materials/";
        private const string FirelockFbx = "Assets/Art/Models/Structures/Doors/Firelock.fbx";
        private const string FirelockGlassFbx = "Assets/Art/Models/Structures/Doors/FirelockGlass.fbx";
        private const string FirelockTiles = "Doors/FirelockVariants/";
        private const string BeaconFbx = "Assets/Art/Models/Structures/WallMounts/EmergencyBeacon.fbx";
        private const string ModelChild = "Model";
        private const string BlockerChild = "Blocker";

        /// <summary>The model sinks in two seconds; a firelock has to beat the air out of the door.</summary>
        private const float ClipSpeed = 2f;

        // Open, the shutter's top stays in view as a plate across the doorway. The model leaves it 9 cm proud of the floor;
        // this much lower, it is a 5 cm sill a body walks over.
        private const float OpenDrop = 0.04f;

        /// <summary>How far the beacon's beams lean out of the wall (radians).</summary>
        private const float BeamLean = 40f * Mathf.Deg2Rad;

        // SS14's wall lights break at a couple of blows; an APC's casing takes 20.
        private const float BeaconMaxIntegrity = 8f;

        private static readonly Vector3 BlockerCenter = new(0f, 1f, 0f);
        private static readonly Vector3 BlockerSize = new(1f, 2f, 0.5f);

        public static void Run()
        {
            RemapMaterials(FirelockFbx);
            RemapMaterials(FirelockGlassFbx);
            RemapMaterials(BeaconFbx);
            BuildFirelock("Firelock", FirelockFbx, FirelockPrefab, WireExamine("Doors/Firelock", "structures.doors.firelock", "Firelock",
                "An emergency shutter that rises out of the floor when the air beside it turns dangerous, and holds it there."));
            BuildFirelock("FirelockGlass", FirelockGlassFbx, FirelockGlassPrefab, WireExamine("Doors/FirelockGlass",
                "structures.doors.firelock_glass", "Glass Firelock",
                "An emergency shutter with a window. It rises out of the floor when the air beside it turns dangerous, and holds it there."));
            BuildFireAlarm();
            BuildBeacon(WireExamine("WallMounts/EmergencyBeacon", "structures.wall_mounts.emergency_beacon", "Emergency Beacon",
                "A rotating red light. It turns while something in the room could kill you."));

            RegisterTile(FirelockTiles + "Firelock", FirelockPrefab, tile => SetUpFirelockTile(tile, blocksVision: true));
            RegisterTile(FirelockTiles + "FirelockGlass", FirelockGlassPrefab, tile => SetUpFirelockTile(tile, blocksVision: false));
            RegisterTile("WallMounts/EmergencyBeacon", BeaconPrefab, tile => tile.layer = TileLayer.WallMountHigh);
            SS3D.Systems.Tile.Editor.VisionOccluderRecipe.SetupAll();
            // The shutter is drawn only above the floor it sinks into.
            SS3D.Systems.Furniture.Editor.AirlockDoorwayClipRecipe.SetupAll();
            DB.SaveAssets();
        }

        private static void SetUpFirelockTile(TileObjectSo tile, bool blocksVision)
        {
            tile.layer = TileLayer.Firelock;
            tile.genericType = TileObjectGenericType.Door;
            tile.blocksVision = blocksVision;
        }

        internal static void RemapMaterials(string fbx)
        {
            ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
            (string Name, string Asset)[] maps =
            {
                ("Palette05", "Palette.mat"), ("Palette05 Emission", "PaletteEmission.mat"), ("Palette05 Glass", "PaletteGlass.mat"),
            };
            foreach ((string name, string asset) in maps)
            {
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name),
                    DB.LoadAssetAtPath<Material>(MaterialFolder + asset));
            }

            importer.SaveAndReimport();
        }

        /// <summary>
        /// Two states, entered by name from <see cref="Firelock"/>: each plays its motion once and holds its end. One per
        /// model: the clips are bound by the path to the model's rig.
        /// </summary>
        private static AnimatorController BuildFirelockController(string name, string fbx)
        {
            AnimationClip source = DB.LoadAllAssetsAtPath(fbx).OfType<AnimationClip>().Single(clip => !clip.name.StartsWith("__preview"));
            AnimationClip opening = SkinnedDoorClips.WriteClip(source, DoorFolder + name + "Opening.anim", ModelChild, reverse: false, ClipSpeed);
            AnimationClip closing = SkinnedDoorClips.WriteClip(source, DoorFolder + name + "Closing.anim", ModelChild, reverse: true, ClipSpeed);
            SinkModel(opening, 0f, -OpenDrop);
            SinkModel(closing, -OpenDrop, 0f);

            string path = DoorFolder + name + "Animator.controller";
            AnimatorController controller = DB.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null)
                return controller;

            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            AnimatorState open = machine.AddState("Open");
            open.motion = opening;
            AnimatorState shut = machine.AddState("Shut");
            shut.motion = closing;
            machine.defaultState = open;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void SinkModel(AnimationClip clip, float from, float to)
        {
            AnimationCurve curve = AnimationCurve.EaseInOut(0f, from, clip.length, to);
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(ModelChild, typeof(Transform), "m_LocalPosition.y"), curve);
            EditorUtility.SetDirty(clip);
        }

        private static void BuildFirelock(string name, string fbx, string prefab, ExamineData examine)
        {
            RuntimeAnimatorController controller = BuildFirelockController(name, fbx);
            EnsureFrom(FireAlarmPrefab, prefab, name);
            Edit(prefab, root =>
            {
                StripToFixture(root);
                GameObject model = AddModel(root, fbx);
                foreach (SkinnedMeshRenderer skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    skin.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    skin.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }

                Transform old = root.transform.Find(BlockerChild);
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);

                // Its name is what the sight-occluder recipe looks for on a door that blocks sight (the solid shutter); the
                // recipe leaves the windowed one's alone.
                GameObject blocker = new(BlockerChild);
                blocker.transform.SetParent(root.transform, false);
                BoxCollider solid = blocker.AddComponent<BoxCollider>();
                solid.center = BlockerCenter;
                solid.size = BlockerSize;
                blocker.SetActive(false);

                Ensure<SS3D.Systems.Furniture.DoorwayClip>(root);
                Animator animator = Ensure<Animator>(root);
                animator.runtimeAnimatorController = controller;
                animator.avatar = null;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullCompletely;

                Object.DestroyImmediate(root.GetComponent<SimpleExaminable>());
                Set(Ensure<StructuralIntegrityExaminable>(root), ("key", examine));
                Ensure<SS3D.Systems.StructuralDamage.StructuralIntegrityPresenter>(root);
                Set(Ensure<Firelock>(root), ("_animator", animator), ("_blocker", solid));
            });
        }

        private static void BuildFireAlarm()
        {
            Edit(FireAlarmPrefab, root =>
            {
                BasicPowerConsumer consumer = Ensure<BasicPowerConsumer>(root);
                SerializedObject power = new(consumer);
                power.FindProperty("_powerConsumption").floatValue = 0.1f;
                power.FindProperty("_channel").intValue = (int)PowerChannel.Environment;
                power.ApplyModifiedPropertiesWithoutUndo();
                Ensure<ElectricDeviceAdjacencyConnector>(root);
                FitCollider(root, root.GetComponent<MeshFilter>().sharedMesh.bounds);

                SerializedObject loop = new(Ensure<AmbientLoopSource>(root));
                loop.FindProperty("_kind").intValue = (int)AmbientLoopKind.FireAlarm;
                loop.ApplyModifiedPropertiesWithoutUndo();

                FireAlarmController alarm = Ensure<FireAlarmController>(root);
                Set(alarm, ("_powerConsumer", consumer));
                SetArray(alarm, "_emissiveRenderers", root.GetComponent<MeshRenderer>());
            });
        }

        private static void BuildBeacon(ExamineData examine)
        {
            EnsureFrom(FireAlarmPrefab, BeaconPrefab, "EmergencyBeacon");
            Edit(BeaconPrefab, root =>
            {
                StripToFixture(root, keepStandoff: true);
                GameObject model = AddModel(root, BeaconFbx);
                Transform rotor = model.transform.Find("BeaconRotor");
                foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>())
                {
                    renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                }

                Bounds bounds = model.GetComponentsInChildren<MeshRenderer>().Select(renderer => renderer.bounds)
                    .Aggregate((a, b) => { a.Encapsulate(b); return a; });
                FitCollider(root, bounds);

                Light[] lights = { AddBeam(rotor, 0f), AddBeam(rotor, 180f) };
                Set(root.GetComponent<SimpleExaminable>(), ("key", examine));
                EmergencyBeacon beacon = Ensure<EmergencyBeacon>(root);
                Set(beacon, ("_rotor", rotor));
                SetArray(beacon, "_lights", lights);
                SetArray(beacon, "_emissiveRenderers", rotor.GetComponent<MeshRenderer>());

                BreakableDevice casing = Ensure<BreakableDevice>(root);
                SerializedObject device = new(casing);
                device.FindProperty("_maxIntegrity").floatValue = BeaconMaxIntegrity;
                device.ApplyModifiedPropertiesWithoutUndo();
                // The beacon drives its own lamp; pointing this at the base keeps the two off each other's glow.
                SetArray(casing, "_emissiveRenderers", model.GetComponentsInChildren<MeshRenderer>().First(r => r.transform != rotor));
            });
        }

        private static Light AddBeam(Transform rotor, float spin)
        {
            GameObject beam = new("Beam");
            beam.transform.SetParent(rotor, false);
            // Across the wall and leaning out of it, so a turn sweeps the floor, both sides of the room and the wall above.
            Vector3 aim = Quaternion.Euler(0f, 0f, spin) * new Vector3(Mathf.Cos(BeamLean), 0f, Mathf.Sin(BeamLean));
            beam.transform.SetPositionAndRotation(rotor.position + (Vector3.forward * 0.12f), Quaternion.LookRotation(aim, Vector3.forward));
            Light light = beam.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.12f, 0.06f);
            light.intensity = 18f;
            light.range = 9f;
            light.spotAngle = 65f;
            light.innerSpotAngle = 20f;
            light.shadows = LightShadows.None;
            light.enabled = false;
            return light;
        }

        // The copied fire alarm's shell: what every map object needs, and none of what makes it an alarm.
        internal static void StripToFixture(GameObject root, bool keepStandoff = false)
        {
            System.Type[] drop =
            {
                typeof(FireAlarmController), typeof(AmbientLoopSource), typeof(ElectricDeviceAdjacencyConnector), typeof(BasicPowerConsumer),
                typeof(MeshRenderer), typeof(MeshFilter), typeof(BoxCollider),
            };
            foreach (System.Type type in drop)
            {
                if (root.TryGetComponent(type, out Component component))
                    Object.DestroyImmediate(component);
            }

            if (!keepStandoff && root.TryGetComponent(out SS3D.Systems.Construction.WallMountStandoff standoff))
                Object.DestroyImmediate(standoff);
        }

        internal static GameObject AddModel(GameObject root, string fbx)
        {
            Transform old = root.transform.Find(ModelChild);
            if (old != null)
                Object.DestroyImmediate(old.gameObject);

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(DB.LoadAssetAtPath<GameObject>(fbx), root.transform);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.name = ModelChild;
            if (model.TryGetComponent(out Animator animator))
                Object.DestroyImmediate(animator);

            return model;
        }

        internal static void FitCollider(GameObject root, Bounds bounds)
        {
            BoxCollider box = Ensure<BoxCollider>(root);
            box.center = bounds.center;
            box.size = bounds.size;
        }

        internal static void EnsureFrom(string source, string path, string name)
        {
            if (DB.LoadAssetAtPath<GameObject>(path) == null)
                DB.CopyAsset(source, path);

            Edit(path, root => root.name = name);
        }

        internal static void Edit(string path, System.Action<GameObject> change)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                change(root);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        internal static ExamineData WireExamine(string assetName, string key, string title, string description)
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            StringTable table = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
            foreach ((string entryKey, string text) in new (string, string)[] { (key + ".name", title), (key + ".desc", description) })
            {
                if (table.GetEntry(entryKey) is { } entry)
                    entry.Value = text;
                else
                    table.AddEntry(entryKey, text);
            }

            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);

            ExamineData data = EnsureAsset<ExamineData>(ExamineFolder + assetName + ".asset");
            EditorUtility.CopySerialized(DB.LoadAssetAtPath<ExamineData>(ExamineFolder + "WallMounts/FireAlarm.asset"), data);
            data.name = assetName.Substring(assetName.IndexOf('/') + 1);
            data.Name = new LocalizedString("Examine", key + ".name");
            data.Description = new LocalizedString("Examine", key + ".desc");
            EditorUtility.SetDirty(data);
            return data;
        }

        internal static void RegisterTile(string assetName, string prefabPath, System.Action<TileObjectSo> setup)
        {
            string name = assetName.Substring(assetName.LastIndexOf('/') + 1);
            ObjectAssetReference reference = EnsureAsset<ObjectAssetReference>(ReferenceFolder + name + ".asset");
            reference.Id = DB.AssetPathToGUID(prefabPath);
            reference.Database = ItemsDatabaseGuid;
            EditorUtility.SetDirty(reference);

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = prefabPath;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(prefabPath);
            EditorUtility.SetDirty(database);

            TileObjectSo tile = EnsureAsset<TileObjectSo>(TileFolder + assetName + ".asset");
            tile.PrefabAsset = reference;
            setup(tile);
            EditorUtility.SetDirty(tile);
        }

        internal static T Ensure<T>(GameObject root)
            where T : Component => root.TryGetComponent(out T component) ? component : root.AddComponent<T>();

        private static T EnsureAsset<T>(string path)
            where T : ScriptableObject
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }

        internal static void Set(Object target, params (string Field, Object Value)[] values)
        {
            SerializedObject serialized = new(target);
            foreach ((string field, Object value) in values)
                serialized.FindProperty(field).objectReferenceValue = value;

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void SetArray(Object target, string field, params Object[] values)
        {
            SerializedObject serialized = new(target);
            SerializedProperty list = serialized.FindProperty(field);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
