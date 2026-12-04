using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Guardrail G3 of the tech-debt paydown (Documents/architecture/2026-11_tech-debt-paydown.md, Phase 0): class sizes.
    /// It reads source, not assemblies, and ratchets: today's sizes are stored here and may only fall. There is no slack
    /// (Documents/architecture/2026-12_contributor-scale-debt.md, Decision 3): a listed type that grows by one line fails
    /// until its entry is raised in the same PR, which the independent review blocks until a maintainer waives it. Shrinking
    /// is welcome; lower the entry when a type shrinks by more than <see cref="ShrinkTolerance"/> lines.
    /// </summary>
    public sealed class ClassSizeRatchetTests
    {
        /// <summary>A class not listed in <see cref="GrandfatheredClassLines"/> may not grow past this many lines.</summary>
        private const int MaxUnlistedClassLines = 900;

        /// <summary>
        /// A listed type may shrink this far below its entry before the entry must come down too. It keeps small edits from
        /// conflicting on this file, without letting much room to regrow pile up unseen.
        /// </summary>
        private const int ShrinkTolerance = 50;

        /// <summary>
        /// G3: lines per type (summed over its partial files) for every type over <see cref="MaxUnlistedClassLines"/>.
        /// Reset to exact sizes on 2026-12-04, when the slack went. Lower an entry when a split lands; delete it once the
        /// type is under the cap. Raise one only with the owner's decision, and say why next to it.
        /// </summary>
        private static readonly Dictionary<string, int> GrandfatheredClassLines = new()
        {
            // Planned splits: TECH_DEBT §1.9, §1.20, §1.21, §1.40 and the contributor-scale debt phases D, F, G, I.
            { "MapEditorSubSystem", 2842 },
            { "MapEditorView", 2191 },
            { "InteractionController", 1831 },
            { "MainHudSubSystem", 1781 },
            { "CombatInteractionNetwork", 1622 },
            { "Ragdoll", 1554 },
            { "ConstructionHologramManager", 1530 },
            { "AreaSubSystem", 1444 },
            { "TileMap", 1337 },
            { "AutomationSubSystem", 1125 },
            { "AttachedContainer", 1073 },
            { "MainMenuSubSystem", 1065 },
            { "StoragePanelHost", 1048 },
            { "Item", 975 },
            // Over the cap but not yet planned for a split.
            { "HumanoidLocomotionBlendSetup", 2683 },
            { "LobbyLifecyclePilot", 2410 },
            { "HumanHealthController", 1221 },
            { "EntitySubSystem", 1046 },
            { "LocalSpeechBubbleView", 1006 },
            { "RoundSubSystem", 1000 },
            { "AtmosSimulation", 975 },
            { "CommsSubSystem", 959 },
        };

        private static readonly Regex TypeDeclaration = new(
            @"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|unsafe|readonly)\s+)*(?:class|struct|interface|record|enum)\s+(\w+)",
            RegexOptions.Compiled);

        private static readonly Regex PartialTypeDeclaration = new(
            @"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|unsafe|readonly)\s+)*partial\s+(?:(?:public|internal|private|protected|static|sealed|abstract|unsafe|readonly)\s+)*(?:class|struct|interface|record)\s+(\w+)",
            RegexOptions.Compiled);

        private static string ScriptsRoot => Path.Combine(Application.dataPath, "Scripts", "SS3D");

        [Test]
        public void ClassSizes_StayUnderTheirRatchet()
        {
            Dictionary<string, int> sizes = MeasureClassLines();
            Assert.That(sizes.Count, Is.GreaterThan(100), "The scan found almost no types; check ScriptsRoot.");

            List<string> failures = new();
            foreach (KeyValuePair<string, int> size in sizes.OrderByDescending(s => s.Value))
            {
                if (GrandfatheredClassLines.TryGetValue(size.Key, out int allowed))
                {
                    if (size.Value > allowed)
                    {
                        failures.Add($"{size.Key}: {size.Value} lines, over its entry ({allowed}). Move the new code into its own type, or raise the entry in this PR with the owner's decision and the reason beside it.");
                    }
                    else if (size.Value < allowed - ShrinkTolerance)
                    {
                        failures.Add($"{size.Key}: {size.Value} lines, well under its entry ({allowed}). Lower the entry to {size.Value} so the room can't regrow unseen.");
                    }
                }
                else if (size.Value > MaxUnlistedClassLines)
                {
                    failures.Add($"{size.Key}: {size.Value} lines, over the {MaxUnlistedClassLines}-line cap for unlisted types. Split it into components.");
                }
            }

            Assert.That(failures, Is.Empty, "G3 class-size ratchet (ClassSizeRatchetTests):\n  " + string.Join("\n  ", failures));
        }

        [Test]
        public void GrandfatherEntries_StillNameATypeOverTheCap()
        {
            Dictionary<string, int> sizes = MeasureClassLines();
            List<string> stale = GrandfatheredClassLines.Keys
                .Where(name => !sizes.TryGetValue(name, out int lines) || lines <= MaxUnlistedClassLines)
                .OrderBy(name => name)
                .ToList();
            Assert.That(stale, Is.Empty,
                "These types are gone or under the cap now; remove their GrandfatheredClassLines entries:\n  " + string.Join("\n  ", stale));
        }

        private static Dictionary<string, int> MeasureClassLines()
        {
            Dictionary<string, int> sizes = new();
            foreach (string file in Directory.EnumerateFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllText(file).Split('\n');
                if (lines.Take(20).Any(l => l.Contains("<auto-generated")))
                {
                    continue;
                }

                // A file counts toward the first partial type it declares, else the first type, so partial files of one class
                // sum together even when a helper struct is declared above the class (ThrowReadyState in
                // CombatInteractionNetwork.Throw.cs used to hide that file).
                string type = lines.Select(l => PartialTypeDeclaration.Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value
                    ?? lines.Select(l => TypeDeclaration.Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
                if (type == null)
                {
                    continue;
                }

                sizes[type] = sizes.TryGetValue(type, out int sum) ? sum + lines.Length : lines.Length;
            }

            return sizes;
        }
    }
}
