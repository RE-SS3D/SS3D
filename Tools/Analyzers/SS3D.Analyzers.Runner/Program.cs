using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace SS3D.Analyzers.Runner
{
    /// <summary>
    /// Usage, from the repository root, with a Library Unity has compiled at least once:
    ///   dotnet run --project Tools/Analyzers/SS3D.Analyzers.Runner -- check [--suppressed] [--rule SS3D0005] [--external UNT0007,UNT0008] [--compile-errors]
    ///   dotnet run --project Tools/Analyzers/SS3D.Analyzers.Runner -- rename [--dry-run] [--kind static|instance|const|event] [--as Type.field=NewName ...]
    /// Sources are read from disk, so the result reflects the working tree; asmdef references come from the rsp
    /// files, so a new asmdef reference shows up only after Unity regenerates them.
    /// </summary>
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            string root = Directory.GetCurrentDirectory();
            if (!Directory.Exists(Path.Combine(root, "Library", "Bee")))
            {
                Console.Error.WriteLine("Run from the repository root (needs Library/Bee).");
                return 2;
            }

            string command = args.Length > 0 ? args[0] : "check";
            List<CSharpCompilation> compilations = Loader.Load(root);
            Console.Error.WriteLine($"Loaded {compilations.Count} assemblies with SS3D code.");

            switch (command)
            {
                case "check":
                    return await Check.Run(compilations, root, args);
                case "rename":
                    return await Rename.Run(compilations, root, args);
                default:
                    Console.Error.WriteLine("Commands: check, rename");
                    return 2;
            }
        }

        internal static string Option(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        internal static string Relative(string root, string path) =>
            Path.GetRelativePath(root, path).Replace('\\', '/');
    }

    internal static class Loader
    {
        public static List<CSharpCompilation> Load(string root)
        {
            string dag = Directory.GetDirectories(Path.Combine(root, "Library", "Bee", "artifacts"), "*.dag")
                .Where(d => File.Exists(Path.Combine(d, "SS3D.Core.rsp")))
                // The newest compile: Unity rewrites an assembly's rsp only when its files change, so SS3D.Core.rsp alone can
                // name an old player build's folder over the editor's current one.
                .OrderByDescending(d => Directory.GetFiles(d, "*.rsp").Max(File.GetLastWriteTimeUtc))
                .First();

            var parsed = new Dictionary<string, CSharpCommandLineArguments>();
            foreach (string rsp in Directory.GetFiles(dag, "*.rsp"))
            {
                if (rsp.EndsWith(".mvfrm.rsp", StringComparison.Ordinal))
                {
                    continue;
                }

                // Only assemblies with SS3D code: the analyzers scope by path, and SS3D editor code lives in
                // assemblies not named SS3D.* (CargoEditorAssembly, VisionEditor).
                string text = File.ReadAllText(rsp);
                if (!text.Contains("\"Assets/Scripts/SS3D/", StringComparison.Ordinal)
                    && !text.Contains("\"Assets/Scripts/Tests/", StringComparison.Ordinal))
                {
                    continue;
                }

                string name = Path.GetFileNameWithoutExtension(rsp);
                parsed[name] = CSharpCommandLineParser.Default.Parse(new[] { "@" + rsp }, root, sdkDirectory: null);
            }

            var built = new Dictionary<string, CSharpCompilation>();
            CSharpCompilation Build(string name)
            {
                if (built.TryGetValue(name, out CSharpCompilation done))
                {
                    return done;
                }

                CSharpCommandLineArguments a = parsed[name];
                var references = new List<MetadataReference>();
                foreach (CommandLineReference r in a.MetadataReferences)
                {
                    string file = Path.GetFileName(r.Reference);
                    string refName = file.EndsWith(".ref.dll", StringComparison.Ordinal) ? file[..^8] : Path.GetFileNameWithoutExtension(file);
                    if (refName != name && parsed.ContainsKey(refName))
                    {
                        references.Add(Build(refName).ToMetadataReference());
                    }
                    else
                    {
                        string path = Path.IsPathRooted(r.Reference) ? r.Reference : Path.Combine(root, r.Reference);
                        references.Add(MetadataReference.CreateFromFile(path));
                    }
                }

                var trees = a.SourceFiles.Where(f =>
                {
                    if (File.Exists(f.Path))
                    {
                        return true;
                    }

                    Console.Error.WriteLine($"warning: {name}.rsp lists a deleted file {f.Path}; let Unity recompile to refresh");
                    return false;
                }).Select(f =>
                {
                    string text = File.ReadAllText(f.Path);
                    return CSharpSyntaxTree.ParseText(SourceText.From(text, Encoding.UTF8), a.ParseOptions, f.Path);
                }).ToList();

                CSharpCompilation compilation = CSharpCompilation.Create(name, trees, references,
                    a.CompilationOptions.WithSpecificDiagnosticOptions(ImmutableDictionary<string, ReportDiagnostic>.Empty));

                // Run the source generators Unity runs (Coimbra's events), so the code binds as it does in Unity.
                var generators = a.AnalyzerReferences
                    .Select(r => new AnalyzerFileReference(Path.IsPathRooted(r.FilePath) ? r.FilePath : Path.Combine(root, r.FilePath), Loader.AssemblyLoader))
                    .SelectMany(r => r.GetGenerators(LanguageNames.CSharp))
                    .ToList();
                if (generators.Count > 0)
                {
                    CSharpGeneratorDriver.Create(generators, parseOptions: a.ParseOptions)
                        .RunGeneratorsAndUpdateCompilation(compilation, out Compilation generated, out _);
                    compilation = (CSharpCompilation)generated;
                }

                AnalyzerPaths[name] = a.AnalyzerReferences
                    .Select(r => Path.IsPathRooted(r.FilePath) ? r.FilePath : Path.Combine(root, r.FilePath)).ToList();
                built[name] = compilation;
                return compilation;
            }

            List<CSharpCompilation> result = parsed.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(Build).ToList();
            var listed = new HashSet<string>(parsed.Values.SelectMany(a => a.SourceFiles).Select(f => Path.GetFullPath(f.Path)));
            foreach (string file in Directory.GetFiles(Path.Combine(root, "Assets", "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                bool ss3d = file.Contains("/Scripts/SS3D/", StringComparison.Ordinal) || file.Contains("/Scripts/Tests/", StringComparison.Ordinal);
                if (ss3d && !listed.Contains(Path.GetFullPath(file)))
                {
                    Console.Error.WriteLine($"warning: {Program.Relative(root, file)} is in no rsp; let Unity recompile to analyze it");
                }
            }

            return result;
        }

        public static readonly IAnalyzerAssemblyLoader AssemblyLoader = new DefaultLoader();

        /// <summary>The analyzer DLLs Unity passes each assembly (Roslynator, Microsoft.Unity.Analyzers, …).</summary>
        public static readonly Dictionary<string, List<string>> AnalyzerPaths = new();

        private sealed class DefaultLoader : IAnalyzerAssemblyLoader
        {
            public void AddDependencyLocation(string fullPath)
            {
            }

            public System.Reflection.Assembly LoadFromPath(string fullPath) =>
                System.Reflection.Assembly.LoadFrom(fullPath);
        }

        public static ImmutableArray<DiagnosticAnalyzer> Analyzers() =>
            typeof(SS3D.Analyzers.NamingAnalyzer).Assembly.GetTypes()
                .Where(t => typeof(DiagnosticAnalyzer).IsAssignableFrom(t) && !t.IsAbstract)
                .Select(t => (DiagnosticAnalyzer)Activator.CreateInstance(t))
                .ToImmutableArray();

        public static async Task<ImmutableArray<Diagnostic>> Analyze(CSharpCompilation compilation, bool includeSuppressed,
            ISet<string> externalIds = null)
        {
            var options = new CompilationWithAnalyzersOptions(
                new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty), null,
                concurrentAnalysis: true, logAnalyzerExecutionTime: false, reportSuppressedDiagnostics: includeSuppressed);
            ImmutableArray<DiagnosticAnalyzer> analyzers = Analyzers();
            if (externalIds != null && externalIds.Count > 0)
            {
                // Unity's other analyzers, for the given ids only, raised to warning whatever their default severity.
                analyzers = analyzers.AddRange(AnalyzerPaths[compilation.AssemblyName]
                    .SelectMany(path => new AnalyzerFileReference(path, AssemblyLoader).GetAnalyzers(LanguageNames.CSharp))
                    .Where(a => a.SupportedDiagnostics.Any(d => externalIds.Contains(d.Id))));
                compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
                    externalIds.ToImmutableDictionary(id => id, _ => ReportDiagnostic.Warn)));
            }

            var withAnalyzers = compilation.WithAnalyzers(analyzers, options);
            ImmutableArray<Diagnostic> all = await withAnalyzers.GetAnalyzerDiagnosticsAsync();
            return all.Where(d => (d.Id.StartsWith("SS3D", StringComparison.Ordinal) || externalIds != null && externalIds.Contains(d.Id))
                    && (includeSuppressed || !d.IsSuppressed)
                    && (d.Location.SourceTree == null || IsSS3DPath(d.Location.SourceTree.FilePath)))
                .ToImmutableArray();
        }

        private static bool IsSS3DPath(string path) =>
            path.Replace('\\', '/').Contains("Assets/Scripts/SS3D/", StringComparison.Ordinal)
            || path.Replace('\\', '/').Contains("Assets/Scripts/Tests/", StringComparison.Ordinal);
    }

    internal static class Check
    {
        public static async Task<int> Run(List<CSharpCompilation> compilations, string root, string[] args)
        {
            bool suppressed = args.Contains("--suppressed");
            bool compileErrors = args.Contains("--compile-errors");
            string rule = Program.Option(args, "--rule");
            string external = Program.Option(args, "--external");
            ISet<string> externalIds = external == null ? null : new HashSet<string>(external.Split(','));
            var counts = new SortedDictionary<string, (int open, int suppressed)>();
            int open = 0;

            foreach (CSharpCompilation c in compilations)
            {
                if (compileErrors)
                {
                    foreach (Diagnostic d in c.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(20))
                    {
                        Console.WriteLine($"{c.AssemblyName}: {d}");
                    }
                }

                foreach (Diagnostic d in (await Loader.Analyze(c, suppressed, externalIds)).OrderBy(d => d.Location.SourceTree?.FilePath).ThenBy(d => d.Location.SourceSpan.Start))
                {
                    if (rule != null && d.Id != rule)
                    {
                        continue;
                    }

                    (int o, int s) = counts.TryGetValue(d.Id, out var v) ? v : (0, 0);
                    counts[d.Id] = d.IsSuppressed ? (o, s + 1) : (o + 1, s);
                    if (!d.IsSuppressed)
                    {
                        open++;
                    }

                    FileLinePositionSpan span = d.Location.GetLineSpan();
                    Console.WriteLine($"{Program.Relative(root, span.Path)}:{span.StartLinePosition.Line + 1}: {(d.IsSuppressed ? "suppressed " : "")}{d.Id} {d.GetMessage()}");
                }
            }

            foreach (var kv in counts)
            {
                Console.Error.WriteLine($"{kv.Key}: {kv.Value.open} open, {kv.Value.suppressed} suppressed");
            }

            return open == 0 ? 0 : 1;
        }
    }

    /// <summary>
    /// Renames the fields and events SS3D0005 flags. Every reference is found by symbol in the declaring
    /// compilation (private members can't be seen from another assembly), and a rename whose new name
    /// would collide with or be shadowed by anything in scope at any reference is skipped and listed.
    /// </summary>
    internal static class Rename
    {
        public static async Task<int> Run(List<CSharpCompilation> compilations, string root, string[] args)
        {
            bool dryRun = args.Contains("--dry-run");
            string kind = Program.Option(args, "--kind");

            // --as Type.field=NewName, repeatable: a hand-picked name where the mechanical one clashes.
            var overrides = new Dictionary<string, string>();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (args[i] == "--as" && args[i + 1].Split('=') is { Length: 2 } pair)
                {
                    overrides[pair[0]] = pair[1];
                }
            }
            var edits = new Dictionary<string, List<TextChange>>();
            var skipped = new List<string>();
            int renamed = 0;

            foreach (CSharpCompilation c in compilations)
            {
                foreach (Diagnostic d in await Loader.Analyze(c, includeSuppressed: false))
                {
                    if (d.Id != "SS3D0005" || d.Location.SourceTree == null)
                    {
                        continue;
                    }

                    SemanticModel declModel = c.GetSemanticModel(d.Location.SourceTree);
                    SyntaxNode node = d.Location.SourceTree.GetRoot().FindNode(d.Location.SourceSpan);
                    ISymbol symbol = declModel.GetDeclaredSymbol(node);
                    if (symbol == null)
                    {
                        skipped.Add($"{Where(root, d)} {d.GetMessage()}: no symbol");
                        continue;
                    }

                    string symbolKind = Kind(symbol);
                    if (kind != null && kind != symbolKind)
                    {
                        continue;
                    }

                    if (!overrides.TryGetValue($"{symbol.ContainingType.Name}.{symbol.Name}", out string newName))
                    {
                        newName = symbolKind == "instance" ? ToUnderscoreCamel(symbol.Name) : ToPascal(symbol.Name);
                    }

                    string conflict = FindConflict(c, symbol, newName, out List<Location> locations);
                    if (conflict != null)
                    {
                        skipped.Add($"{Where(root, d)} {symbol.Name} → {newName}: {conflict}");
                        continue;
                    }

                    Console.WriteLine($"{Where(root, d)} {symbol.Name} → {newName} ({locations.Count} sites)");
                    renamed++;
                    foreach (Location l in locations)
                    {
                        string path = l.SourceTree.FilePath;
                        if (!edits.TryGetValue(path, out List<TextChange> list))
                        {
                            edits[path] = list = new List<TextChange>();
                        }

                        list.Add(new TextChange(l.SourceSpan, newName));
                    }
                }
            }

            foreach (string s in skipped)
            {
                Console.WriteLine("SKIPPED " + s);
            }

            Console.Error.WriteLine($"{renamed} renames over {edits.Count} files, {skipped.Count} skipped.");
            if (dryRun)
            {
                return 0;
            }

            foreach (var (path, changes) in edits)
            {
                byte[] bytes = File.ReadAllBytes(path);
                bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
                SourceText text = SourceText.From(File.ReadAllText(path));
                List<TextChange> distinct = changes.GroupBy(ch => ch.Span).Select(g => g.First()).ToList();
                File.WriteAllText(path, text.WithChanges(distinct).ToString(), new UTF8Encoding(bom));
            }

            return 0;
        }

        private static string Where(string root, Diagnostic d)
        {
            FileLinePositionSpan span = d.Location.GetLineSpan();
            return $"{Program.Relative(root, span.Path)}:{span.StartLinePosition.Line + 1}";
        }

        private static string Kind(ISymbol symbol) => symbol switch
        {
            IEventSymbol => "event",
            IFieldSymbol { IsConst: true } => "const",
            IFieldSymbol { IsStatic: true } => "static",
            _ => "instance",
        };

        private static string FindConflict(CSharpCompilation c, ISymbol symbol, string newName, out List<Location> locations)
        {
            locations = new List<Location>();
            if (newName == symbol.Name || !SyntaxFacts.IsValidIdentifier(newName) || SyntaxFacts.GetKeywordKind(newName) != SyntaxKind.None)
            {
                return "no valid new name";
            }

            // Declarations (partial events have one; fields have one).
            foreach (Location l in symbol.Locations.Where(l => l.IsInSource))
            {
                locations.Add(l);
            }

            // Anything already named newName in the type, or visible from its bases.
            for (INamedTypeSymbol t = symbol.ContainingType; t != null; t = t.BaseType)
            {
                if (t.GetMembers(newName).Any(m => t.Equals(symbol.ContainingType, SymbolEqualityComparer.Default)
                    || m.DeclaredAccessibility != Accessibility.Private))
                {
                    return $"{t.Name} already has a member {newName}";
                }
            }

            if (symbol.ContainingType.GetTypeMembers(newName).Any() || symbol.ContainingType.Name == newName)
            {
                return "a type of that name is in scope";
            }

            foreach (SyntaxTree tree in c.SyntaxTrees)
            {
                if (!tree.GetText().ToString().Contains(symbol.Name, StringComparison.Ordinal))
                {
                    continue;
                }

                SemanticModel model = c.GetSemanticModel(tree);
                foreach (SyntaxToken token in tree.GetRoot().DescendantTokens(descendIntoTrivia: true))
                {
                    if (!token.IsKind(SyntaxKind.IdentifierToken) || token.ValueText != symbol.Name)
                    {
                        continue;
                    }

                    SyntaxNode parent = token.Parent;
                    if (parent is not IdentifierNameSyntax name)
                    {
                        continue;
                    }

                    ISymbol bound = model.GetSymbolInfo(name).Symbol ?? model.GetSymbolInfo(name).CandidateSymbols.FirstOrDefault();
                    if (bound == null || !SymbolEqualityComparer.Default.Equals(bound.OriginalDefinition, symbol.OriginalDefinition))
                    {
                        continue;
                    }

                    bool qualified = name.Parent is MemberAccessExpressionSyntax ma && ma.Name == name
                        || name.Parent is QualifiedNameSyntax qn && qn.Right == name
                        || name.Parent is MemberBindingExpressionSyntax;
                    if (!qualified)
                    {
                        ImmutableArray<ISymbol> visible = model.LookupSymbols(name.SpanStart, name: newName);
                        if (!visible.IsEmpty)
                        {
                            return $"'{newName}' already means {visible[0].Kind} {visible[0].ToDisplayString()} at {tree.FilePath}:{tree.GetLineSpan(name.Span).StartLinePosition.Line + 1}";
                        }
                    }

                    locations.Add(name.GetLocation());
                }
            }

            // Occurrences the compiler never bound: inactive #if branches. A private member can only be named
            // inside its type's own declarations, so only those files need checking.
            IEnumerable<SyntaxTree> candidates = symbol.DeclaredAccessibility == Accessibility.Private
                ? symbol.ContainingType.DeclaringSyntaxReferences.Select(r => r.SyntaxTree).Distinct()
                : c.SyntaxTrees;
            foreach (SyntaxTree tree in candidates)
            {
                foreach (SyntaxTrivia trivia in tree.GetRoot().DescendantTrivia().Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
                {
                    if (Regex.IsMatch(trivia.ToString(), $@"\b{Regex.Escape(symbol.Name)}\b"))
                    {
                        return $"appears in an inactive #if branch in {tree.FilePath}";
                    }
                }
            }

            return null;
        }

        internal static string ToUnderscoreCamel(string name)
        {
            string core = Core(name);
            return "_" + char.ToLowerInvariant(core[0]) + core[1..];
        }

        internal static string ToPascal(string name)
        {
            string core = Core(name);
            return char.ToUpperInvariant(core[0]) + core[1..];
        }

        /// <summary>Strips m_/s_/k_/_ prefixes and joins snake_case or SCREAMING_CASE parts in camel form.</summary>
        private static string Core(string name)
        {
            string n = Regex.Replace(name, "^(m_|s_|k_|_)+", "");
            if (n.Contains('_'))
            {
                bool screaming = n.ToUpperInvariant() == n;
                string[] parts = n.Split('_', StringSplitOptions.RemoveEmptyEntries);
                n = string.Concat(parts.Select((p, i) =>
                {
                    string part = screaming ? p.ToLowerInvariant() : p;
                    return i == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..];
                }));
            }
            else if (n.Length > 1 && n.ToUpperInvariant() == n && n.Any(char.IsLetter))
            {
                n = n[0] + n[1..].ToLowerInvariant();
            }

            return n;
        }
    }
}
