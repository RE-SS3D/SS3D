using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace SS3D.Tests.AssetAudit
{
    /// <summary>
    /// Ratchet for the SS3D analyzer (Tools/Analyzers, rules SS3D0001-SS3D0018; Documents/architecture/systems/analyzer-gate.md).
    /// Its rules are compile errors, so a grandfathered site carries a suppression at the site with its reason. This test
    /// reads source and counts the suppressions per rule: a count may only fall (tech-debt paydown Decision 8). When it
    /// falls, lower the stored number in the same PR so it can't creep back up.
    /// </summary>
    public sealed class AnalyzerSuppressionRatchetTests
    {
        /// <summary>
        /// Suppressions per rule on 2026-12-02, one per <c>[SuppressMessage]</c> or <c>#pragma warning disable</c>.
        /// SS3D0003: TECH_DEBT §1.12's reasoned scans, plus Systems/Testing until P8.1 moves it out. SS3D0004: the uGUI/TMP
        /// files. SS3D0005: third-party RuntimePreviewGenerator.
        /// SS3D0006 has no entry, so it allows none: body network state Phase 2 left no body channel to grandfather.
        /// SS3D0007 has no entry either: the FishNet 4 port left no FishNet 3 pattern behind.
        /// SS3D0008 and SS3D0009 have none: each owner in SS3D0009 lands with its other writers gone (contributor-scale debt A6).
        /// SS3D0010 has none: a place that may read reagent ids says so with [ReagentIdBoundary("why")], not a suppression.
        /// SS3D0012 has none left (contributor-scale debt L2). SS3D0013-SS3D0014 (2026-12-20): one file-wide pragma per grandfathered file, so these count files, not sites. The
        /// Growth check (Tools/ci/growth_check.py) keeps a grandfathered file's sites from rising; this keeps new files out.
        /// SS3D0015 and SS3D0016 (Phase E) count files the same way. SS3D0013 fell from 233 as statics declared a scope.
        /// SS3D0015 fell from 146 as the registries of tiles became CellMaps. SS3D0017 has no entry, so it allows none: a grid that
        /// isn't tiles says so with [NotTileKeyed("which grid")], not a suppression.
        /// SS3D0018: three one-off reads that hang no UI on the world (a panel placed once, a gizmo's hit test, a test mouse).
        /// </summary>
        private static readonly Dictionary<string, int> AllowedSuppressions = new()
        {
            { "SS3D0001", 0 },
            { "SS3D0002", 0 },
            { "SS3D0003", 19 },
            { "SS3D0004", 7 },
            { "SS3D0005", 1 },
            { "SS3D0012", 0 },
            { "SS3D0013", 225 },
            { "SS3D0014", 49 },
            { "SS3D0015", 134 },
            { "SS3D0016", 3 },
            { "SS3D0018", 3 },
        };

        /// <summary>Any category: Roslyn matches a suppression by rule id alone.</summary>
        private static readonly Regex SuppressMessage = new(
            @"SuppressMessage\(\s*""[^""]*""\s*,\s*""(SS3D\d{4})[^""]*""(?<rest>[^\]]*)\)\]", RegexOptions.Compiled);

        private static readonly Regex Justification = new(@"Justification\s*=\s*""[^""\s][^""]*""", RegexOptions.Compiled);

        private static readonly Regex PragmaDisable = new(
            @"^[ \t]*#pragma[ \t]+warning[ \t]+disable\b[ \t]*(?<ids>[^/\r\n]*?)[ \t]*(?://[ \t]*(?<reason>\S.*))?\r?$", RegexOptions.Compiled | RegexOptions.Multiline);

        private static readonly Regex RuleId = new(@"SS3D\d{4}", RegexOptions.Compiled);

        /// <summary>A ruleset entry or compiler option naming an SS3D rule (it could only switch the rule off or down).</summary>
        private static readonly Regex ConfigRuleId = new(@"SS3D\d{4}", RegexOptions.Compiled);

        private static string ScriptsRoot => Path.Combine(Application.dataPath, "Scripts");

        private static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);

        [Test]
        public void SuppressionCounts_OnlyFall()
        {
            Dictionary<string, int> counts = Count(out _);
            List<string> failures = new();
            foreach (string rule in AllowedSuppressions.Keys.Union(counts.Keys).OrderBy(r => r))
            {
                counts.TryGetValue(rule, out int count);
                if (!AllowedSuppressions.TryGetValue(rule, out int allowed))
                {
                    failures.Add($"{rule}: {count} suppressions of a rule with no entry; fix the sites, or add the rule to AllowedSuppressions with the owner's sign-off.");
                }
                else if (count > allowed)
                {
                    failures.Add($"{rule}: {count} suppressions, more than the {allowed} allowed. Fix the new site instead of suppressing it.");
                }
                else if (count < allowed)
                {
                    failures.Add($"{rule}: {count} suppressions, fewer than the stored {allowed}. Good: lower AllowedSuppressions[\"{rule}\"] to {count} in this PR.");
                }
            }

            Assert.That(failures, Is.Empty, "Analyzer suppression ratchet (AnalyzerSuppressionRatchetTests):\n  " + string.Join("\n  ", failures));
        }

        [Test]
        public void EverySuppression_GivesAReason()
        {
            Count(out List<string> unexplained);
            Assert.That(unexplained, Is.Empty,
                "These SS3D suppressions give no reason. Add Justification = \"…\" to [SuppressMessage], or a trailing // comment to #pragma:\n  "
                + string.Join("\n  ", unexplained));
        }

        [Test]
        public void NoBlanketPragmaInSS3DCode()
        {
            List<string> blanket = new();
            foreach (string root in new[] { Path.Combine(ScriptsRoot, "SS3D"), Path.Combine(ScriptsRoot, "Tests") })
            {
                foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
                {
                    foreach (Match match in PragmaDisable.Matches(File.ReadAllText(file)))
                    {
                        if (match.Groups["ids"].Value.Trim().Length == 0)
                        {
                            blanket.Add(Relative(file));
                        }
                    }
                }
            }

            Assert.That(blanket, Is.Empty,
                "A bare #pragma warning disable switches off every rule, the SS3D ones included. Name the warnings it disables:\n  "
                + string.Join("\n  ", blanket));
        }

        [Test]
        public void NoRulesetOrCompilerOptionTouchesSS3DRules()
        {
            List<string> hits = new();
            foreach (string root in new[] { Application.dataPath, Path.Combine(ProjectRoot, "Packages") })
            {
                foreach (string file in Directory.EnumerateFiles(root, "*.ruleset", SearchOption.AllDirectories)
                             .Concat(Directory.EnumerateFiles(root, "csc.rsp", SearchOption.AllDirectories)))
                {
                    if (ConfigRuleId.IsMatch(File.ReadAllText(file)))
                    {
                        hits.Add(Relative(file));
                    }
                }
            }

            Assert.That(hits, Is.Empty,
                "These rulesets or csc.rsp files name an SS3D rule. Its severity is fixed at Error; suppress a site in code, with a reason:\n  "
                + string.Join("\n  ", hits));
        }

        /// <summary>
        /// Unity passes the analyzer to the compiler only if it imported the DLL as a RoslynAnalyzer outside any asmdef folder.
        /// If it didn't, every other check here stays green while no rule runs.
        /// </summary>
        [Test]
        public void UnityPassesTheAnalyzerToSS3DAssemblies()
        {
            string bee = Path.Combine(ProjectRoot, "Library", "Bee", "artifacts");
            string[] rsps = Directory.Exists(bee)
                ? Directory.GetDirectories(bee, "*.dag").Select(d => Path.Combine(d, "SS3D.Systems.rsp")).Where(File.Exists).ToArray()
                : new string[0];
            Assert.That(rsps, Is.Not.Empty, "Found no compiler arguments for SS3D.Systems under Library/Bee/artifacts.");
            foreach (string rsp in rsps)
            {
                Assert.That(File.ReadAllText(rsp), Does.Contain("com.ss3d.analyzers/SS3D.Analyzers.dll"),
                    $"{Relative(rsp)} doesn't pass the SS3D analyzer to the compiler; check Packages/com.ss3d.analyzers and its .meta (RoslynAnalyzer label).");
            }
        }

        private static string Relative(string path) => path.Substring(ProjectRoot.Length + 1).Replace('\\', '/');

        private static Dictionary<string, int> Count(out List<string> unexplained)
        {
            Dictionary<string, int> counts = new();
            unexplained = new List<string>();
            foreach (string file in Directory.EnumerateFiles(ScriptsRoot, "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                if (!text.Contains("SS3D0"))
                {
                    continue;
                }

                string where = "Assets" + file.Substring(Application.dataPath.Length).Replace('\\', '/');
                foreach (Match match in SuppressMessage.Matches(text))
                {
                    Add(counts, match.Groups[1].Value);
                    if (!Justification.IsMatch(match.Groups["rest"].Value))
                    {
                        unexplained.Add($"{where}: [SuppressMessage] {match.Groups[1].Value}");
                    }
                }

                foreach (Match match in PragmaDisable.Matches(text))
                {
                    MatchCollection ids = RuleId.Matches(match.Groups["ids"].Value);
                    foreach (Match id in ids)
                    {
                        Add(counts, id.Value);
                    }

                    if (ids.Count > 0 && !match.Groups["reason"].Success)
                    {
                        unexplained.Add($"{where}: #pragma warning disable {match.Groups["ids"].Value.Trim()}");
                    }
                }
            }

            return counts;
        }

        private static void Add(Dictionary<string, int> counts, string rule) =>
            counts[rule] = counts.TryGetValue(rule, out int count) ? count + 1 : 1;
    }
}
