#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.StructuralDamage.Editor
{
    /// <summary>
    /// Builds the external airlock, the heavy door between the station and space, from <c>EmergencyAirlock.fbx</c>
    /// (the owner's emergency airlock, exported by <c>Tools/export_newairlocks.py</c>). It is a copy of
    /// <c>CivillianAirlock</c> with the two sliding leaves swapped for the skinned model, which sinks into the floor as
    /// it opens. It has no door lights; its wire hatch is the model's <c>MaintPanelOff</c> blend shape, and welding it
    /// shows a bead down each side where the door meets the frame. It opens only through the Open interaction
    /// (<c>AirLockOpener._opensOnApproach</c> off) and closes on its own after <see cref="AutoCloseDelay"/>, once the
    /// doorway is clear. The airlock animator is reused through an override controller whose clips the recipe builds
    /// from the FBX's one action. It opens and closes with SS14's external airlock sounds. Tier B recipe, no MenuItem:
    /// <c>-executeMethod SS3D.Systems.StructuralDamage.Editor.ExternalAirlockSetup.RunBatch</c> or call <see cref="Run"/>.
    /// </summary>
    public static class ExternalAirlockSetup
    {
        public const string Name = "ExternalAirlock";
        public const string PrefabPath = AirlockSkinSetup.DoorFolder + Name + ".prefab";
        public const string TilePath = AirlockSkinSetup.TileFolder + "AirlockExternal.asset";
        public const float AutoCloseDelay = 6f;

        private const string Fbx = "Assets/Art/Models/Structures/Doors/EmergencyAirlock.fbx";
        private const string AirlockFbx = "Assets/Art/Models/Structures/Doors/SS13Airlocks.fbx";
        private const string HatchShape = "MaintPanelOff";
        private const string ModelChild = "Model";
        private const string BaseController = AirlockSkinSetup.DoorFolder + "AirlockAnimator.controller";
        private const string OpeningClip = AirlockSkinSetup.DoorFolder + Name + "Opening.anim";
        private const string ClosingClip = AirlockSkinSetup.DoorFolder + Name + "Closing.anim";
        private const string Controller = AirlockSkinSetup.DoorFolder + Name + "Animator.overrideController";
        private const string PaletteMaterial = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Structures/Doors/" + Name + ".asset";
        private const string ExamineKey = "structures.doors.external_airlock";
        private const string ReferencePath = "Assets/Content/Data/ObjectAssetReferences/" + Name + ".asset";
        private const string ItemsDatabase = "Assets/Content/Data/Databases/Items.asset";
        private const string ItemsDatabaseGuid = "c2644d7b34e956743a0bc485e7ca5e37";
        private const string SoundFolder = "Assets/Art/Sound/World/Airlocks/";
        private const string SoundsDatabaseGuid = "43b69e36c49203a44bf20042cd83de81";

        // The solid door rides the Top bone, the visible top edge of the door the whole way down, so it leaves
        // the doorway as the door sinks. Sized to the closed door in the prefab's space.
        private const string BlockerBone = "emergency airlock armature/bottom segment2/bottom segment/top segment";
        private static readonly Vector3 BlockerCenter = new Vector3(0f, 1.0f, 0f);
        private static readonly Vector3 BlockerSize = new Vector3(1.0f, 2.0f, 0.5f);

        // The standard door's weld bead (SS13Airlocks.fbx AirlockWeld) sits on a face 0.119 m out; this door's faces are
        // 0.262 m out. One bead down each side of each face, across the gap between door and frame.
        private const string WeldMesh = "AirlockWeld";
        private const float WeldFaceShift = 0.262f - 0.119f;
        private const float WeldSideX = 0.46f;
        private static readonly string[] WeldMarkNames = { "WeldFrontLeft", "WeldFrontRight", "WeldBackLeft", "WeldBackRight" };
        private static readonly string[] OldChildren = { "LeftDoor", "RightDoor", "WeldFront", "WeldBack" };

        public static void Run()
        {
            RemapMaterial();
            AnimationClip source = DB.LoadAllAssetsAtPath(Fbx).OfType<AnimationClip>().Single(clip => !clip.name.StartsWith("__preview"));
            AnimationClip opening = WriteClip(source, OpeningClip, reverse: false);
            AnimationClip closing = WriteClip(source, ClosingClip, reverse: true);
            AnimatorOverrideController controller = WriteController(opening, closing);
            ExamineData examine = WireExamine();
            string openSound = RegisterSound("ExternalAirlockOpen");
            string closeSound = RegisterSound("ExternalAirlockClose");
            BuildPrefab(controller, examine, openSound, closeSound);
            RegisterTile();
            // The rebuilt prefabs lose their sight boxes; glass skins must stay without (systems/fov.md Sight blockers).
            SS3D.Systems.Tile.Editor.VisionOccluderRecipe.SetupAll();
            // BuildPrefab puts the model back on Palette (and a fresh copy of the Civilian door brings its sliding clip).
            SS3D.Systems.Furniture.Editor.AirlockDoorwayClipRecipe.SetupAll();
            DB.SaveAssets();
        }

        public static void RunBatch()
        {
            Run();
            Debug.Log("[ExternalAirlockSetup] done");
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }

        private static void RemapMaterial()
        {
            ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(Fbx);
            Material palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
            AssetImporter.SourceAssetIdentifier id = new AssetImporter.SourceAssetIdentifier(typeof(Material), "Palette05");
            if (importer.GetExternalObjectMap().TryGetValue(id, out Object mapped) && mapped == palette)
                return;

            importer.AddRemap(id, palette);
            importer.SaveAndReimport();
        }

        // The FBX clip animates paths under the model root; the prefab's Animator sits one level up.
        // Closing plays the opening backwards. The exporter also bakes flat blend-shape curves; they're dropped, or the
        // animator would hold the hatch shape at 0 after the first open.
        private static AnimationClip WriteClip(AnimationClip source, string path, bool reverse)
        {
            AnimationClip clip = DB.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null)
            {
                clip = new AnimationClip();
                DB.CreateAsset(clip, path);
            }

            clip.ClearCurves();
            clip.frameRate = source.frameRate;
            float length = source.length;
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(source))
            {
                if (binding.type == typeof(SkinnedMeshRenderer))
                    continue;

                AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
                if (reverse)
                {
                    Keyframe[] keys = curve.keys.Select(key => new Keyframe(length - key.time, key.value, -key.outTangent, -key.inTangent))
                        .OrderBy(key => key.time).ToArray();
                    curve = new AnimationCurve(keys);
                }

                EditorCurveBinding moved = binding;
                moved.path = string.IsNullOrEmpty(binding.path) ? ModelChild : ModelChild + "/" + binding.path;
                AnimationUtility.SetEditorCurve(clip, moved, curve);
            }

            clip.EnsureQuaternionContinuity();
            FlattenStillChannels(clip);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        /// <summary>
        /// Cuts every channel that never moves to two keys: a bone's position, rotation or scale, and only when all its
        /// components are flat, so the motion is unchanged. The FBX bakes every frame of every channel, and most of a door's
        /// bones stand still (four fifths of the keys). Also used on the secure airlocks' clips. Returns the keys removed.
        /// </summary>
        public static int FlattenStillChannels(AnimationClip clip)
        {
            List<EditorCurveBinding> bindings = new();
            List<AnimationCurve> curves = new();
            int removed = 0;
            foreach (IGrouping<(string, System.Type, string), EditorCurveBinding> channel in AnimationUtility.GetCurveBindings(clip)
                .GroupBy(binding => (binding.path, binding.type, ChannelOf(binding.propertyName))))
            {
                List<(EditorCurveBinding Binding, AnimationCurve Curve)> parts =
                    channel.Select(binding => (binding, AnimationUtility.GetEditorCurve(clip, binding))).ToList();
                if (!parts.All(part => IsStill(part.Curve)))
                    continue;

                foreach ((EditorCurveBinding binding, AnimationCurve curve) in parts.Where(part => part.Curve.length > 2))
                {
                    Keyframe first = curve.keys[0];
                    Keyframe last = curve.keys[curve.length - 1];
                    removed += curve.length - 2;
                    bindings.Add(binding);
                    curves.Add(new AnimationCurve(new Keyframe(first.time, first.value, 0f, 0f), new Keyframe(last.time, first.value, 0f, 0f)));
                }
            }

            if (bindings.Count > 0)
                AnimationUtility.SetEditorCurves(clip, bindings.ToArray(), curves.ToArray());

            return removed;
        }

        private static string ChannelOf(string property)
        {
            int dot = property.LastIndexOf('.');
            return dot < 0 ? property : property.Substring(0, dot);
        }

        private static bool IsStill(AnimationCurve curve)
        {
            float value = curve.length > 0 ? curve.keys[0].value : 0f;
            return curve.keys.All(key => Mathf.Abs(key.value - value) <= 1e-5f);
        }

        private static AnimatorOverrideController WriteController(AnimationClip opening, AnimationClip closing)
        {
            AnimatorOverrideController controller = DB.LoadAssetAtPath<AnimatorOverrideController>(Controller);
            if (controller == null)
            {
                controller = new AnimatorOverrideController(DB.LoadAssetAtPath<RuntimeAnimatorController>(BaseController));
                DB.CreateAsset(controller, Controller);
            }

            List<KeyValuePair<AnimationClip, AnimationClip>> overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            controller.GetOverrides(overrides);
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip original = overrides[i].Key;
                AnimationClip replacement = original.name.Contains("Closing") ? closing : opening;
                overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(original, replacement);
            }

            controller.ApplyOverrides(overrides);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void BuildPrefab(AnimatorOverrideController controller, ExamineData examine, string openSound, string closeSound)
        {
            if (DB.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                DB.CopyAsset(AirlockSkinSetup.BasePrefab, PrefabPath);

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                root.name = Name;
                foreach (string leaf in OldChildren.Concat(WeldMarkNames).Append(ModelChild))
                {
                    Transform old = root.transform.Find(leaf);
                    if (old != null)
                        Object.DestroyImmediate(old.gameObject);
                }

                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(DB.LoadAssetAtPath<GameObject>(Fbx), root.transform);
                model.name = ModelChild;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                SkinnedMeshRenderer skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
                skin.sharedMaterials = new Material[] { DB.LoadAssetAtPath<Material>(PaletteMaterial) };

                GameObject blocker = new GameObject("Blocker");
                blocker.transform.SetParent(root.transform, false);
                blocker.transform.localPosition = BlockerCenter;
                blocker.transform.SetParent(model.transform.Find(BlockerBone), true);
                BoxCollider box = blocker.AddComponent<BoxCollider>();
                box.size = Vector3.Scale(BlockerSize, InverseScale(blocker.transform.lossyScale));

                Animator animator = root.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.avatar = null;

                SerializedObject opener = new SerializedObject(root.GetComponent<AirLockOpener>());
                opener.FindProperty("_opensOnApproach").boolValue = false;
                opener.FindProperty("_autoCloseDelay").floatValue = AutoCloseDelay;
                opener.FindProperty("_openSoundId").stringValue = openSound;
                opener.FindProperty("_closeSoundId").stringValue = closeSound;
                opener.FindProperty("_meshesToColor").ClearArray();
                opener.FindProperty("_skinnedMeshesToColor").ClearArray();
                GameObject[] welds = BuildWeldMarks(root);
                SerializedProperty weldList = opener.FindProperty("_weldMarks");
                weldList.arraySize = welds.Length;
                for (int i = 0; i < welds.Length; i++)
                    weldList.GetArrayElementAtIndex(i).objectReferenceValue = welds[i];
                opener.ApplyModifiedPropertiesWithoutUndo();

                // The wire hatch is a blend shape on the door itself, not a cover mesh.
                SerializedObject hatch = new SerializedObject(root.GetComponent<SS3D.Systems.Engineering.MaintenancePanel>());
                hatch.FindProperty("_covers").ClearArray();
                hatch.FindProperty("_shapeRenderer").objectReferenceValue = skin;
                hatch.FindProperty("_openShapeName").stringValue = HatchShape;
                hatch.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject visual = new SerializedObject(root.GetComponent<ConsumerPowerVisual>());
                visual.FindProperty("_panelIndicators").ClearArray();
                visual.ApplyModifiedPropertiesWithoutUndo();

                // Room access decides; an unassigned external airlock is public.
                SerializedObject gate = new SerializedObject(root.GetComponent<AirLockAccessGate>());
                gate.FindProperty("_fallbackRequiredAccessBits").ulongValue = 0;
                gate.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject examinable = new SerializedObject(root.GetComponent<StructuralIntegrityExaminable>());
                examinable.FindProperty("key").objectReferenceValue = examine;
                examinable.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // SS14's airlock_ext_open/close (see Assets/Art/Sound/ATTRIBUTIONS.md), in the Sounds database.
        private static string RegisterSound(string name)
        {
            string path = SoundFolder + name + ".ogg";
            AudioImporter importer = (AudioImporter)AssetImporter.GetAtPath(path);
            if (!importer.forceToMono)
            {
                importer.forceToMono = true;
                importer.SaveAndReimport();
            }

            return ExplosivePrefabSetup.Reference(name, path, "Sounds", SoundsDatabaseGuid).Id;
        }

        private static Vector3 InverseScale(Vector3 scale) => new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);

        /// <summary>The weld beads, hidden until the door is welded shut.</summary>
        private static GameObject[] BuildWeldMarks(GameObject root)
        {
            Mesh mesh = DB.LoadAllAssetsAtPath(AirlockFbx).OfType<Mesh>().Single(candidate => candidate.name == WeldMesh);
            Material palette = DB.LoadAssetAtPath<Material>(PaletteMaterial);
            GameObject[] marks = new GameObject[WeldMarkNames.Length];
            for (int i = 0; i < marks.Length; i++)
            {
                bool back = i >= 2;
                float side = i % 2 == 0 ? -WeldSideX : WeldSideX;
                GameObject mark = new GameObject(WeldMarkNames[i]);
                mark.transform.SetParent(root.transform, false);
                mark.transform.localRotation = Quaternion.Euler(0f, back ? 180f : 0f, 0f);
                mark.transform.localPosition = mark.transform.localRotation * new Vector3(side, 0f, WeldFaceShift);
                mark.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = mark.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = palette;
                // Station structures keep probes off (SrpBatcherInstancingTests).
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                mark.SetActive(false);
                marks[i] = mark;
            }

            return marks;
        }

        private static ExamineData WireExamine()
        {
            const string title = "External Airlock";
            const string description = "A heavy airlock that seals the station off from space. It opens only when someone works it "
                + "by hand, sinking into the floor, and shuts again on its own once the doorway is clear.";
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            StringTable table = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
            if (table.GetEntry(ExamineKey + ".name") is { } nameEntry) nameEntry.Value = title; else table.AddEntry(ExamineKey + ".name", title);
            if (table.GetEntry(ExamineKey + ".desc") is { } descEntry) descEntry.Value = description; else table.AddEntry(ExamineKey + ".desc", description);
            EditorUtility.SetDirty(table);
            EditorUtility.SetDirty(table.SharedData);

            ExamineData baseData = DB.LoadAssetAtPath<ExamineData>("Assets/Content/Data/Examine/String/Structures/Doors/CivilianAirlock.asset");
            ExamineData data = Ensure<ExamineData>(ExaminePath);
            EditorUtility.CopySerialized(baseData, data);
            data.name = Name;
            data.Name = new LocalizedString("Examine", ExamineKey + ".name");
            data.Description = new LocalizedString("Examine", ExamineKey + ".desc");
            EditorUtility.SetDirty(data);
            return data;
        }

        private static void RegisterTile()
        {
            ObjectAssetReference reference = Ensure<ObjectAssetReference>(ReferencePath);
            reference.Id = DB.AssetPathToGUID(PrefabPath);
            reference.Database = ItemsDatabaseGuid;
            EditorUtility.SetDirty(reference);

            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabase);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = PrefabPath;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(PrefabPath);
            EditorUtility.SetDirty(database);

            // Health, layer and type follow the Civilian door; solid, so it blocks sight.
            TileObjectSo baseTile = DB.LoadAssetAtPath<TileObjectSo>(AirlockSkinSetup.TileFolder + "CivilianAirlockVariants/AirlockCivilian.asset");
            TileObjectSo tile = Ensure<TileObjectSo>(TilePath);
            EditorUtility.CopySerialized(baseTile, tile);
            tile.name = "AirlockExternal";
            tile.PrefabAsset = reference;
            tile.blocksVision = true;
            EditorUtility.SetDirty(tile);
        }

        private static T Ensure<T>(string path) where T : ScriptableObject
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null)
                return asset;

            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }
    }
}
#endif
