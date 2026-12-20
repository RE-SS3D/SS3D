using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Examine.Editor
{
    /// <summary>
    /// Exports the examine strings to JSON. The one-shot English migration that rewrote the string table and every
    /// ExamineData asset is gone (tier C): run <see cref="ExamineLocalizationImporter"/> from code if it is ever needed.
    /// </summary>
    public static class ExamineLocalizationEditorMenu
    {
        private const string MenuRoot = "SS3D/Localization/Examine/";

        [MenuItem(MenuRoot + "Export Strings to JSON")]
        public static void ExportStringsToJson()
        {
            string outputPath = EditorUtility.SaveFilePanel(
                "Export Examine Strings",
                "Documents/localization",
                "examine_strings_export.json",
                "json");

            if (string.IsNullOrEmpty(outputPath))
            {
                return;
            }

            ExamineLocalizationExporter.ExportToFile(outputPath);
            Debug.Log($"Exported examine strings to '{outputPath}'.");
        }
    }
}
