using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Every audio clip id written in SS3D code is registered in the Sounds database, so <c>Assets.Get</c> finds it at
    /// runtime. Ids are clip asset GUIDs, kept in each domain's <c>*AudioTrackIds</c> class; a clip that was imported
    /// but never registered would play nothing. Generated code is skipped: it is built from the database.
    /// </summary>
    public class SoundIdRegistrationTests
    {
        private static readonly Regex QuotedGuid = new("\"([0-9a-f]{32})\"");

        [Test]
        public void EveryClipIdInCode_IsRegistered()
        {
            SS3D.Data.AssetDatabases.AssetDatabase sounds =
                AssetDatabase.LoadAssetAtPath<SS3D.Data.AssetDatabases.AssetDatabase>("Assets/Content/Data/Databases/Sounds.asset");
            List<string> missing = new();
            int checkedIds = 0;
            foreach (string file in Directory.GetFiles("Assets/Scripts/SS3D", "*.cs", SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/Generated/"))
                {
                    continue;
                }

                foreach (Match match in QuotedGuid.Matches(File.ReadAllText(file)))
                {
                    string id = match.Groups[1].Value;
                    string path = AssetDatabase.GUIDToAssetPath(id);
                    if (AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(AudioClip))
                    {
                        continue;
                    }

                    checkedIds++;
                    if (!sounds.Assets.ContainsKey(id))
                    {
                        missing.Add($"{file}: {path}");
                    }
                }
            }

            Assert.Greater(checkedIds, 0, "found the clip ids in code");
            Assert.IsEmpty(missing, "Clip ids in code that aren't in Sounds.asset:\n" + string.Join("\n", missing));
        }
    }
}
