using ObjectAssetReference = SS3D.Data.AssetDatabases.ObjectAssetReference;
using SS3D.Data.Persistence;
using SS3D.Logging;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;

namespace SS3D.Systems.Tile.MapImport.Editor
{
    /// <summary>
    /// Saves a copy of a station template on the dual-grid walls (<see cref="DualGridMapConversion"/>) beside the original,
    /// named with <see cref="DualGridMapConversion.CopySuffix"/>. Edits files only, so it runs in or out of Play; a copy
    /// shows in the map lists the next time they read the folder.
    /// </summary>
    public static class DualGridMapCopyMenu
    {
        private const string Title = "Copy Map With Dual-Grid Walls";

        [MenuItem("SS3D/Map Import/Copy Map With Dual-Grid Walls…")]
        public static void CopyMap()
        {
            string folder = MapFileSharing.StationTemplatesFolder;
            string picked = EditorUtility.OpenFilePanel("Map to copy onto the dual-grid walls", folder, "json");
            if (string.IsNullOrEmpty(picked))
                return;

            if (!string.Equals(Path.GetFullPath(Path.GetDirectoryName(picked) ?? string.Empty).TrimEnd('\\', '/'),
                    folder.TrimEnd('\\', '/'), System.StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog(Title, $"Pick a station template from\n{folder}", "OK");
                return;
            }

            string name = Path.GetFileNameWithoutExtension(picked);
            EnvelopePersistenceStore store = new();
            if (!store.TryLoad(PersistencePaths.StationTemplates + "/" + name, out PersistenceEnvelope source)
                || source.envelopeType != PersistenceEnvelope.StationTemplateType)
            {
                EditorUtility.DisplayDialog(Title, $"{name} isn't a station template.", "OK");
                return;
            }

            string copyName = name + DualGridMapConversion.CopySuffix;
            if (File.Exists(Path.Combine(folder, copyName + ".json"))
                && !EditorUtility.DisplayDialog(Title, $"{copyName} already exists. Replace it?", "Replace", "Cancel"))
                return;

            PersistenceEnvelope copy = DualGridMapConversion.Convert(source, copyName, ReplacementIds(), out Dictionary<string, int> converted);
            if (!store.TrySave(PersistencePaths.StationTemplates + "/" + copyName, copy, true))
            {
                EditorUtility.DisplayDialog(Title, $"Couldn't save {copyName}.", "OK");
                return;
            }

            string walls = converted.Count == 0
                ? "No classic walls to convert."
                : string.Join("\n", converted.OrderBy(pair => pair.Key)
                    .Select(pair => $"{pair.Value} {pair.Key} → {DualGridMapConversion.Replacement(pair.Key)}"));
            Log.Information(typeof(DualGridMapCopyMenu), $"Saved {copyName} from {name}: {walls.Replace('\n', ',')}");
            EditorUtility.DisplayDialog(Title, $"Saved {copyName}.\n\n{walls}", "OK");
        }

        /// <summary>The replacement walls' prefab ids, from their <see cref="ObjectAssetReference"/> assets.</summary>
        private static Dictionary<string, string> ReplacementIds()
        {
            Dictionary<string, string> ids = new();
            foreach (string wall in DualGridMapConversion.Replacements)
            {
                foreach (string guid in AssetDatabase.FindAssets($"{wall} t:{nameof(ObjectAssetReference)}"))
                {
                    ObjectAssetReference reference = AssetDatabase.LoadAssetAtPath<ObjectAssetReference>(AssetDatabase.GUIDToAssetPath(guid));
                    if (reference != null && reference.name == wall)
                        ids[wall] = reference.Id;
                }
            }

            return ids;
        }
    }
}
