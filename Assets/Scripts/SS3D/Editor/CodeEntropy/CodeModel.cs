using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    internal sealed class CodeFile
    {
        public readonly string Path;
        public readonly CSharpSource Source;
        public readonly int[] Matches;

        public CodeFile(string path, CSharpSource source)
        {
            Path = path;
            Source = source;
            Matches = MatchBrackets(source.Tokens);
        }

        public List<CSharpToken> Tokens => Source.Tokens;

        /// <summary>The index of the bracket closing (or opening) each one, -1 for every other token.</summary>
        private static int[] MatchBrackets(List<CSharpToken> tokens)
        {
            int[] matches = new int[tokens.Count];
            Stack<int> open = new();

            for (int i = 0; i < tokens.Count; i++)
            {
                matches[i] = -1;
                CSharpToken token = tokens[i];

                if (token.Kind != CSharpTokenKind.Punctuation)
                {
                    continue;
                }

                switch (token.Text)
                {
                    case "(":
                    case "[":
                    case "{":
                        open.Push(i);
                        break;
                    case ")":
                    case "]":
                    case "}":
                        string opener = token.Text == ")" ? "(" : token.Text == "]" ? "[" : "{";

                        // A stray closer (unbalanced #if branches) must not unwind the openers before it.
                        if (open.Count > 0 && tokens[open.Peek()].Text == opener)
                        {
                            int start = open.Pop();
                            matches[start] = i;
                            matches[i] = start;
                        }

                        break;
                }
            }

            return matches;
        }
    }

    internal sealed class CodeTypePart
    {
        public readonly CodeFile File;
        public readonly int Line;
        public int CodeLines;

        public CodeTypePart(CodeFile file, int line)
        {
            File = file;
            Line = line;
        }
    }

    internal sealed class CodeField
    {
        public string Name;
        public bool IsStatic;
        public bool IsConst;
        public bool IsPublic;
        public bool IsProperty;
    }

    internal enum CodeMethodKind
    {
        Method,
        Constructor,
        Finalizer,
        Operator,
        Property,
        Indexer,
    }

    internal sealed class CodeMethod
    {
        public string Name;
        public CodeMethodKind Kind;
        public CodeFile File;
        public int Line;
        public int LastLine;
        public bool IsStatic;
        public bool IsPublic;
        public int ParameterCount;

        /// <summary>The first token of the body, inside its braces or after its arrow.</summary>
        public int BodyStart;

        /// <summary>One past the body's last token: its closing brace or semicolon.</summary>
        public int BodyEnd;
    }

    internal sealed class CodeType
    {
        public string Name;
        public string FullName;
        public string Kind;
        public string Namespace;
        public CodeType DeclaringType;
        public bool IsStatic;
        public readonly List<CodeTypePart> Parts = new();
        public readonly List<CodeField> Fields = new();
        public readonly List<CodeMethod> Methods = new();
        public readonly List<CodeType> NestedTypes = new();

        /// <summary>Every name its own code mentions, nested types' code left out.</summary>
        public readonly HashSet<string> ReferencedNames = new();

        public int CodeLines
        {
            get
            {
                int lines = 0;

                foreach (CodeTypePart part in Parts)
                {
                    lines += part.CodeLines;
                }

                return lines;
            }
        }

        /// <summary>The part with the most code, where the type is said to live.</summary>
        public CodeTypePart MainPart
        {
            get
            {
                CodeTypePart main = Parts[0];

                foreach (CodeTypePart part in Parts)
                {
                    if (part.CodeLines > main.CodeLines)
                    {
                        main = part;
                    }
                }

                return main;
            }
        }

        public override string ToString()
        {
            return FullName;
        }
    }
}
