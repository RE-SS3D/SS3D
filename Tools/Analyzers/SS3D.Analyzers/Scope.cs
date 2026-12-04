using System;
using Microsoft.CodeAnalysis;

namespace SS3D.Analyzers
{
    /// <summary>
    /// Which code a rule looks at. The DLL sits outside every asmdef folder, so Unity hands it every
    /// assembly in the project. Scope goes by file path, because SS3D editor code also lives in assemblies
    /// not named SS3D.* (CargoEditorAssembly, VisionEditor).
    /// </summary>
    internal static class Scope
    {
        private const string SS3DRoot = "Assets/Scripts/SS3D/";
        private const string TestsRoot = "Assets/Scripts/Tests/";

        private static string PathOf(SyntaxTree tree) => (tree?.FilePath ?? string.Empty).Replace('\\', '/');

        /// <summary>SS3D game code or SS3D tests.</summary>
        public static bool IsSS3D(SyntaxTree tree)
        {
            string path = PathOf(tree);
            return path.Contains(SS3DRoot) || path.Contains(TestsRoot);
        }

        public static bool IsTest(SyntaxTree tree) => PathOf(tree).Contains(TestsRoot);

        /// <summary>
        /// Editor-only code: a file under an Editor folder (Unity compiles it into the surrounding asmdef, or its own
        /// editor asmdef), or any file of an assembly whose name says Editor.
        /// </summary>
        public static bool IsEditor(Compilation compilation, SyntaxTree tree)
        {
            return PathOf(tree).Contains("/Editor/")
                || (compilation.AssemblyName ?? string.Empty).IndexOf("Editor", StringComparison.Ordinal) >= 0;
        }

        /// <summary>SS3D game code that ships in a player: not tests, not editor-only.</summary>
        public static bool IsRuntime(Compilation compilation, SyntaxTree tree)
        {
            string path = PathOf(tree);
            return path.Contains(SS3DRoot) && !IsEditor(compilation, tree);
        }

        /// <summary>SS3D code that isn't a test (runtime or editor).</summary>
        public static bool IsProduct(SyntaxTree tree) => PathOf(tree).Contains(SS3DRoot);
    }
}
