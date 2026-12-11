using FishNet.Component.Transforming;
using FishNet.Managing.Object;
using FishNet.Object;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Selection;
using SS3D.Systems.Vision;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace SS3D.Systems.Npc.Editor
{
    /// <summary>
    /// Tier-B recipe (2026-07_editor-tooling-tiers.md): builds the space carp placeholder from primitives, its profile and
    /// examine text, registers it with FishNet and the <see cref="NpcCatalog"/>. Safe to rerun; it rebuilds the prefab.
    /// The owner's animated carp replaces the <c>Visual</c> child (npc-foundation-carp plan, animation contract).
    /// </summary>
    public static class SpaceCarpPrefabRecipe
    {
        public const string Folder = "Assets/Content/WorldObjects/Entities/Fauna/SpaceCarp";
        public const string PrefabPath = Folder + "/SpaceCarp.prefab";
        public const string ProfilePath = Folder + "/SpaceCarpProfile.asset";
        public const string MaterialPath = Folder + "/SpaceCarpPlaceholder.mat";
        public const string ExaminePath = "Assets/Content/Data/Examine/String/Entities/Fauna/SpaceCarp.asset";
        public const string CatalogPath = "Assets/Resources/NpcCatalog.asset";
        private const string FishNetPrefabs = "Assets/DefaultPrefabObjects.asset";
        private const string ExamineTable = "Examine";
        private const string NameKey = "entities.fauna.space_carp.name";
        private const string DescKey = "entities.fauna.space_carp.desc";

        /// <summary>SS13's carp are purple.</summary>
        private static readonly Color CarpColour = new(0.45f, 0.25f, 0.6f);

        public static void SetupAll()
        {
            EnsureFolder(Folder);
            EnsureFolder("Assets/Content/Data/Examine/String/Entities/Fauna");
            NpcProfile profile = LoadOrCreate<NpcProfile>(ProfilePath);
            Material material = EnsureMaterial();
            ExamineData examine = EnsureExamine();
            GameObject prefab = BuildPrefab(profile, material, examine);
            RegisterFishNet(prefab.GetComponent<NetworkObject>());
            RegisterCatalog(prefab.GetComponent<NpcActor>());
            AssetDatabase.SaveAssets();
            Debug.Log($"[SpaceCarpPrefabRecipe] Built {PrefabPath}");
        }

        private static GameObject BuildPrefab(NpcProfile profile, Material material, ExamineData examine)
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

                GameObject visual = new("Visual");
                visual.transform.SetParent(root.transform, false);
                ProceduralSwim swim = visual.AddComponent<ProceduralSwim>();
                BuildPlaceholderModel(visual.transform, material);

                NpcAnimationDriver driver = root.AddComponent<NpcAnimationDriver>();
                SetField(driver, "_procedural", swim);

                root.AddComponent<Selectable>();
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

        /// <summary>A fish-ish shape: a long body, a tail fin, two side fins and a jaw, all one colour. No colliders.</summary>
        private static void BuildPlaceholderModel(Transform visual, Material material)
        {
            Part(visual, PrimitiveType.Capsule, "Body", new Vector3(0f, 0f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.45f, 0.4f, 0.32f), material);
            Part(visual, PrimitiveType.Cube, "Tail", new Vector3(0f, 0f, -0.48f), new Vector3(0f, 0f, 0f), new Vector3(0.04f, 0.35f, 0.22f), material);
            Part(visual, PrimitiveType.Cube, "FinLeft", new Vector3(-0.2f, -0.05f, 0.02f), new Vector3(0f, 0f, 30f), new Vector3(0.2f, 0.03f, 0.14f), material);
            Part(visual, PrimitiveType.Cube, "FinRight", new Vector3(0.2f, -0.05f, 0.02f), new Vector3(0f, 0f, -30f), new Vector3(0.2f, 0.03f, 0.14f), material);
            Part(visual, PrimitiveType.Cube, "DorsalFin", new Vector3(0f, 0.2f, -0.05f), new Vector3(-20f, 0f, 0f), new Vector3(0.03f, 0.15f, 0.22f), material);
            Part(visual, PrimitiveType.Cube, "Jaw", new Vector3(0f, -0.07f, 0.36f), new Vector3(15f, 0f, 0f), new Vector3(0.22f, 0.05f, 0.14f), material);
        }

        private static void Part(Transform parent, PrimitiveType type, string name, Vector3 position, Vector3 euler, Vector3 scale,
            Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            Object.DestroyImmediate(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;
            part.layer = parent.gameObject.layer;
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        private static Material EnsureMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.SetColor("_BaseColor", CarpColour);
            material.SetFloat("_Smoothness", 0.6f);
            EditorUtility.SetDirty(material);
            return material;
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
