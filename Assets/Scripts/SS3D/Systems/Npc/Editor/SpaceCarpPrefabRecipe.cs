using FishNet.Component.Transforming;
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Selection;
using SS3D.Systems.Vision;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md): builds the space carp from its model, its animator controller, its
    /// profile and examine text, registers it with FishNet and the <see cref="NpcCatalog"/>. Safe to rerun; it rebuilds the
    /// prefab, and the controller only when that is missing.
    /// </summary>
    public static class SpaceCarpPrefabRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Fauna/SpaceCarp";
        public const string PrefabPath = Folder + "/SpaceCarp.prefab";
        public const string ProfilePath = Folder + "/SpaceCarpProfile.asset";
        public const string ModelPath = "Assets/Art/Models/Entities/Creatures/Aliens/Xenobiology/SpaceCarp.fbx";
        public const string ControllerPath = Folder + "/SpaceCarpAnimator.controller";
        public const string ExaminePath = "Assets/Content/Data/Examine/String/Entities/Fauna/SpaceCarp.asset";
        public const string CatalogPath = "Assets/Resources/NpcCatalog.asset";
        private const string FishNetPrefabs = "Assets/DefaultPrefabObjects.asset";
        private const string ExamineTable = "Examine";
        private const string NameKey = "entities.fauna.space_carp.name";
        private const string DescKey = "entities.fauna.space_carp.desc";

        /// <summary>The model's pivot is behind its eyes; this brings its middle over the collider.</summary>
        private const float ModelForwardOffset = 0.2f;

        /// <summary>The bite's contact frame, 0.25 s into the clip, plays at the end of <see cref="NpcProfile.BiteWindup"/>.</summary>
        private const float AttackContactSeconds = 0.25f;

        public static void SetupAll()
        {
            EnsureFolder(Folder);
            EnsureFolder("Assets/Content/Data/Examine/String/Entities/Fauna");
            NpcProfile profile = LoadOrCreate<NpcProfile>(ProfilePath);
            AnimatorController controller = EnsureController(profile);
            ExamineData examine = EnsureExamine();
            GameObject prefab = BuildPrefab(profile, controller, examine);
            RegisterFishNet(prefab.GetComponent<NetworkObject>());
            RegisterCatalog(prefab.GetComponent<NpcActor>());
            AssetDatabase.SaveAssets();
            Debug.Log($"[SpaceCarpPrefabRecipe] Built {PrefabPath}");
        }

        private static GameObject BuildPrefab(NpcProfile profile, RuntimeAnimatorController controller, ExamineData examine)
        {
            GameObject root = new("SpaceCarp") { layer = LayerMask.NameToLayer("Characters") };
            try
            {
                root.AddComponent<NetworkObject>();
                Rigidbody body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.None;
                SphereCollider collider = root.AddComponent<SphereCollider>();
                collider.radius = profile.BodyRadius;

                NetworkTransform networkTransform = root.AddComponent<NetworkTransform>();
                SerializedObject transformSo = new(networkTransform);
                transformSo.FindProperty("_clientAuthoritative").boolValue = false;
                transformSo.FindProperty("_synchronizeScale").boolValue = false;
                transformSo.ApplyModifiedPropertiesWithoutUndo();

                root.AddComponent<NpcHealth>();
                root.AddComponent<NpcFlyerMover>();
                NpcActor actor = root.AddComponent<NpcActor>();
                SetField(actor, "_profile", profile);
                root.AddComponent<VisionCulledBody>();
                root.AddComponent<AirlockDoorwayBlocker>();

                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
                GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Visual";
                visual.transform.localPosition = Vector3.forward * ModelForwardOffset;
                SetLayer(visual.transform, root.layer);
                Animator animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                NpcAnimationDriver driver = root.AddComponent<NpcAnimationDriver>();
                SetField(driver, "_animator", animator);

                root.AddComponent<Selectable>();
                root.AddComponent<Draggable>(); // NpcHealth locks it until the carp is dead.
                SimpleExaminable examinable = root.AddComponent<SimpleExaminable>();
                SetField(examinable, "key", examine);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                RebuildNetworkBehaviours(saved.GetComponent<NetworkObject>());
                PrefabUtility.SavePrefabAsset(saved);
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Swimming blends with speed; a bite and a flinch interrupt it, though a flinch never hides a bite; death stays.
        /// The parameters are <see cref="NpcAnimationDriver"/>'s.
        /// </summary>
        private static AnimatorController EnsureController(NpcProfile profile)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
            {
                return controller;
            }

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Bite", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);

            AnimatorState swim = controller.CreateBlendTreeInController("Swim", out BlendTree tree);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(Clip("Idle"), 0f);
            tree.AddChild(Clip("Swim"), profile.CruiseSpeed);
            tree.AddChild(Clip("Burst"), profile.ChaseSpeed);

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            machine.defaultState = swim;
            AnimatorState attack = AddState(machine, "Attack", swim);
            attack.speed = AttackContactSeconds / profile.BiteWindup;
            AnimatorState hit = AddState(machine, "Hit", swim);
            AnimatorState death = AddState(machine, "Death", null);

            // Death first: a bite's trigger from the same frame must not win over it.
            AnimatorStateTransition dies = FromAny(machine, death);
            dies.AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            AnimatorStateTransition bites = FromAny(machine, attack);
            bites.AddCondition(AnimatorConditionMode.If, 0f, "Bite");
            bites.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            AnimatorStateTransition flinches = swim.AddTransition(hit);
            flinches.hasExitTime = false;
            flinches.duration = 0.05f;
            flinches.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            flinches.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorState AddState(AnimatorStateMachine machine, string clip, AnimatorState next)
        {
            AnimatorState state = machine.AddState(clip);
            state.motion = Clip(clip);
            if (next != null)
            {
                AnimatorStateTransition back = state.AddTransition(next);
                back.hasExitTime = true;
                back.exitTime = 0.9f;
                back.duration = 0.1f;
            }

            return state;
        }

        private static AnimatorStateTransition FromAny(AnimatorStateMachine machine, AnimatorState to)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(to);
            transition.hasExitTime = false;
            transition.duration = 0.05f;
            transition.canTransitionToSelf = false;
            return transition;
        }

        private static AnimationClip Clip(string name)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
            {
                if (asset is AnimationClip clip && clip.name == name)
                {
                    return clip;
                }
            }

            throw new System.InvalidOperationException($"{ModelPath} has no clip called {name}");
        }

        private static void SetLayer(Transform root, int layer)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        private static ExamineData EnsureExamine()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(ExamineTable);
            if (collection != null && collection.GetTable(new UnityEngine.Localization.LocaleIdentifier("en")) is StringTable english)
            {
                Upsert(english, NameKey, "space carp");
                Upsert(english, DescKey, "A ferocious, fang-bearing creature that resembles a fish.");
                EditorUtility.SetDirty(english);
                EditorUtility.SetDirty(collection.SharedData);
            }

            ExamineData data = LoadOrCreate<ExamineData>(ExaminePath);
            data.Name = new LocalizedString(ExamineTable, NameKey);
            data.Description = new LocalizedString(ExamineTable, DescKey);
            EditorUtility.SetDirty(data);
            return data;
        }

        private static void Upsert(StringTable table, string key, string value)
        {
            StringTableEntry entry = table.GetEntry(key);
            if (entry == null)
            {
                table.AddEntry(key, value);
                return;
            }

            entry.Value = value;
        }

        private static void RegisterFishNet(NetworkObject networkObject)
        {
            DefaultPrefabObjects prefabs = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(FishNetPrefabs);
            if (prefabs == null)
            {
                Debug.LogError($"[SpaceCarpPrefabRecipe] No {FishNetPrefabs}");
                return;
            }

            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                if (prefabs.GetObject(true, i) == networkObject)
                {
                    return;
                }
            }

            prefabs.AddObject(networkObject, true);
            EditorUtility.SetDirty(prefabs);
        }

        private static void RegisterCatalog(NpcActor carp)
        {
            EnsureFolder("Assets/Resources");
            NpcCatalog catalog = LoadOrCreate<NpcCatalog>(CatalogPath);
            List<NpcCatalog.Entry> entries = new();
            foreach (NpcCatalog.Entry entry in catalog.Entries)
            {
                if (entry.Id != "carp")
                {
                    entries.Add(entry);
                }
            }

            entries.Add(new NpcCatalog.Entry { Id = "carp", Prefab = carp });
            catalog.SetEntries(entries);
            EditorUtility.SetDirty(catalog);
        }

        /// <summary>FishNet's UpdateNetworkBehaviours for a prefab asset (DualGridWallPrefabRecipe does the same).</summary>
        private static void RebuildNetworkBehaviours(NetworkObject networkObject)
        {
            NetworkBehaviour[] behaviours = networkObject.GetComponentsInChildren<NetworkBehaviour>(true);
            SerializedObject nobSo = new(networkObject);
            SerializedProperty listProp = nobSo.FindProperty("NetworkBehaviours") ?? nobSo.FindProperty("_networkBehaviours");
            listProp.arraySize = behaviours.Length;
            for (int i = 0; i < behaviours.Length; i++)
            {
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = behaviours[i];
                SerializedObject behaviourSo = new(behaviours[i]);
                behaviourSo.FindProperty("_addedNetworkObject").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_networkObjectCache").objectReferenceValue = networkObject;
                behaviourSo.FindProperty("_componentIndexCache").intValue = i;
                behaviourSo.ApplyModifiedPropertiesWithoutUndo();
            }

            nobSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetField(Object target, string field, Object value)
        {
            SerializedObject so = new(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static T LoadOrCreate<T>(string path)
            where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }

    /// <summary>The NPC domain's "Run All" entry (tier B): every NPC prefab recipe.</summary>
    public static class NpcPrefabRecipes
    {
        [MenuItem("SS3D/NPC/Run All NPC Prefab Recipes")]
        public static void RunAll() => SpaceCarpPrefabRecipe.SetupAll();
    }
}
