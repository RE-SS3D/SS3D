using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace SS3D.Editor.CodeEntropy
{
    internal enum CodeEntropySizeBy
    {
        Lines,
        Members,
    }

    /// <summary>A tile of the treemap: an assembly, a folder or a class.</summary>
    internal sealed class CodeEntropyNode
    {
        public string Name;
        public string Path;
        public CodeEntropyNode Parent;
        public ClassMetrics Class;
        public int CodeLines;
        public int MemberCount;
        public int ClassCount;

        /// <summary>The classes' scores averaged by their lines.</summary>
        public float Score;

        public readonly List<CodeEntropyNode> Children = new();

        public bool IsClass => Class != null;

        public float WeightOf(CodeEntropySizeBy sizeBy)
        {
            return Math.Max(sizeBy == CodeEntropySizeBy.Lines ? CodeLines : MemberCount, 1);
        }

        public void Sort(CodeEntropySizeBy sizeBy)
        {
            Children.Sort((a, b) => b.WeightOf(sizeBy).CompareTo(a.WeightOf(sizeBy)));

            foreach (CodeEntropyNode child in Children)
            {
                child.Sort(sizeBy);
            }
        }

        /// <summary>The types under this node, highest entropy first.</summary>
        public List<CodeEntropyNode> WorstClasses()
        {
            List<CodeEntropyNode> classes = new();
            CollectClasses(classes);
            classes.Sort((a, b) => b.Score.CompareTo(a.Score));

            return classes;
        }

        private void CollectClasses(List<CodeEntropyNode> classes)
        {
            foreach (CodeEntropyNode child in Children)
            {
                if (child.IsClass)
                {
                    classes.Add(child);
                }
                else
                {
                    child.CollectClasses(classes);
                }
            }
        }

        public CodeEntropyNode GetOrAddChild(string name)
        {
            foreach (CodeEntropyNode child in Children)
            {
                if (!child.IsClass && child.Name == name)
                {
                    return child;
                }
            }

            CodeEntropyNode added = new()
            {
                Name = name,
                Path = string.IsNullOrEmpty(Path) ? name : Path + "/" + name,
                Parent = this,
            };

            Children.Add(added);

            return added;
        }
    }

    internal sealed class CodeEntropyReport
    {
        public string Folder;
        public CodeEntropyNode Root;
        public List<ClassMetrics> Classes;
        public int FileCount;
        public int CodeLines;
        public TimeSpan Elapsed;
    }

    /// <summary>Reads every C# file under a folder, measures each type, and arranges them by assembly and folder.</summary>
    internal static class CodeEntropyAnalyzer
    {
        public const string DefaultAssembly = "Assembly-CSharp";

        public static CodeEntropyReport Analyze(string folder, Action<int, int, string> progress = null)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            string[] files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.Ordinal);
            CodeStructureParser parser = new();
            int codeLines = 0;

            for (int i = 0; i < files.Length; i++)
            {
                string path = files[i].Replace('\\', '/');
                progress?.Invoke(i, files.Length, path);
                CSharpSource source = CSharpLexer.Lex(File.ReadAllText(path));
                codeLines += source.CodeLineCount;
                parser.Parse(path, source);
            }

            List<ClassMetrics> classes = CodeMetrics.Measure(parser.Types);
            AssemblyFinder assemblies = new();

            return new CodeEntropyReport
            {
                Folder = folder,
                Root = BuildTree(classes, assemblies.Locate),
                Classes = classes,
                FileCount = files.Length,
                CodeLines = codeLines,
                Elapsed = stopwatch.Elapsed,
            };
        }

        /// <summary>
        /// Nests classes under their assembly and the folders below it. <paramref name="locate"/> gives a file's
        /// assembly and its folder relative to the assembly's.
        /// </summary>
        public static CodeEntropyNode BuildTree(IEnumerable<ClassMetrics> classes,
            Func<string, (string Assembly, string Folder)> locate)
        {
            CodeEntropyNode root = new() { Name = "All", Path = string.Empty };

            foreach (ClassMetrics metrics in classes)
            {
                (string assembly, string folder) = locate(metrics.Type.MainPart.File.Path);
                CodeEntropyNode parent = root.GetOrAddChild(assembly);

                foreach (string segment in folder.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    parent = parent.GetOrAddChild(segment);
                }

                parent.Children.Add(new CodeEntropyNode
                {
                    Name = DisplayNameOf(metrics.Type),
                    Path = parent.Path + "/" + DisplayNameOf(metrics.Type),
                    Parent = parent,
                    Class = metrics,
                    CodeLines = metrics.CodeLines,
                    MemberCount = metrics.MemberCount,
                    ClassCount = 1,
                    Score = metrics.Entropy.Score,
                });
            }

            Total(root);
            root.Sort(CodeEntropySizeBy.Lines);

            return root;
        }

        private static void Total(CodeEntropyNode node)
        {
            if (node.IsClass)
            {
                return;
            }

            float weightedScore = 0f;

            foreach (CodeEntropyNode child in node.Children)
            {
                Total(child);
                node.CodeLines += child.CodeLines;
                node.MemberCount += child.MemberCount;
                node.ClassCount += child.ClassCount;
                weightedScore += child.Score * child.CodeLines;
            }

            node.Score = node.CodeLines > 0 ? weightedScore / node.CodeLines : 0f;
        }

        /// <summary>The type's name with the types it sits in, as in <c>Outer.Inner</c>.</summary>
        public static string DisplayNameOf(CodeType type)
        {
            string name = type.Name;

            for (CodeType outer = type.DeclaringType; outer != null; outer = outer.DeclaringType)
            {
                name = outer.Name + "." + name;
            }

            return name;
        }

        /// <summary>
        /// The name an .asmdef declares, which needn't match its file's (<c>SS3D.Tests.EditMode.asmdef</c> names
        /// <c>SS3D.Tests.AssetAudit</c>); the file's name if it can't be read.
        /// </summary>
        public static string AssemblyNameOf(string definitionPath, string definitionText)
        {
            Match name = AssemblyName.Match(definitionText ?? string.Empty);

            return name.Success ? name.Groups[1].Value : System.IO.Path.GetFileNameWithoutExtension(definitionPath);
        }

        private static readonly Regex AssemblyName = new("\"name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        /// <summary>Finds the .asmdef owning each folder, by the name it declares.</summary>
        private sealed class AssemblyFinder
        {
            private readonly Dictionary<string, (string Name, string Folder)> _byFolder = new();

            public (string Assembly, string Folder) Locate(string filePath)
            {
                string folder = System.IO.Path.GetDirectoryName(filePath)?.Replace('\\', '/') ?? string.Empty;
                (string name, string assemblyFolder) = Find(folder);
                string relative = folder.Length > assemblyFolder.Length ? folder.Substring(assemblyFolder.Length + 1) : "";

                return (name, relative);
            }

            private (string Name, string Folder) Find(string folder)
            {
                if (_byFolder.TryGetValue(folder, out (string Name, string Folder) found))
                {
                    return found;
                }

                string[] definitions = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.asmdef") : Array.Empty<string>();
                string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');

                if (definitions.Length > 0)
                {
                    found = (AssemblyNameOf(definitions[0], File.ReadAllText(definitions[0])), folder);
                }
                else if (string.IsNullOrEmpty(parent) || folder == "Assets" || parent == folder)
                {
                    found = (DefaultAssembly, folder);
                }
                else
                {
                    found = Find(parent);
                }

                _byFolder[folder] = found;

                return found;
            }
        }
    }
}
