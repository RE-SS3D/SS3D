using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Attributes;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Matter dependencies point one way (2026-12_matter-model.md, Decision 60 (2)). The reagent registry, containers and the
    /// matter tick (<c>Systems/Substances</c>) sit at the bottom and import no reservoir; atmos imports no other reservoir;
    /// floor liquid and bodies reach atmos, and bodies reach floor liquid, only from the files listed here, which may only
    /// shrink (phase 5 moves breathing and bleeding onto the ledger). It reads runtime source, outside <c>Editor/</c>, as G4
    /// (<c>SystemsFolderCycleTests</c>) does. And reservoir folders reach each other's matter only through Substances' ledger
    /// (Decision 81 (3)): no reservoir's <c>[SingleWriter]</c> names a writer in another reservoir's folder.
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
                // Ticked by atmos as a turf device, as a canister is; its gas and heat move on the ledger (Decision 87).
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

        [Test]
        public void ReservoirWriters_AreTheirOwnFolders_OrTheLedger()
        {
            var crossing = new List<string>();
            foreach (Type reservoir in typeof(MatterLedger).Assembly.GetTypes().Where(type => type.IsDefined(typeof(MatterReservoirAttribute), false)))
            {
                string home = FolderOf(reservoir.Namespace);
                Assert.That(Allowed.ContainsKey(home), Is.True, $"{reservoir.FullName} is a reservoir outside the matter folders");
                foreach (MemberInfo member in reservoir.GetMembers(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                    | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    SingleWriterAttribute mark = member.GetCustomAttribute<SingleWriterAttribute>();
                    foreach (string writer in mark?.Writers ?? Array.Empty<string>())
                    {
                        string folder = FolderOf(writer);
                        if (folder != home && folder != "Substances")
                        {
                            crossing.Add($"{reservoir.Name}.{member.Name} names {writer}");
                        }
                    }
                }
            }

            Assert.That(crossing, Is.Empty, "Decision 81 (3): one reservoir's matter is written by its own folder or through the "
                + "ledger, never by another reservoir's code. Post a transfer instead:\n  " + string.Join("\n  ", crossing));
        }

        // SS3D.Systems.Liquids.FloorLiquidTiles → Liquids.
        private static string FolderOf(string fullName)
        {
            string[] parts = (fullName ?? string.Empty).Split('.');
            return parts.Length > 2 && parts[0] == "SS3D" && parts[1] == "Systems" ? parts[2] : string.Empty;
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
