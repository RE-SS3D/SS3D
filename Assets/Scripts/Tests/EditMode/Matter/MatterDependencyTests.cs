using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Matter dependencies point one way (2026-12_matter-model.md, Decision 60 (2)). The reagent registry, containers and the
    /// matter tick (<c>Systems/Substances</c>) sit at the bottom and import no reservoir; atmos imports no other reservoir;
    /// floor liquid and bodies reach atmos, and bodies reach floor liquid, only from the files listed here, which may only
    /// shrink (phase 5 moves breathing and bleeding onto the ledger). It reads runtime source, outside <c>Editor/</c>, as G4
    /// (<c>SystemsFolderCycleTests</c>) does.
    /// </summary>
    public sealed class MatterDependencyTests
    {
        private static readonly Regex SystemsUsing = new(@"^\s*using\s+(?:\w+\s*=\s*)?SS3D\.Systems\.(\w+)", RegexOptions.Compiled);

        // A matter folder and the matter folders it may import with no list. Substances is every one's floor.
        private static readonly Dictionary<string, string[]> Allowed = new()
        {
            ["Substances"] = new string[0],
            ["Atmospherics"] = new[] { "Substances" },
            ["Liquids"] = new[] { "Substances" },
            ["Health"] = new[] { "Substances" },
        };

        // Imports between reservoirs that stand today, by file. Adding one is a review question: go through the ledger or
        // an interface in Substances instead. Remove a line when its file stops importing.
        private static readonly Dictionary<(string From, string To), string[]> Listed = new()
        {
            // The seam phase 4 built: liquid reads atmos's cell index, air and wind (Decision 46).
            [("Liquids", "Atmospherics")] = new[] { "Liquids/AtmosFloorLiquidGrid.cs", "Liquids/FloorLiquidHazards.cs" },
            [("Health", "Atmospherics")] = new[]
            {
                "Health/AtmosAlertStackMapper.cs", "Health/AtmosScreenEffectMapper.cs", "Health/CharacterSootRules.cs",
                "Health/HealthEnvironmentExposure.cs", "Health/HealthEnvironmentState.cs", "Health/HumanHealthController.cs",
                // #1821's leaking tank, ticked by atmos as a canister is. Phase 5 moves its gas and heat onto the ledger.
                "Health/GasTankItemExtension.cs",
            },
            [("Health", "Liquids")] = new[]
            {
                "Health/FloorFireIgnition.cs", "Health/Gib/BloodDrops.cs", "Health/Gib/BloodFall.cs", "Health/Gib/BloodSplats.cs",
                "Health/Gib/GibAudio.cs", "Health/Gib/GibChunks.cs", "Health/Gib/GibLink.cs", "Health/Gib/GibPools.cs",
                "Health/WoundVfx.cs",
            },
        };

        private static string Systems => Path.Combine(Application.dataPath, "Scripts", "SS3D", "Systems");

        [Test]
        public void MatterFolders_ImportOnlyDownward_OrFromTheirListedFiles()
        {
            var wrong = new List<string>();
            var gone = new List<string>();
            var seen = new HashSet<(string, string, string)>();
            foreach (KeyValuePair<string, string[]> folder in Allowed)
            {
                foreach ((string file, string to) in Imports(folder.Key))
                {
                    if (to == folder.Key || !Allowed.ContainsKey(to) || folder.Value.Contains(to))
                    {
                        continue;
                    }

                    if (Listed.TryGetValue((folder.Key, to), out string[] files) && files.Contains(file))
                    {
                        seen.Add((folder.Key, to, file));
                        continue;
                    }

                    wrong.Add($"{file} imports SS3D.Systems.{to}");
                }
            }

            foreach (KeyValuePair<(string From, string To), string[]> edge in Listed)
            {
                gone.AddRange(edge.Value.Where(file => !seen.Contains((edge.Key.From, edge.Key.To, file)))
                    .Select(file => $"{file} no longer imports SS3D.Systems.{edge.Key.To}"));
            }

            Assert.That(wrong, Is.Empty,
                "Decision 60 (2): matter folders import Substances, not each other. Move what both need into Substances (an "
                + "interface, a value type), or post to the exchange ledger (phase 5). New imports:\n  " + string.Join("\n  ", wrong));
            Assert.That(gone, Is.Empty, "Lock the gain in: remove these from MatterDependencyTests.Listed:\n  " + string.Join("\n  ", gone));
        }

        private static IEnumerable<(string File, string To)> Imports(string folder)
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(Systems, folder), "*.cs", SearchOption.AllDirectories))
            {
                string file = path.Substring(Systems.Length + 1).Replace('\\', '/');
                if (file.Split('/').Contains("Editor"))
                {
                    continue;
                }

                foreach (string line in File.ReadLines(path))
                {
                    Match match = SystemsUsing.Match(line);
                    if (match.Success)
                    {
                        yield return (file, match.Groups[1].Value);
                    }
                }
            }
        }
    }
}
