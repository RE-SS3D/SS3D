#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;

namespace SS3D.Systems.Assembly.Editor
{
    /// <summary>
    /// Tier-B recipe: seeds every assembly examine key and prefab name/description key from
    /// <see cref="AssemblyExamineKeys.All"/> into the Examine localization string table. Idempotent.
    /// </summary>
    public static class AssemblyExamineRecipe
    {
        public static int SetupAll()
        {
            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection("Examine");
            if (collection == null)
            {
                Debug.LogWarning("[AssemblyExamineRecipe] Examine StringTableCollection not found.");
                return 0;
            }

            if (collection.GetTable(new LocaleIdentifier("en")) is not StringTable englishTable)
            {
                Debug.LogWarning("[AssemblyExamineRecipe] English Examine StringTable not found.");
                return 0;
            }

            int seeded = 0;
            foreach ((string key, string english) in AssemblyExamineKeys.All)
            {
                StringTableEntry existing = englishTable.GetEntry(key);
                if (existing != null)
                {
                    if (existing.Value != english)
                    {
                        existing.Value = english;
                        seeded++;
                    }
                }
                else
                {
                    englishTable.AddEntry(key, english);
                    seeded++;
                }
            }

            EditorUtility.SetDirty(englishTable);
            if (englishTable.SharedData != null)
            {
                EditorUtility.SetDirty(englishTable.SharedData);
            }

            AssetDatabase.SaveAssets();
            return seeded;
        }
    }
}
#endif
