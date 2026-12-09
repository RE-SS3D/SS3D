using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// Writes what the Code Entropy window knows about a type or a folder as a brief for a Claude Code session: the
    /// measurements, where they point, and how to refactor safely in this project.
    /// </summary>
    internal static class CodeEntropyBrief
    {
        private const int BriefMethods = 15;
        private const int BriefCandidates = 12;
        private const int BriefNames = 40;
        private const int BriefHotMethods = 10;
        private const int BriefSmells = 8;

        private static readonly UTF8Encoding Utf8 = new(false);

        public static string ComposeClass(CodeEntropyNode node, DateTime now)
        {
            ClassMetrics metrics = node.Class;
            CodeType type = metrics.Type;
            StringBuilder brief = new();
            string name = CodeEntropyAnalyzer.DisplayNameOf(type);
            string space = string.IsNullOrEmpty(type.Namespace) ? "the global namespace" : type.Namespace;

            brief.AppendLine($"# Lower the code entropy of {name}");
            brief.AppendLine();
            brief.AppendLine($"From the Code Entropy window (Tools ▸ SS3D ▸ Code Entropy), {Stamp(now)}.");
            brief.AppendLine($"{Capitalize(type.Kind)} in {space}, assembly {AssemblyOf(node)}. "
                             + $"Entropy **{metrics.Entropy.Score:0}** / 100 (0 is fine, 100 the worst in reach).");
            brief.AppendLine();

            brief.AppendLine("## Files");
            brief.AppendLine();

            foreach (CodeTypePart part in type.Parts)
            {
                brief.AppendLine($"- `{part.File.Path}:{part.Line}`: {part.CodeLines:N0} lines of code");
            }

            brief.AppendLine();
            brief.AppendLine("## Why it scores high");
            brief.AppendLine();
            bool hasFinding = false;

            foreach (EntropyFactor factor in metrics.Entropy.Factors)
            {
                if (factor.Finding != null)
                {
                    brief.AppendLine($"- {factor.Finding}");
                    hasFinding = true;
                }
            }

            if (!hasFinding)
            {
                brief.AppendLine("- Nothing past its threshold. Look for smaller wins, or leave it be.");
            }

            brief.AppendLine();
            brief.AppendLine("| Factor | Value | Fine up to | Bad from | Level |");
            brief.AppendLine("|---|---:|---:|---:|---:|");

            foreach (EntropyFactor factor in metrics.Entropy.Factors)
            {
                brief.AppendLine($"| {factor.Label} | {factor.Value} | {factor.Fine:0} | {factor.Bad:0} | "
                                 + $"{factor.Level:0.00} |");
            }

            AppendResponsibilities(brief, metrics);
            AppendMethods(brief, metrics);
            AppendHotPath(brief, metrics.HotPath);

            brief.AppendLine();
            brief.AppendLine("## Coupling");
            brief.AppendLine();
            brief.AppendLine($"- Uses {metrics.Efferent} project types: {Names(metrics.Uses)}");
            brief.AppendLine($"- Used by {metrics.Afferent}: {Names(metrics.UsedBy)}");

            brief.AppendLine();
            brief.AppendLine("## What to do");
            brief.AppendLine();
            brief.AppendLine("1. Read `AGENTS.md`, then find this type's system in `Documents/architecture/INDEX.md` and "
                             + "read its map under `Documents/architecture/systems/`, Pitfalls included.");
            brief.AppendLine("2. Read the files above and check the findings yourself. The analyzer reads tokens, "
                             + "not meaning: a responsibility group may be one job, a long method may be a table.");
            brief.AppendLine("3. Before editing, propose a plan: what to split out, extract or simplify, ranked by how "
                             + "much entropy it removes against how much it risks. Behaviour stays the same; note any "
                             + "performance problems you see, but don't fold changes to behaviour into the refactor.");

            if (metrics.HotPath.Methods.Count > 0)
            {
                brief.AppendLine("4. Per-frame cost is in scope where the fix keeps behaviour: cache lookups once, "
                                 + "use the NonAlloc physics queries, reuse buffers and lists, drop LINQ and string "
                                 + "building from per-frame paths, guard logging. Those findings are read from the code, "
                                 + "not measured, so say which ones you'd confirm in the Profiler (Window ▸ Analysis ▸ "
                                 + "Profiler, in play mode) before trading clarity for speed.");
                AppendSafetySteps(brief, metrics.Entropy.Score, 5);
            }
            else
            {
                AppendSafetySteps(brief, metrics.Entropy.Score, 4);
            }

            return brief.ToString();
        }

        public static string ComposeFolder(CodeEntropyNode node, IReadOnlyList<CodeEntropyNode> worst, DateTime now)
        {
            StringBuilder brief = new();
            string place = string.IsNullOrEmpty(node.Path) ? "the whole codebase" : node.Path;

            brief.AppendLine($"# Lower the code entropy of {place}");
            brief.AppendLine();
            brief.AppendLine($"From the Code Entropy window (Tools ▸ SS3D ▸ Code Entropy), {Stamp(now)}.");
            brief.AppendLine($"{node.ClassCount:N0} types, {node.CodeLines:N0} lines of code, entropy "
                             + $"**{node.Score:0}** / 100 averaged by lines.");
            brief.AppendLine();
            brief.AppendLine("## Highest entropy");
            brief.AppendLine();
            brief.AppendLine("| Type | Entropy | Lines | Cognitive max | Responsibilities | Uses | Used by "
                             + "| Hot-path risk | File |");
            brief.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---|");

            for (int i = 0; i < Math.Min(BriefCandidates, worst.Count); i++)
            {
                ClassMetrics metrics = worst[i].Class;
                CodeTypePart part = metrics.Type.MainPart;
                brief.AppendLine($"| {worst[i].Name} | {metrics.Entropy.Score:0} | {metrics.CodeLines} | "
                                 + $"{metrics.CognitiveMax} ({metrics.MostCognitive?.Name}) | "
                                 + $"{metrics.Responsibilities} | {metrics.Efferent} | {metrics.Afferent} | "
                                 + $"{metrics.HotPath.Risk * 100f:0} | "
                                 + $"`{part.File.Path}:{part.Line}` |");
            }

            brief.AppendLine();
            brief.AppendLine("## What to do");
            brief.AppendLine();
            brief.AppendLine("1. Read `AGENTS.md`, and the system maps (`Documents/architecture/systems/`, found from "
                             + "`Documents/architecture/INDEX.md`) for the systems these types belong to.");
            brief.AppendLine("2. Look over the candidates and pick the one or two where a refactor pays most: high "
                             + "entropy, code that changes often (check `git log`), few dependents to break. Say why.");
            brief.AppendLine("3. Propose a plan for those before editing, ranked by entropy removed against risk. "
                             + "Behaviour stays the same; per-frame fixes that keep it (cached lookups, reused "
                             + "buffers, no LINQ or string building per frame) are in scope.");
            AppendSafetySteps(brief, node.Score, 4);

            return brief.ToString();
        }

        private static void AppendResponsibilities(StringBuilder brief, ClassMetrics metrics)
        {
            brief.AppendLine();
            brief.AppendLine($"## Responsibilities ({metrics.Responsibilities})");
            brief.AppendLine();
            brief.AppendLine("Groups of members tied by shared fields or calls (LCOM4); groups with nothing between "
                             + "them are candidates to live apart.");
            brief.AppendLine();

            for (int i = 0; i < metrics.Groups.Count; i++)
            {
                Responsibility group = metrics.Groups[i];
                string state = group.Fields.Count > 0 ? $"; state: {Names(group.Fields)}" : "";
                brief.AppendLine($"{i + 1}. {group.CodeLines:N0} lines: {Names(group.Members)}{state}");
            }

            if (metrics.StatelessMembers.Count > 0)
            {
                brief.AppendLine($"- Stateless helpers: {Names(metrics.StatelessMembers)}");
            }

            if (metrics.PlainProperties.Count > 0)
            {
                brief.AppendLine($"- Plain properties: {Names(metrics.PlainProperties)}");
            }
        }

        private static void AppendMethods(StringBuilder brief, ClassMetrics metrics)
        {
            brief.AppendLine();
            brief.AppendLine("## Hardest members");
            brief.AppendLine();
            brief.AppendLine("| Member | Cognitive | Cyclomatic | Nesting | Lines | Parameters | At |");
            brief.AppendLine("|---|---:|---:|---:|---:|---:|---|");

            for (int i = 0; i < Math.Min(BriefMethods, metrics.Methods.Count); i++)
            {
                MethodMetrics method = metrics.Methods[i];
                CodeMethod code = method.Method;
                brief.AppendLine($"| {method.Name} | {method.Cognitive} | {method.Cyclomatic} | {method.MaxNesting} | "
                                 + $"{method.CodeLines} | {code.ParameterCount} | `{code.File.Path}:{code.Line}` |");
            }
        }

        private static void AppendHotPath(StringBuilder brief, HotPathReport hotPath)
        {
            if (hotPath.Entries.Count == 0)
            {
                return;
            }

            brief.AppendLine();
            brief.AppendLine($"## Per-frame cost (read from the code) · risk {hotPath.Risk * 100f:0} / 100");
            brief.AppendLine();
            brief.AppendLine($"Per-frame members: {string.Join(", ", hotPath.Entries)}, reaching "
                             + $"{hotPath.HotMemberCount} members through direct calls. A smell in a loop weighs double, "
                             + "one behind a condition (or in a member only reached behind one) half.");
            brief.AppendLine();

            if (hotPath.Methods.Count == 0)
            {
                brief.AppendLine("Nothing costly found on those paths.");

                return;
            }

            brief.AppendLine("| Member | Reached from | Weight | Smells |");
            brief.AppendLine("|---|---|---:|---|");

            for (int i = 0; i < Math.Min(BriefHotMethods, hotPath.Methods.Count); i++)
            {
                HotMethod hot = hotPath.Methods[i];
                CodeMethod code = hot.Method.Method;
                List<string> smells = new();

                for (int j = 0; j < Math.Min(BriefSmells, hot.Smells.Count); j++)
                {
                    smells.Add(hot.Smells[j].Describe());
                }

                if (hot.Smells.Count > BriefSmells)
                {
                    smells.Add($"and {hot.Smells.Count - BriefSmells} more");
                }

                string reach = hot.IsConditional ? $"{hot.Entry}, sometimes" : hot.Entry;
                brief.AppendLine($"| {hot.Method.Name} `{code.File.Path}:{code.Line}` | {reach} | {hot.Weight:0.#} | "
                                 + $"{string.Join("; ", smells)} |");
            }
        }

        private static void AppendSafetySteps(StringBuilder brief, float score, int number)
        {
            brief.AppendLine($"{number}. Mind what breaks without a compile error: a renamed serialized field loses its "
                             + "prefab and scene values (keep `[FormerlySerializedAs]`), a type moved out of "
                             + "`[SerializeReference]` data needs `[MovedFrom]`, reflection by name (`GetField(\"…\")`, "
                             + "tests' private-field helpers) stops finding its member, and renaming or reordering RPCs "
                             + "and SyncVars breaks old clients (`Protocol-Bump: yes`, `AGENTS.md` Versioning). A type you "
                             + "split must stay under `ClassSizeRatchetTests`.");
            brief.AppendLine($"{number + 1}. Verify as `AGENTS.md` asks (Testing): compile, run the tests that cover the "
                             + "code, then press Analyze in Code Entropy and report the new score against "
                             + $"{score:0}.");
        }

        /// <summary>
        /// Writes a brief to <c>Library/ClaudeCode/CodeEntropy/&lt;time&gt;/brief.md</c> under
        /// <paramref name="projectRoot"/> and returns its path.
        /// </summary>
        public static string Write(string projectRoot, string brief, DateTime now)
        {
            string stamp = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string inbox = Path.Combine(projectRoot, "Library", "ClaudeCode", "CodeEntropy");
            string folder = Path.Combine(inbox, stamp);

            for (int suffix = 2; Directory.Exists(folder); suffix++)
            {
                folder = Path.Combine(inbox, $"{stamp}-{suffix}");
            }

            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "brief.md");
            File.WriteAllText(path, brief, Utf8);

            return path.Replace('\\', '/');
        }

        private static string AssemblyOf(CodeEntropyNode node)
        {
            int slash = node.Path.IndexOf('/');

            return slash > 0 ? node.Path.Substring(0, slash) : node.Path;
        }

        private static string Names(List<string> names)
        {
            if (names.Count == 0)
            {
                return "none";
            }

            string shown = string.Join(", ", names.GetRange(0, Math.Min(BriefNames, names.Count)));

            return names.Count > BriefNames ? $"{shown} and {names.Count - BriefNames} more" : shown;
        }

        private static string Capitalize(string word)
        {
            return string.IsNullOrEmpty(word) ? word : char.ToUpperInvariant(word[0]) + word.Substring(1);
        }

        private static string Stamp(DateTime now)
        {
            return now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
