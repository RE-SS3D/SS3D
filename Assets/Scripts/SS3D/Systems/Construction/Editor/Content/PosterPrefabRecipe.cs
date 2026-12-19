using System;
using System.IO;
using System.Linq;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Editor;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Posters (construction.md §9c): <see cref="WallPoster"/> and its examine hint on every wall poster prefab,
    /// <see cref="RolledPoster"/> and its examine name on the rolled <c>Poster</c> item, the two ripped posters a bare hand
    /// leaves (<see cref="RippedPoster"/> on the owner's <c>PosterVerticalRipped</c> and <c>PosterHorizontalRipped</c> meshes
    /// from <c>Posters.fbx</c>, and on each landscape poster the name of its remnant), the /tg/
    /// rip sound (hanging is silent), and the English examine strings: <c>PosterVertical</c> is /tg/'s Lusty Xenomorph, the
    /// item is a rolled poster, and wall posters say how they come down. Safe to rerun.
    /// </summary>
    public static class PosterPrefabRecipe
    {
        public const string PosterTilesFolder = "Assets/Content/Data/TileMap/Resources/Structures/WallMounts/Posters";
        public const string ItemPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab";
        public const string RipSoundPath = "Assets/Art/Sound/Items/Posters/TG/PosterRip.ogg";
        public const string PosterPrefabsFolder = "Assets/Content/WorldObjects/Structures/WallMounts/Posters";

        /// <summary>The two remnants: each is a copy of the poster of its shape, drawing the torn mesh of the same name.</summary>
        public static readonly (string TileName, string Template, string Folder)[] Remnants =
        {
            (RippedPoster.VerticalTileName, "PosterVertical", "Vertical"),
            (RippedPoster.HorizontalTileName, "PosterHorizontal", "Horizontal"),
        };

        private const string HorizontalMesh = "PosterHorizontal";
        private const string ModelPath = "Assets/Art/Models/Structures/WallMounts/Posters.fbx";
        private const string RippedExaminePath = "Assets/Content/Data/Examine/String/Structures/WallMounts/Posters/PosterRipped.asset";
        private const string RippedKey = "structures.wall_mounts.posters.poster_ripped";
        private const string ItemsDatabasePath = "Assets/Content/Data/Databases/Items.asset";

        private const string LustyXenoKey = "structures.wall_mounts.posters.poster_vertical";
        private const string ItemKey = "items.poster";

        public static int SetupAll()
        {
            int changes = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo", new string[] { PosterTilesFolder }))
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                if (tile != null && IsRemnant(tile.NameString))
                {
                    continue;
                }

                string path = tile != null && tile.PrefabAsset != null ? PrefabPath(tile.NameString) : null;
                if (path == null)
                {
                    Debug.LogWarning($"[PosterPrefabRecipe] no prefab for poster {(tile != null ? tile.name : guid)}");
                    continue;
                }

                changes += Ensure<WallPoster>(path) ? 1 : 0;
                changes += Ensure<WallPosterExamineHint>(path) ? 1 : 0;
                changes += SetRippedTile(path) ? 1 : 0;
            }

            changes += Ensure<RolledPoster>(ItemPath) ? 1 : 0;
            changes += Ensure<RolledPosterExamineName>(ItemPath) ? 1 : 0;
            ImportedItemPrefab.RegisterSound(RipSoundPath);
            foreach ((string tileName, string template, string folder) in Remnants)
            {
                SetupRipped(tileName, template, folder);
            }

            RegenerateMapEditorCatalog();
            changes += SetEnglish(
                (LustyXenoKey + ".name", "Lusty Xenomorph"),
                (LustyXenoKey + ".desc", "A heretical poster depicting the titular star of an equally heretical book."),
                (ItemKey + ".name", "Rolled poster"),
                (ItemKey + ".desc", "A poster rolled up for carrying. Hang it on a finished wall."),
                (WallPosterExamineHint.HintKey, WallPosterExamineHint.HintEnglish));
            AssetDatabase.SaveAssets();
            return changes;
        }

        public static bool IsRemnant(string tileName) => Remnants.Any(remnant => remnant.TileName == tileName);

        /// <summary>
        /// One ripped poster: a copy of the <paramref name="template"/> poster drawing the torn mesh named
        /// <paramref name="tileName"/>, with a plain examine and <see cref="RippedPoster"/> in place of the poster's own parts,
        /// registered as a wall mount with the template's tile settings.
        /// </summary>
        private static void SetupRipped(string tileName, string template, string folder)
        {
            string prefabPath = $"{PosterPrefabsFolder}/{folder}/{tileName}.prefab";
            global::SS3D.Data.AssetDatabases.ObjectAssetReference reference =
                ImportedItemPrefab.EnsurePrefab($"{PosterPrefabsFolder}/{folder}/{template}.prefab", prefabPath, tileName);
            Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Mesh>().FirstOrDefault(m => m.name == tileName);
            if (mesh == null)
            {
                throw new InvalidOperationException($"No {tileName} mesh in {ModelPath}: re-export it from SS3D-Art's Posters.blend (construction map, Pitfalls)");
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                // The hint needs WallPoster, so it goes first.
                DestroyAll<WallPosterExamineHint>(root);
                DestroyAll<WallPoster>(root);
                DestroyAll<ImageExaminable>(root);
                MeshFilter filter = root.GetComponentInChildren<MeshFilter>();
                filter.sharedMesh = mesh;
                BoxCollider box = root.GetComponentInChildren<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                ImportedItemPrefab.WireExamine(root, RippedKey, RippedExaminePath, "Ripped poster",
                    "You can't make out anything from the poster's original print. It's ruined. Wirecutters clear what's left.");
                if (root.GetComponent<RippedPoster>() == null)
                {
                    root.AddComponent<RippedPoster>();
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            global::SS3D.Data.AssetDatabases.AssetDatabase database =
                AssetDatabase.LoadAssetAtPath<global::SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabasePath);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = tileName;
            database.Assets[reference.Id] = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(reference);

            // Every tile setting as the poster it replaces (layer, isLarge, airtightness and the rest), then its own prefab
            // and no icon: the library renders one, and the template's print would be wrong for it.
            TileObjectSo tile = ImportedItemPrefab.EnsureAsset<TileObjectSo>($"{PosterTilesFolder}/{tileName}.asset");
            TileObjectSo source = AssetDatabase.LoadAssetAtPath<TileObjectSo>($"{PosterTilesFolder}/{template}.asset");
            EditorUtility.CopySerialized(source, tile);
            tile.name = tileName;
            tile.PrefabAsset = reference;
            tile.icon = null;
            EditorUtility.SetDirty(tile);
        }

        /// <summary>A new wall mount belongs in the map editor's catalog, which a test compares with a fresh regeneration.</summary>
        private static void RegenerateMapEditorCatalog()
        {
            MapEditorCatalogSo catalog = AssetDatabase.LoadAssetAtPath<MapEditorCatalogSo>(MapEditorCatalogGeneration.CatalogPath);
            if (catalog != null)
            {
                catalog.Entries = MapEditorCatalogGeneration.BuildEntries();
                EditorUtility.SetDirty(catalog);
            }
        }

        /// <summary>
        /// A landscape poster (the <c>PosterHorizontal</c> mesh) leaves the landscape remnant; every other poster keeps the
        /// default, the portrait one, so only the landscape prefabs change.
        /// </summary>
        private static bool SetRippedTile(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                MeshFilter filter = root.GetComponentInChildren<MeshFilter>();
                bool landscape = filter != null && filter.sharedMesh != null && filter.sharedMesh.name == HorizontalMesh;
                SerializedObject poster = new(root.GetComponent<WallPoster>());
                SerializedProperty ripped = poster.FindProperty("_rippedTile");
                string wanted = landscape ? RippedPoster.HorizontalTileName : string.Empty;
                if (ripped.stringValue == wanted)
                {
                    return false;
                }

                ripped.stringValue = wanted;
                poster.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void DestroyAll<T>(GameObject root)
            where T : Component
        {
            foreach (T component in root.GetComponentsInChildren<T>(true))
            {
                UnityEngine.Object.DestroyImmediate(component, true);
            }
        }

        private static bool Ensure<T>(string path)
            where T : Component
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                if (root.GetComponent<T>() != null)
                {
                    return false;
                }

                root.AddComponent<T>();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Sets English entries of the Examine table, counting the ones that changed.</summary>
        private static int SetEnglish(params (string Key, string Text)[] entries)
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            if (collection == null || collection.GetTable(new LocaleIdentifier("en")) is not StringTable table)
            {
                throw new InvalidOperationException("Missing Examine English table");
            }

            int changed = 0;
            foreach ((string key, string text) in entries)
            {
                StringTableEntry entry = table.GetEntry(key);
                if (entry != null && entry.Value == text)
                {
                    continue;
                }

                table.AddEntry(key, text);
                changed++;
            }

            if (changed > 0)
            {
                EditorUtility.SetDirty(table);
                EditorUtility.SetDirty(table.SharedData);
            }

            return changed;
        }

        /// <summary>The tile prefab named <paramref name="name"/> (the one carrying a PlacedTileObject).</summary>
        private static string PrefabPath(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name
                    && AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<PlacedTileObject>() != null)
                {
                    return path;
                }
            }

            return null;
        }
    }
}
