using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Core;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A standalone tool scene (<see cref="StandaloneSceneMarker"/>) starts nothing of the game: a host that builds itself after
    /// the scene loads runs there without a session, and one that asked FishNet for its manager each frame filled the
    /// animation viewer's console.
    /// </summary>
    public sealed class StandaloneSceneHostTests
    {
        private const string MarkerCheck = "if (" + nameof(StandaloneSceneMarker) + "." + nameof(StandaloneSceneMarker.IsLoaded) + ")";

        /// <summary>An <c>AfterSceneLoad</c> method: its attribute, its signature and its body, up to the brace at a member's indent.</summary>
        private static readonly Regex SelfStart = new(
            @"RuntimeInitializeLoadType\.AfterSceneLoad\)\]\s+(?<head>[^\n{]*\))\s*(?<body>\{.*?\n        \})",
            RegexOptions.Singleline | RegexOptions.Compiled);

        [Test]
        public void EveryHostThatStartsItselfSkipsStandaloneScenes()
        {
            List<string> unguarded = new();
            int hosts = 0;
            foreach (string path in Directory.EnumerateFiles(Path.Combine(Application.dataPath, "Scripts/SS3D"), "*.cs", SearchOption.AllDirectories))
            {
                foreach (Match method in SelfStart.Matches(File.ReadAllText(path).Replace("\r\n", "\n")))
                {
                    string body = method.Groups["body"].Value;
                    if (!body.Contains("AddComponent<"))
                    {
                        continue;
                    }

                    hosts++;
                    if (!body.Contains(MarkerCheck))
                    {
                        unguarded.Add($"{Path.GetFileName(path)}: {method.Groups["head"].Value.Trim()}");
                    }
                }
            }

            Assert.Greater(hosts, 10, "the search still finds the hosts");
            Assert.IsEmpty(unguarded.OrderBy(name => name), $"these start in a standalone tool scene; begin them with '{MarkerCheck} return;'");
        }
    }
}
