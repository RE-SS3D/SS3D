#if UNITY_EDITOR
using SS3D.Localization;
using UnityEditor;
using UnityEngine;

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
            int seeded = 0;
            foreach ((string key, string english) in AssemblyExamineKeys.All)
            {
                if (LocalizedTextService.GetEnglishString(key) == english)
                {
                    continue;
                }

                FluentSource.UpsertEnglish(key, english);
                seeded++;
            }

            AssetDatabase.SaveAssets();
            return seeded;
        }
    }
}
#endif
