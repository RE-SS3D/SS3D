using System;
using System.IO;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace SS3D.Systems.Construction.Editor
{
    /// <summary>
    /// Posters (construction.md §9c): <see cref="WallPoster"/> and its examine hint on every wall poster prefab, <see cref="RolledPoster"/>
    /// and its examine name on the rolled <c>Poster</c> item, the /tg/ hang and rip sounds, and the English examine strings: <c>PosterVertical</c> is
    /// /tg/'s Lusty Xenomorph, the item is a rolled poster, and wall posters say how they come down. Safe to rerun.
    /// </summary>
    public static class PosterPrefabRecipe
    {
        public const string PosterTilesFolder = "Assets/Content/Data/TileMap/Resources/Structures/WallMounts/Posters";
        public const string ItemPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Poster.prefab";
        public const string HangSoundPath = "Assets/Art/Sound/Items/Posters/TG/PosterHang.ogg";
        public const string RipSoundPath = "Assets/Art/Sound/Items/Posters/TG/PosterRip.ogg";

        private const string LustyXenoKey = "structures.wall_mounts.posters.poster_vertical";
        private const string ItemKey = "items.poster";

        public static int SetupAll()
        {
            int changes = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TileObjectSo", new string[] { PosterTilesFolder }))
            {
                TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(AssetDatabase.GUIDToAssetPath(guid));
                string path = tile != null && tile.PrefabAsset != null ? PrefabPath(tile.NameString) : null;
                if (path == null)
                {
                    Debug.LogWarning($"[PosterPrefabRecipe] no prefab for poster {(tile != null ? tile.name : guid)}");
                    continue;
                }

                changes += Ensure<WallPoster>(path) ? 1 : 0;
                changes += Ensure<WallPosterExamineHint>(path) ? 1 : 0;
            }

            changes += Ensure<RolledPoster>(ItemPath) ? 1 : 0;
            changes += Ensure<RolledPosterExamineName>(ItemPath) ? 1 : 0;
            ImportedItemPrefab.RegisterSound(HangSoundPath);
            ImportedItemPrefab.RegisterSound(RipSoundPath);
            changes += SetEnglish(
                (LustyXenoKey + ".name", "Lusty Xenomorph"),
                (LustyXenoKey + ".desc", "A heretical poster depicting the titular star of an equally heretical book."),
                (ItemKey + ".name", "Rolled poster"),
                (ItemKey + ".desc", "A poster rolled up for carrying. Hang it on a finished wall."),
                (WallPosterExamineHint.HintKey, WallPosterExamineHint.HintEnglish));
            AssetDatabase.SaveAssets();
            return changes;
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
