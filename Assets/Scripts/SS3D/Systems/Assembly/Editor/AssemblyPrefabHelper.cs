#if UNITY_EDITOR
using System;
using System.IO;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Shared idempotent helpers for assembly Tier-B prefab recipes: folder creation, prefab variant/copy creation,
    /// ObjectAssetReference + TileObjectSo/ItemObjectSo + Addressables + Items database registration, and ExamineData wiring.
    /// </summary>
    public static class AssemblyPrefabHelper
    {
        public const string ReferenceFolder = "Assets/Content/Data/ObjectAssetReferences/";
        public const string ItemsDatabasePath = "Assets/Content/Data/Databases/Items.asset";

        public static void EnsureFolder(string assetFolderPath)
        {
            string normalized = assetFolderPath.Replace('\\', '/').TrimEnd('/');
            if (DB.IsValidFolder(normalized))
            {
                return;
            }

            string parent = Path.GetDirectoryName(normalized)?.Replace('\\', '/');
            string leaf = Path.GetFileName(normalized);
            if (!string.IsNullOrEmpty(parent) && !DB.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
            {
                DB.CreateFolder(parent, leaf);
            }
        }

        public static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            EnsureFolder(Path.GetDirectoryName(path));
            T existing = DB.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                return existing;
            }

            T created = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(created, path);
            return created;
        }

        public static bool EnsureVariantPrefab(string sourcePath, string targetPath, string rootName)
        {
            EnsureFolder(Path.GetDirectoryName(targetPath));
            if (DB.LoadAssetAtPath<GameObject>(targetPath) != null)
            {
                return false;
            }

            GameObject source = DB.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null)
            {
                Debug.LogError($"[AssemblyPrefabHelper] Missing source prefab: {sourcePath}");
                return false;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            try
            {
                instance.name = rootName;
                PrefabUtility.SaveAsPrefabAsset(instance, targetPath);
                return true;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        public static bool EnsureCopiedPrefab(string sourcePath, string targetPath)
        {
            EnsureFolder(Path.GetDirectoryName(targetPath));
            if (DB.LoadAssetAtPath<GameObject>(targetPath) != null)
            {
                return false;
            }

            if (!DB.CopyAsset(sourcePath, targetPath))
            {
                Debug.LogError($"[AssemblyPrefabHelper] Could not copy {sourcePath} to {targetPath}");
                return false;
            }

            return true;
        }

        public static ObjectAssetReference RegisterPrefab(string prefabPath, string assetName)
        {
            string guid = DB.AssetPathToGUID(prefabPath);
            SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabasePath);

            ObjectAssetReference reference = EnsureAsset<ObjectAssetReference>(ReferenceFolder + assetName + ".asset");
            reference.Id = guid;
            if (database != null)
            {
                reference.Database = database.DatabaseID;
            }

            EditorUtility.SetDirty(reference);

            if (database != null && database.AssetGroup != null)
            {
                AddressableAssetSettingsDefaultObject.Settings
                    .CreateOrMoveEntry(guid, database.AssetGroup).address = prefabPath;
                database.Assets[guid] = DB.LoadAssetAtPath<GameObject>(prefabPath);
                EditorUtility.SetDirty(database);
            }
            else
            {
                Debug.LogError($"[AssemblyPrefabHelper] Missing {ItemsDatabasePath} or its Addressables group");
            }

            return reference;
        }

        public static ItemObjectSo RegisterItemSo(string prefabPath, string assetName, string itemSoPath, Sprite icon = null)
        {
            ObjectAssetReference reference = RegisterPrefab(prefabPath, assetName);
            ItemObjectSo itemSo = EnsureAsset<ItemObjectSo>(itemSoPath);
            itemSo.PrefabAsset = reference;
            if (icon != null && itemSo.icon == null)
            {
                itemSo.icon = icon;
            }

            EditorUtility.SetDirty(itemSo);
            return itemSo;
        }

        public static ExamineData EnsureExamineData(string templatePath, string targetPath, string nameKey, string descKey)
        {
            EnsureFolder(Path.GetDirectoryName(targetPath));
            if (DB.LoadAssetAtPath<ExamineData>(targetPath) == null)
            {
                if (!DB.CopyAsset(templatePath, targetPath))
                {
                    Debug.LogError($"[AssemblyPrefabHelper] Could not copy ExamineData {templatePath} -> {targetPath}");
                    return null;
                }
            }

            ExamineData data = DB.LoadAssetAtPath<ExamineData>(targetPath);
            if (data == null)
            {
                return null;
            }

            SerializedObject so = new(data);
            SerializedProperty nameProp = so.FindProperty("Name.m_TableEntryReference.m_Key");
            SerializedProperty descProp = so.FindProperty("Description.m_TableEntryReference.m_Key");
            if (nameProp != null)
            {
                nameProp.stringValue = nameKey;
            }

            if (descProp != null)
            {
                descProp.stringValue = descKey;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(data);
            return data;
        }

        public static void SetSimpleExaminable(GameObject root, ExamineData data)
        {
            if (root == null || data == null)
            {
                return;
            }

            SimpleExaminable examinable = GetOrAdd<SimpleExaminable>(root);
            SerializedObject so = new(examinable);
            SerializedProperty keyProp = so.FindProperty("key") ?? so.FindProperty("_data") ?? so.FindProperty("Data");
            if (keyProp != null)
            {
                keyProp.objectReferenceValue = data;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// Finds the first mesh in <paramref name="modelAssetPath"/> whose name matches any of <paramref name="preferredNames"/>
        /// (exact first, then substring, case-insensitive). Returns false if the FBX or mesh is missing.
        /// </summary>
        public static bool TryFindMeshInModel(string modelAssetPath, string[] preferredNames,
            out Mesh mesh, out Material[] materials)
        {
            mesh = null;
            materials = null;

            GameObject model = DB.LoadAssetAtPath<GameObject>(modelAssetPath);
            if (model == null)
            {
                return false;
            }

            MeshFilter[] filters = model.GetComponentsInChildren<MeshFilter>(true);
            for (int p = 0; p < preferredNames.Length; p++)
            {
                string want = preferredNames[p];
                for (int i = 0; i < filters.Length; i++)
                {
                    if (filters[i].sharedMesh == null)
                    {
                        continue;
                    }

                    if (string.Equals(filters[i].gameObject.name, want, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(filters[i].sharedMesh.name, want, StringComparison.OrdinalIgnoreCase))
                    {
                        mesh = filters[i].sharedMesh;
                        MeshRenderer mr = filters[i].GetComponent<MeshRenderer>();
                        materials = mr != null ? mr.sharedMaterials : null;
                        return true;
                    }
                }
            }

            for (int p = 0; p < preferredNames.Length; p++)
            {
                string want = preferredNames[p];
                for (int i = 0; i < filters.Length; i++)
                {
                    if (filters[i].sharedMesh == null)
                    {
                        continue;
                    }

                    if (filters[i].gameObject.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0
                        || filters[i].sharedMesh.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        mesh = filters[i].sharedMesh;
                        MeshRenderer mr = filters[i].GetComponent<MeshRenderer>();
                        materials = mr != null ? mr.sharedMaterials : null;
                        return true;
                    }
                }
            }

            return false;
        }

        public static void ApplyMeshToPrefab(GameObject root, Mesh mesh, Material[] materials)
        {
            if (root == null || mesh == null)
            {
                return;
            }

            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.gameObject.name == "InteractionOutline")
                {
                    continue;
                }

                filter.sharedMesh = mesh;
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                if (renderer != null && materials != null && materials.Length > 0)
                {
                    renderer.sharedMaterials = materials;
                }
            }

            foreach (MeshCollider collider in root.GetComponentsInChildren<MeshCollider>(true))
            {
                collider.sharedMesh = mesh;
            }

            foreach (BoxCollider box in root.GetComponentsInChildren<BoxCollider>(true))
            {
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
            }
        }

        public static T GetOrAdd<T>(GameObject target) where T : Component
        {
            T existing = target.GetComponent<T>();
            return existing != null ? existing : target.AddComponent<T>();
        }

        public static void RegenerateMapEditorCatalog()
        {
            MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning("[AssemblyPrefabHelper] Map editor catalog missing; run SS3D → Map Editor → Regenerate Catalog.");
                return;
            }

            catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
            EditorUtility.SetDirty(catalog);
            DB.SaveAssets();
        }
    }
}
#endif
