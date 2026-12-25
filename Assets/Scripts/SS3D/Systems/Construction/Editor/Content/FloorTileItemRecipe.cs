#if UNITY_EDITOR
using System.Collections.Generic;
using FishNet.Object;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Tier-B recipe for one floor tile item per steel floor (D17 of 2026-11_construction-mvp1), from
    /// <see cref="ConstructionFloorTiles.Kinds"/>. Each non-grey kind is a copy of <c>FloorTile.prefab</c>
    /// wearing its floor's material (and its floor's mesh, for <see cref="OwnMeshFloors"/>), with its own prefab id,
    /// reference, item asset, Addressables entry and Items database row; the map editor catalog is regenerated. Idempotent.
    /// </summary>
    public static class FloorTileItemRecipe
    {
        public const string FloorTilePrefab = ConstructionItemRecipe.FloorTilePath;
        public const string ItemFolder = "Assets/Content/WorldObjects/Items/Functional/Generic/";
        public const string ItemAssetFolder = "Assets/Content/Data/TileMap/Resources/Items/Functional/Materials/";
        public const string FloorFolder = "Assets/Content/WorldObjects/Structures/Floors/";

        /// <summary>Floors whose loose tile wears the floor's own mesh. The rest are the plain tile in their colour.</summary>
        private static readonly HashSet<string> OwnMeshFloors = new()
        {
            "FancyCarpetRed", "TileLight",
            "TileShuttleBlack", "TileShuttleBlue", "TileShuttleGrey", "TileShuttleGreyDark",
            "TileShuttleOrange", "TileShuttlePurple", "TileShuttleRed", "TileShuttleWhite",
        };

        public static int SetupAll()
        {
            GameObject source = DB.LoadAssetAtPath<GameObject>(FloorTilePrefab);
            ItemObjectSo sourceItem = DB.LoadAssetAtPath<ItemObjectSo>(ItemAssetFolder + ConstructionNames.FloorTileItem + ".asset");
            SS3D.Data.AssetDatabases.AssetDatabase database = DB.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>(GirderStageRecipe.ItemsDatabase);
            if (source == null || sourceItem == null || database == null || database.AssetGroup == null)
            {
                Debug.LogError("[FloorTileItemRecipe] Missing FloorTile prefab, its item asset, or the Items database");
                return 0;
            }

            int changed = 0;
            foreach ((string turf, string itemName, string displayName, bool wooden) in ConstructionFloorTiles.Kinds)
            {
                string path = ItemFolder + itemName + ".prefab";
                if (path == FloorTilePrefab)
                {
                    continue;
                }

                Material material = FloorMaterial(turf);
                if (material == null)
                {
                    Debug.LogError($"[FloorTileItemRecipe] No floor prefab {turf} with a material under {FloorFolder}");
                    continue;
                }

                bool created = false;
                if (DB.LoadAssetAtPath<GameObject>(path) == null)
                {
                    if (!DB.CopyAsset(FloorTilePrefab, path))
                    {
                        Debug.LogError($"[FloorTileItemRecipe] Could not copy {FloorTilePrefab} to {path}");
                        continue;
                    }

                    created = true;
                    changed++;
                }

                ObjectAssetReference reference = Register(path, itemName, sourceItem, database);
                Mesh customMesh = OwnMeshFloors.Contains(turf) ? FloorMesh(turf) : null;
                if (ApplyPrefab(path, itemName, displayName, reference, material, customMesh, wooden, created))
                {
                    changed++;
                }
            }

            DB.SaveAssets();
            if (changed > 0)
            {
                MapEditorCatalogSo catalog = DB.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
                if (catalog != null)
                {
                    catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
                    EditorUtility.SetDirty(catalog);
                    DB.SaveAssets();
                }
            }

            return changed;
        }

        private static Material FloorMaterial(string turf)
        {
            GameObject floor = null;
            foreach (string guid in DB.FindAssets(turf + " t:Prefab", new string[] { FloorFolder }))
            {
                string candidate = DB.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(candidate) == turf)
                {
                    floor = DB.LoadAssetAtPath<GameObject>(candidate);
                    break;
                }
            }

            MeshRenderer renderer = floor != null ? floor.GetComponentInChildren<MeshRenderer>(true) : null;
            return renderer != null ? renderer.sharedMaterial : null;
        }

        private static Mesh FloorMesh(string turf)
        {
            foreach (string guid in DB.FindAssets(turf + " t:Prefab", new string[] { FloorFolder }))
            {
                string candidate = DB.GUIDToAssetPath(guid);
                if (System.IO.Path.GetFileNameWithoutExtension(candidate) == turf)
                {
                    GameObject floor = DB.LoadAssetAtPath<GameObject>(candidate);
                    MeshFilter filter = floor != null ? floor.GetComponentInChildren<MeshFilter>(true) : null;
                    return filter != null ? filter.sharedMesh : null;
                }
            }

            return null;
        }

        /// <summary>Reference, item asset, Addressables entry and Items database row for one tile item.</summary>
        private static ObjectAssetReference Register(string path, string itemName, ItemObjectSo sourceItem,
            SS3D.Data.AssetDatabases.AssetDatabase database)
        {
            string guid = DB.AssetPathToGUID(path);

            ObjectAssetReference reference = EnsureAsset<ObjectAssetReference>(GirderStageRecipe.ReferenceFolder + itemName + ".asset");
            reference.Id = guid;
            reference.Database = sourceItem.PrefabAsset != null ? sourceItem.PrefabAsset.Database : database.DatabaseID;
            EditorUtility.SetDirty(reference);

            ItemObjectSo item = EnsureAsset<ItemObjectSo>(ItemAssetFolder + itemName + ".asset");
            item.PrefabAsset = reference;
            item.icon = sourceItem.icon;
            EditorUtility.SetDirty(item);

            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(guid, database.AssetGroup).address = path;
            database.Assets[guid] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(database);
            return reference;
        }

        private static bool ApplyPrefab(string path, string itemName, string displayName, ObjectAssetReference reference,
            Material material, Mesh customMesh, bool wooden, bool created)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = created;
                if (root.name != itemName)
                {
                    root.name = itemName;
                    changed = true;
                }

                SerializedObject item = new(root.GetComponent<Item>());
                SerializedProperty asset = item.FindProperty("_asset");
                SerializedProperty name = item.FindProperty("_name");
                if (asset.objectReferenceValue != reference || name.stringValue != displayName)
                {
                    asset.objectReferenceValue = reference;
                    name.stringValue = displayName;
                    item.ApplyModifiedPropertiesWithoutUndo();
                    changed = true;
                }

                if (customMesh != null)
                {
                    MeshRenderer rootRenderer = root.GetComponent<MeshRenderer>();
                    if (rootRenderer != null && rootRenderer.enabled)
                    {
                        rootRenderer.enabled = false;
                        changed = true;
                    }

                    Transform visual = root.transform.Find("CustomTileVisual");
                    if (visual == null)
                    {
                        GameObject child = new("CustomTileVisual");
                        visual = child.transform;
                        visual.SetParent(root.transform, false);
                        changed = true;
                    }

                    Vector3 targetScale = new(0.72f, 2f, 0.72f);
                    if (visual.localScale != targetScale)
                    {
                        visual.localScale = targetScale;
                        changed = true;
                    }

                    if (!visual.TryGetComponent(out MeshFilter mf))
                    {
                        mf = visual.gameObject.AddComponent<MeshFilter>();
                    }

                    if (mf.sharedMesh != customMesh)
                    {
                        mf.sharedMesh = customMesh;
                        changed = true;
                    }

                    if (!visual.TryGetComponent(out MeshRenderer mr))
                    {
                        mr = visual.gameObject.AddComponent<MeshRenderer>();
                    }

                    // The floor's first material on every part: a loose light floor has no power, so its panel doesn't glow.
                    if (mr.sharedMaterial != material || mr.sharedMaterials.Length != customMesh.subMeshCount)
                    {
                        mr.sharedMaterials = Fill(material, customMesh.subMeshCount);
                        changed = true;
                    }
                }
                else
                {
                    foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (renderer.gameObject.name == InteractionOutlineName || renderer.sharedMaterial == material)
                        {
                            continue;
                        }

                        renderer.sharedMaterials = Fill(material, renderer.sharedMaterials.Length);
                        changed = true;
                    }
                }

                if (root.TryGetComponent(out Audio.NoisyCollision noisy))
                {
                    SerializedObject noisySo = new(noisy);
                    SerializedProperty collision = noisySo.FindProperty("_material");
                    int wanted = (int)(wooden ? Audio.ItemCollisionMaterial.Wood : Audio.ItemCollisionMaterial.Metal);
                    if (collision.enumValueIndex != wanted)
                    {
                        collision.enumValueIndex = wanted;
                        noisySo.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }

                if (!changed)
                {
                    return false;
                }

                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private const string InteractionOutlineName = "InteractionOutline";

        private static Material[] Fill(Material material, int count)
        {
            List<Material> materials = new();
            for (int i = 0; i < Mathf.Max(1, count); i++)
            {
                materials.Add(material);
            }

            return materials.ToArray();
        }

        private static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            T asset = DB.LoadAssetAtPath<T>(path);
            if (asset != null)
            {
                return asset;
            }

            asset = ScriptableObject.CreateInstance<T>();
            DB.CreateAsset(asset, path);
            return asset;
        }
    }
}
#endif
