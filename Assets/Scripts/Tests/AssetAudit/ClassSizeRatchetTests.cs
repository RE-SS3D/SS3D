using System;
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
    /// It reads source, not assemblies, and ratchets: today's sizes are stored here and may only fall. The point is a
    /// visible diff at review time. Shrinking a number is welcome; raising one needs a reason in the PR.
    /// </summary>
    public sealed class ClassSizeRatchetTests
    {
        /// <summary>A class not listed in <see cref="GrandfatheredClassLines"/> may not grow past this many lines.</summary>
        private const int MaxUnlistedClassLines = 900;

        /// <summary>A listed class may grow this much past its entry before the entry must be updated in the same PR.</summary>
        private const float GrandfatherSlack = 0.10f;

        /// <summary>
        /// G3: lines per type (summed over its partial files) on 2026-11-10, for every type over
        /// <see cref="MaxUnlistedClassLines"/>. Lower an entry when a split lands; delete it once the type is under the cap.
        /// </summary>
        private static readonly Dictionary<string, int> GrandfatheredClassLines = new()
        {
            // TECH_DEBT §1.9 and the plan's Phase 4-7 splits.
            // 2026-11-14: +266 over 2200. About 202 lines are earlier drift (2402 before this change); about 64 are the
            // systems view hub partial, which map-editor-systems-views (Code split) puts on the hub. Its logic lives in
            // SystemsViewPublisher and MapEditorSystemsViewClient.
            // 2026-11-18: +295 over 2466. About 222 lines are earlier drift (2688 before this change); 73 are the map
            // editor build-mode conveniences' tool wiring (room tool, right-click drop, palette pick to Construct, Auto
            // Subfloor). Their logic lives in MapEditorPlacementRules, ConstructionRoomTool and ConstructionAutoFacing.
            { "MapEditorSubSystem", 2761 },
            { "MapEditorView", 2072 },
            // 2026-12-03: +168 over 1663. All but one line is earlier drift (1830 before this change); the FishNet 4
            // port subscribes the intent SyncVar's OnChange in OnAwake.
            { "InteractionController", 1831 },
            { "MainHudSubSystem", 1628 },
            { "CombatInteractionNetwork", 1483 },
            { "AreaSubSystem", 1439 },
            { "ConstructionHologramManager", 1408 },
            { "AutomationSubSystem", 1098 },
            { "TileMap", 1219 },
            // 2026-12-03: +341 over 1204. About 112 lines are earlier drift (1316 before this change); 229 are the electric
            // shock (Ragdoll.Shock: the server RPC, and the stiff spasm and twitch on the physics authority's bones, which
            // need the ragdoll's parts, joints and state). The standing shake lives in ShockJitterView.
            { "Ragdoll", 1545 },
            { "MainMenuSubSystem", 1014 },
            { "StoragePanelHost", 972 },
            // Over the cap but not yet planned for a split.
            { "LobbyLifecyclePilot", 2398 },
            // +~130 for the hand-keyed Peaceful locomotion (its own partial file, HandKeyed.cs; 2026-11).
            { "HumanoidLocomotionBlendSetup", 2470 },
            { "HumanHealthController", 1150 },
            { "AtmosSimulation", 975 },
            { "LocalSpeechBubbleView", 955 },
            // 2026-12-04: +142 over 932. About 90 lines are earlier drift (1022 before this change); 52 are the #1536
            // replay-order fix (host skips its client replay, a late remove hands the item back). Once presentation follows
            // the item's synced container after the FishNet 4 port, the LocalHolder order fixes go and this can drop again.
            { "AttachedContainer", 1074 },
            { "Item", 901 },
        };

        private static readonly Regex TypeDeclaration = new(
            @"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|unsafe|readonly)\s+)*(?:class|struct|interface|record|enum)\s+(\w+)",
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
                    int limit = (int)Math.Ceiling(allowed * (1f + GrandfatherSlack));
                    if (size.Value > limit)
                    {
                        failures.Add($"{size.Key}: {size.Value} lines, more than 10 % over its entry ({allowed}). Split it, or update its entry in this PR and say why.");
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

                // A file counts toward the first type it declares: partial files of one class sum together.
                string type = lines.Select(l => TypeDeclaration.Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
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
