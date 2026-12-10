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
    /// An id in a sound-id class whose clip isn't in the project at all is caught too: it plays nothing either.
    /// </summary>
    public class SoundIdRegistrationTests
    {
        private static readonly Regex QuotedGuid = new("\"([0-9a-f]{32})\"");

        /// <summary>
        /// Every id in a sound-id class (<c>*AudioTrackIds.cs</c>, or a domain's <c>*Audio.cs</c> that holds its own
        /// ids) is an asset in the project. <see cref="EveryClipIdInCode_IsRegistered"/> only sees ids that resolve to
        /// a clip, so an id whose clip was never imported, or comes with another branch, would slip past it.
        /// </summary>
        [Test]
        public void EveryIdInASoundIdClass_IsAnAsset()
        {
            List<string> missing = new();
            int checkedIds = 0;
            foreach (string file in Directory.GetFiles("Assets/Scripts/SS3D", "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                if (file.Replace('\\', '/').Contains("/Generated/")
                    || !(name.EndsWith("AudioTrackIds.cs") || name.EndsWith("Audio.cs")))
                {
                    continue;
                }

                foreach (Match match in QuotedGuid.Matches(File.ReadAllText(file)))
                {
                    checkedIds++;
                    string path = AssetDatabase.GUIDToAssetPath(match.Groups[1].Value);
                    if (string.IsNullOrEmpty(path) || AssetDatabase.GetMainAssetTypeAtPath(path) == null)
                    {
                        missing.Add($"{file}: {match.Groups[1].Value}");
                    }
                }
            }

            Assert.Greater(checkedIds, 0, "found the sound-id classes");
            Assert.IsEmpty(missing, "Sound ids with no asset in the project:\n" + string.Join("\n", missing));
        }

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
