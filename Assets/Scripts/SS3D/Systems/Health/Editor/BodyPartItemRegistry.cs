using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SS3D.Data.AssetDatabases;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>Registers the part prefabs <see cref="BodyPartBakeRecipe"/> makes as items.</summary>
    internal static class BodyPartItemRegistry
    {
        private const string ItemsConstantsPath = "Assets/Scripts/SS3D/Data/Generated/Items.cs";
        private const string ItemsDatabasePath = "Assets/Content/Data/Databases/Items.asset";

        // Items database row and Addressables entry (address = name).
        public static void Register(ObjectAssetReference reference, string path, string name)
        {
            global::SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<global::SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabasePath);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = name;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(reference);
            DB.SaveAssetIfDirty(database);
            DB.SaveAssetIfDirty(reference);
            DB.SaveAssetIfDirty(database.AssetGroup);
            DB.SaveAssetIfDirty(AddressableAssetSettingsDefaultObject.Settings);
        }

        // Adds the new items' lines to the generated Items.cs, in name order, keeping its line endings.
        public static void WriteConstants(List<(string Name, string Id)> entries)
        {
            string path = Path.GetFullPath(ItemsConstantsPath);
            string text = File.ReadAllText(path);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = text.Split(new string[] { newline }, StringSplitOptions.None).ToList();
            Regex constant = new(@"^\s*public const string (\w+) = ""([0-9a-f]+)"";\s*$");
            bool changed = false;
            foreach ((string name, string id) in entries)
            {
                string line = $"        public const string {name} = \"{id}\";";
                int existing = lines.FindIndex(l => constant.Match(l) is { Success: true } m && m.Groups[1].Value == name);
                if (existing >= 0)
                {
                    changed |= lines[existing] != line;
                    lines[existing] = line;
                    continue;
                }

                int insertAt = lines.FindIndex(l => constant.Match(l) is { Success: true } m
                    && string.Compare(m.Groups[1].Value, name, StringComparison.OrdinalIgnoreCase) > 0);
                lines.Insert(insertAt < 0 ? lines.FindLastIndex(l => constant.IsMatch(l)) + 1 : insertAt, line);
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(path, string.Join(newline, lines));
            }
        }
    }
}
