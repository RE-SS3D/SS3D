using FishNet.Component.Transforming;
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Selection;
using SS3D.Systems.Vision;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>The shape of a creature's hit collider on its root.</summary>
    public enum NpcColliderShape
    {
        Sphere = 0,

        /// <summary>Lying along the body (Z), for something long and low: a corgi, a rat.</summary>
        Capsule = 1,
    }

    /// <summary>What one creature's recipe hands <see cref="NpcPrefabBuilder"/>.</summary>
    public sealed class NpcPrefabSpec
    {
        /// <summary>Prefab and root name, also the stem of the profile, controller and examine asset names.</summary>
        public string Name;

        public string Folder;
        public string ModelPath;

        /// <summary>
        /// What an admin types (<c>spawnnpc &lt;id&gt;</c>); also the map editor's creature id. Null: the recipe registers it
        /// itself, as one of an id's looks (<see cref="NpcPrefabBuilder.RegisterCatalog"/>).
        /// </summary>
        public string CatalogId;

        /// <summary>Its catalog entry's map editor glyph (an SVG under <c>Art/Icons</c>). Null: the Creatures tab's piranha.</summary>
        public string IconPath;

        /// <summary>The examine keys' stem: <c>entities.fauna.&lt;stem&gt;.name</c> and <c>.desc</c>.</summary>
        public string ExamineKey;
        public string ExamineName;
        public string ExamineDescription;

        /// <summary>Where the model sits under the root, so its middle is over the collider.</summary>
        public Vector3 ModelOffset;

        /// <summary>The model's scale under the root: a hostile rat is a bigger rat. The collider fields are not scaled.</summary>
        public float ModelScale = 1f;

        public NpcColliderShape Collider = NpcColliderShape.Sphere;

        /// <summary>Capsule only: its middle above the root (the root stands on the floor) and its length along Z.</summary>
        public Vector3 ColliderCenter;
        public float ColliderLength;

        /// <summary>Fills a newly made profile; an existing one is left as tuned. Null leaves the class defaults.</summary>
        public Action<NpcProfile> InitProfile;

        /// <summary>Builds the Animator controller when the asset is missing; the clip lookup reads the model's clips.</summary>
        public Action<AnimatorController, NpcProfile, Func<string, AnimationClip>> BuildController;

        /// <summary>The controller's stem when several creatures share one model's (Ian and the corgi). Null: <see cref="Name"/>.</summary>
        public string ControllerName;

        public string PrefabPath => $"{Folder}/{Name}.prefab";
        public string ProfilePath => $"{Folder}/{Name}Profile.asset";
        public string ControllerPath => $"{Folder}/{ControllerName ?? Name}Animator.controller";
        public string ExaminePath => $"{NpcPrefabBuilder.ExamineFolder}/{Name}.asset";
    }

    /// <summary>
    /// Tier-B builder (2026-07_editor-tooling-tiers.md) every NPC recipe shares: model, Animator controller (kept by GUID
    /// once made), colliders, NetworkObject and NetworkTransform, profile, examine text, FishNet and <see cref="NpcCatalog"/>
    /// registration. Safe to rerun: it rebuilds the prefab, and the controller and profile only when missing.
    /// </summary>
    public static class NpcPrefabBuilder
    {
        public const string CatalogPath = "Assets/Resources/NpcCatalog.asset";
        public const string ExamineFolder = "Assets/Content/Data/Examine/String/Entities/Fauna";
        private const string FishNetPrefabs = "Assets/DefaultPrefabObjects.asset";
        private const string ExamineTable = "Examine";
        private const string HeartPath = "Assets/Art/Icons/Heroicons/Solid/Heart.png";

        /// <summary>Builds the prefab and registers it. Returns the saved prefab's actor.</summary>
        public static NpcActor Build(NpcPrefabSpec spec)
        {
            EnsureFolder(spec.Folder);
            EnsureFolder(ExamineFolder);
            NpcProfile profile = AssetDatabase.LoadAssetAtPath<NpcProfile>(spec.ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<NpcProfile>();
                spec.InitProfile?.Invoke(profile);
                AssetDatabase.CreateAsset(profile, spec.ProfilePath);
            }

            AnimatorController controller = EnsureController(spec, profile);
            ExamineData examine = EnsureExamine(spec);
            GameObject prefab = BuildPrefab(spec, profile, controller, examine);
            RegisterFishNet(prefab.GetComponent<NetworkObject>());
            NpcActor actor = prefab.GetComponent<NpcActor>();
            if (!string.IsNullOrEmpty(spec.CatalogId))
            {
                RegisterCatalog(spec.CatalogId, LoadIcon(spec.IconPath), actor);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[NpcPrefabBuilder] Built {spec.PrefabPath}");
            return actor;
        }

        private static GameObject BuildPrefab(NpcPrefabSpec spec, NpcProfile profile, RuntimeAnimatorController controller,
            ExamineData examine)
        {
            GameObject root = new(spec.Name) { layer = LayerMask.NameToLayer("Characters") };
            try
            {
                root.AddComponent<NetworkObject>();
                Rigidbody body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.None;
                AddCollider(spec, profile, root);

                NetworkTransform networkTransform = root.AddComponent<NetworkTransform>();
                SerializedObject transformSo = new(networkTransform);
                transformSo.FindProperty("_clientAuthoritative").boolValue = false;
                transformSo.FindProperty("_synchronizeScale").boolValue = false;
                transformSo.ApplyModifiedPropertiesWithoutUndo();

                root.AddComponent<NpcHealth>();
                root.AddComponent<NpcMover>();
                NpcActor actor = root.AddComponent<NpcActor>();
                SetField(actor, "_profile", profile);
                root.AddComponent<VisionCulledBody>();
                if (profile.Solid)
                {
                    root.AddComponent<AirlockDoorwayBlocker>(); // A rat underfoot doesn't hold an airlock (npcs.md §8).
                }

                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(spec.ModelPath);
                GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
                visual.name = "Visual";
                visual.transform.localPosition = spec.ModelOffset;
                visual.transform.localScale = Vector3.one * spec.ModelScale;
                SetLayer(visual.transform, root.layer);
                if (!visual.TryGetComponent(out Animator animator))
                {
                    animator = visual.AddComponent<Animator>();
                }

                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                NpcAnimationDriver driver = root.AddComponent<NpcAnimationDriver>();
                SetField(driver, "_animator", animator);

                if (profile.Temperament == NpcTemperament.Pet)
                {
                    NpcPetHeart heart = root.AddComponent<NpcPetHeart>();
                    SetField(heart, "_heart", AssetDatabase.LoadAssetAtPath<Texture2D>(HeartPath));
                }

                root.AddComponent<Selectable>();
                if (profile.Solid)
                {
                    // NpcHealth locks it until the creature is dead. A rat's corpse turns into an item instead, and a
                    // Draggable would hold an airlock open over it.
                    root.AddComponent<Draggable>();
                }
                SimpleExaminable examinable = root.AddComponent<SimpleExaminable>();
                SetField(examinable, "key", examine);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, spec.PrefabPath);
                RebuildNetworkBehaviours(saved.GetComponent<NetworkObject>());
                PrefabUtility.SavePrefabAsset(saved);
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AddCollider(NpcPrefabSpec spec, NpcProfile profile, GameObject root)
        {
            if (spec.Collider == NpcColliderShape.Sphere)
            {
                SphereCollider sphere = root.AddComponent<SphereCollider>();
                sphere.radius = profile.BodyRadius;
                return;
            }

            CapsuleCollider capsule = root.AddComponent<CapsuleCollider>();
            capsule.direction = 2;
            capsule.radius = profile.BodyRadius;
            capsule.height = Mathf.Max(spec.ColliderLength, profile.BodyRadius * 2f);
            capsule.center = spec.ColliderCenter;
        }

        private static AnimatorController EnsureController(NpcPrefabSpec spec, NpcProfile profile)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(spec.ControllerPath);
            if (controller != null)
            {
                return controller;
            }

            controller = AnimatorController.CreateAnimatorControllerAtPath(spec.ControllerPath);
            spec.BuildController(controller, profile, clipName => Clip(spec.ModelPath, clipName));
            EditorUtility.SetDirty(controller);
            return controller;
        }

        /// <summary>
        /// The parameters <see cref="NpcAnimationDriver"/> drives: <c>Speed</c>, triggers <c>Bite</c> and <c>Hit</c>, bool
        /// <c>Dead</c>.
        /// </summary>
        public static void AddDriverParameters(AnimatorController controller)
        {
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Bite", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("Dead", AnimatorControllerParameterType.Bool);
        }

        /// <summary>
        /// The shared layout: <paramref name="locomotion"/> blends on Speed; a bite and a flinch interrupt it, though a
        /// flinch never hides a bite; death stays. Death's transition comes first, so a bite's trigger from the same frame
        /// can't win over it.
        /// </summary>
        public static void AddActions(AnimatorStateMachine machine, AnimatorState locomotion, AnimationClip attackClip,
            float attackSpeed, AnimationClip hitClip, AnimationClip deathClip)
        {
            machine.defaultState = locomotion;
            AnimatorState attack = AddState(machine, attackClip, locomotion);
            attack.speed = attackSpeed;
            AnimatorState hit = AddState(machine, hitClip, locomotion);
            AnimatorState death = AddState(machine, deathClip, null);

            AnimatorStateTransition dies = FromAny(machine, death);
            dies.AddCondition(AnimatorConditionMode.If, 0f, "Dead");
            AnimatorStateTransition bites = FromAny(machine, attack);
            bites.AddCondition(AnimatorConditionMode.If, 0f, "Bite");
            bites.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
            AnimatorStateTransition flinches = locomotion.AddTransition(hit);
            flinches.hasExitTime = false;
            flinches.duration = 0.05f;
            flinches.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
            flinches.AddCondition(AnimatorConditionMode.IfNot, 0f, "Dead");
        }

        private static AnimatorState AddState(AnimatorStateMachine machine, AnimationClip clip, AnimatorState next)
        {
            AnimatorState state = machine.AddState(clip.name);
            state.motion = clip;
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

        private static AnimationClip Clip(string modelPath, string name)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            {
                if (asset is AnimationClip clip && clip.name == name)
                {
                    return clip;
                }
            }

            throw new InvalidOperationException($"{modelPath} has no clip called {name}");
        }

        private static void SetLayer(Transform root, int layer)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        private static ExamineData EnsureExamine(NpcPrefabSpec spec)
        {
            string nameKey = $"entities.fauna.{spec.ExamineKey}.name";
            string descKey = $"entities.fauna.{spec.ExamineKey}.desc";
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(ExamineTable);
            if (collection != null && collection.GetTable(new LocaleIdentifier("en")) is StringTable english)
            {
                Upsert(english, nameKey, spec.ExamineName);
                Upsert(english, descKey, spec.ExamineDescription);
                EditorUtility.SetDirty(english);
                EditorUtility.SetDirty(collection.SharedData);
            }

            ExamineData data = AssetDatabase.LoadAssetAtPath<ExamineData>(spec.ExaminePath);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<ExamineData>();
                AssetDatabase.CreateAsset(data, spec.ExaminePath);
            }

            data.Name = new LocalizedString(ExamineTable, nameKey);
            data.Description = new LocalizedString(ExamineTable, descKey);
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
                Debug.LogError($"[NpcPrefabBuilder] No {FishNetPrefabs}");
                return;
            }

            SetAssetPathHash(networkObject);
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

        /// <summary>
        /// A rebuilt prefab comes back with no AssetPathHash, which FishNet only sets when it regenerates its prefab list;
        /// until then a spawn fails. Same hash as <c>DefaultPrefabObjects.SetAssetPathHashes</c>: the lower-cased path and
        /// name, letters and digits only.
        /// </summary>
        private static void SetAssetPathHash(NetworkObject networkObject)
        {
            string pathAndName = $"{AssetDatabase.GetAssetPath(networkObject.gameObject)}{networkObject.gameObject.name}"
                .Trim().ToLowerInvariant();
            System.Text.StringBuilder kept = new();
            foreach (char c in pathAndName)
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
                {
                    kept.Append(c);
                }
            }

            ulong hash = GameKit.Dependencies.Utilities.Hashing.GetStableHashU64(kept.ToString());
            if (networkObject.AssetPathHash != hash)
            {
                networkObject.SetAssetPathHash(hash);
                EditorUtility.SetDirty(networkObject);
                PrefabUtility.SavePrefabAsset(networkObject.gameObject);
            }
        }

        /// <summary>The glyph at <paramref name="path"/>; null for none.</summary>
        public static VectorImage LoadIcon(string path) =>
            string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<VectorImage>(path);

        /// <summary>
        /// Replaces <paramref name="id"/>'s entry, keeping the others in their order and adding a new one last.
        /// <paramref name="variants"/> are other looks a spawn picks between (<see cref="NpcCatalog.TryGet"/>).
        /// </summary>
        public static void RegisterCatalog(string id, VectorImage icon, NpcActor prefab, params NpcActor[] variants)
        {
            EnsureFolder("Assets/Resources");
            NpcCatalog catalog = AssetDatabase.LoadAssetAtPath<NpcCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<NpcCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }

            List<NpcCatalog.Entry> entries = new();
            bool replaced = false;
            foreach (NpcCatalog.Entry entry in catalog.Entries)
            {
                if (entry.Id == id)
                {
                    entries.Add(new NpcCatalog.Entry { Id = id, Prefab = prefab, Variants = variants, Icon = icon });
                    replaced = true;
                }
                else
                {
                    entries.Add(entry);
                }
            }

            if (!replaced)
            {
                entries.Add(new NpcCatalog.Entry { Id = id, Prefab = prefab, Variants = variants, Icon = icon });
            }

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

        public static void EnsureFolder(string path)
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
}
