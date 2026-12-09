using System.Collections.Generic;
using System.Text;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// Finds the namespaces, types and members of lexed C# files by their brackets. Partial types merge across files
    /// by full name. Local functions and lambdas stay part of the member they sit in.
    /// </summary>
    internal sealed class CodeStructureParser
    {
        private static readonly HashSet<string> TypeKeywords = new() { "class", "struct", "interface", "enum" };
        private static readonly HashSet<string> Accessors = new() { "get", "set", "init", "add", "remove" };

        private readonly Dictionary<string, CodeType> _typesByFullName = new();
        private readonly List<CodeType> _types = new();
        private CodeFile _file;
        private List<CSharpToken> _tokens;
        private CodeTypePart[] _lineOwners;

        public IReadOnlyList<CodeType> Types => _types;

        public void Parse(string path, CSharpSource source)
        {
            _file = new CodeFile(path, source);
            _tokens = source.Tokens;
            _lineOwners = new CodeTypePart[source.LineCount + 2];
            string fileNamespace = string.Empty;
            ParseScope(0, _tokens.Count, ref fileNamespace, null);
            CountOwnedCode();
        }

        private CSharpToken Token(int index)
        {
            return index >= 0 && index < _tokens.Count ? _tokens[index] : default;
        }

        /// <summary>The index past a bracket group starting at <paramref name="index"/>, or past the token.</summary>
        private int Skip(int index)
        {
            int match = _file.Matches[index];

            return match > index ? match + 1 : index + 1;
        }

        /// <summary>The index of the semicolon ending what starts at <paramref name="index"/>, skipping groups.</summary>
        private int FindSemicolon(int index, int end)
        {
            while (index < end)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation(";"))
                {
                    return index;
                }

                if (token.IsPunctuation("}"))
                {
                    return index - 1;
                }

                index = token.Kind == CSharpTokenKind.Punctuation && IsOpener(token.Text) ? Skip(index) : index + 1;
            }

            return end - 1;
        }

        private static bool IsOpener(string text)
        {
            return text == "(" || text == "[" || text == "{";
        }

        private void ParseScope(int start, int end, ref string scopeNamespace, CodeType outer)
        {
            int index = start;

            while (index < end)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation(";") || token.IsPunctuation("}"))
                {
                    index++;

                    continue;
                }

                if (token.IsPunctuation("["))
                {
                    index = Skip(index);

                    continue;
                }

                int headerEnd = FindHeaderEnd(index, end);

                if (headerEnd >= end)
                {
                    return;
                }

                index = ParseDeclaration(index, headerEnd, end, ref scopeNamespace, outer);
            }
        }

        /// <summary>The first ';', '{', '=>' or '=' outside brackets: where a declaration's header stops.</summary>
        private int FindHeaderEnd(int index, int end)
        {
            while (index < end)
            {
                CSharpToken token = _tokens[index];

                if (token.Kind == CSharpTokenKind.Punctuation)
                {
                    switch (token.Text)
                    {
                        case ";":
                        case "{":
                        case "}":
                        case "=>":
                        case "=":
                            return index;
                        case "(":
                        case "[":
                            index = Skip(index);

                            continue;
                    }
                }

                index++;
            }

            return end;
        }

        /// <summary>Reads the declaration from <paramref name="start"/> to its header's end; returns where the next starts.</summary>
        private int ParseDeclaration(int start, int headerEnd, int end, ref string scopeNamespace, CodeType outer)
        {
            CSharpToken first = _tokens[start];
            CSharpToken terminator = _tokens[headerEnd];
            int bodyClose = terminator.IsPunctuation("{") ? _file.Matches[headerEnd] : -1;

            if (bodyClose < 0 && terminator.IsPunctuation("{"))
            {
                bodyClose = end - 1;
            }

            if (terminator.IsPunctuation("}") || headerEnd == start)
            {
                return bodyClose >= 0 ? bodyClose + 1 : headerEnd + 1;
            }

            if (first.IsKeyword("namespace"))
            {
                string name = ReadQualifiedName(start + 1, headerEnd);
                string full = string.IsNullOrEmpty(scopeNamespace) ? name : scopeNamespace + "." + name;

                if (bodyClose < 0)
                {
                    scopeNamespace = full;

                    return headerEnd + 1;
                }

                ParseScope(headerEnd + 1, bodyClose, ref full, null);

                return bodyClose + 1;
            }

            if (first.IsKeyword("using") || first.IsKeyword("extern") || HasWord(start, headerEnd, "delegate"))
            {
                return FindSemicolon(start, end) + 1;
            }

            int typeKeyword = FindTypeKeyword(start, headerEnd);

            if (typeKeyword >= 0)
            {
                return ParseType(start, typeKeyword, headerEnd, bodyClose, end, scopeNamespace, outer);
            }

            if (outer == null)
            {
                // Top-level statements and anything else outside a type: not measured.
                return bodyClose >= 0 ? bodyClose + 1 : FindSemicolon(start, end) + 1;
            }

            return ParseMember(start, headerEnd, bodyClose, end, outer);
        }

        private string ReadQualifiedName(int start, int end)
        {
            StringBuilder name = new();

            for (int index = start; index < end; index++)
            {
                name.Append(_tokens[index].Text);
            }

            return name.ToString();
        }

        private bool HasWord(int start, int end, string word)
        {
            for (int index = start; index < end; index = Skip(index))
            {
                if (_tokens[index].IsWord(word))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The type keyword declaring a type in this header, before any parameters or constraints; -1 if none.</summary>
        private int FindTypeKeyword(int start, int end)
        {
            for (int index = start; index < end; index = Skip(index))
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("(") || token.IsWord("where") || token.IsPunctuation("<"))
                {
                    return -1;
                }

                if (token.Kind == CSharpTokenKind.Keyword && TypeKeywords.Contains(token.Text))
                {
                    return index;
                }

                CSharpToken next = Token(index + 1);
                bool isRecord = token.IsWord("record") && token.Kind == CSharpTokenKind.Identifier;

                if (isRecord && (next.Kind == CSharpTokenKind.Identifier || next.IsKeyword("class")
                                                                         || next.IsKeyword("struct")))
                {
                    return index;
                }
            }

            return -1;
        }

        private int ParseType(int start, int keyword, int headerEnd, int bodyClose, int end, string scopeNamespace,
            CodeType outer)
        {
            int nameIndex = keyword + 1;

            if (_tokens[keyword].IsWord("record") && Token(nameIndex).Kind == CSharpTokenKind.Keyword)
            {
                nameIndex++;
            }

            CSharpToken nameToken = Token(nameIndex);

            if (nameToken.Kind != CSharpTokenKind.Identifier)
            {
                return bodyClose >= 0 ? bodyClose + 1 : FindSemicolon(start, end) + 1;
            }

            int arity = CountGenericArity(nameIndex + 1, headerEnd);
            string kind = _tokens[keyword].Text;
            string simpleName = arity > 0 ? $"{nameToken.Text}`{arity}" : nameToken.Text;
            string fullName = outer != null
                ? outer.FullName + "." + simpleName
                : string.IsNullOrEmpty(scopeNamespace) ? simpleName : scopeNamespace + "." + simpleName;

            if (!_typesByFullName.TryGetValue(fullName, out CodeType type))
            {
                type = new CodeType
                {
                    Name = nameToken.Text,
                    FullName = fullName,
                    Kind = kind,
                    Namespace = scopeNamespace,
                    DeclaringType = outer,
                };

                _typesByFullName.Add(fullName, type);
                _types.Add(type);
                outer?.NestedTypes.Add(type);
            }

            type.IsStatic |= HasWord(start, keyword, "static");
            CodeTypePart part = new(_file, nameToken.Line);
            type.Parts.Add(part);

            int lastIndex = bodyClose >= 0 ? bodyClose : FindSemicolon(start, end);
            Own(part, _tokens[start].Line, Token(lastIndex).Line);

            if (bodyClose < 0)
            {
                return lastIndex + 1;
            }

            if (kind != "enum")
            {
                string typeNamespace = scopeNamespace;
                ParseScope(headerEnd + 1, bodyClose, ref typeNamespace, type);
            }

            return bodyClose + 1;
        }

        private int CountGenericArity(int index, int end)
        {
            if (!Token(index).IsPunctuation("<"))
            {
                return 0;
            }

            int depth = 0;
            int arity = 1;

            for (; index < end; index++)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("<"))
                {
                    depth++;
                }
                else if (token.IsPunctuation(">") && --depth == 0)
                {
                    break;
                }
                else if (token.IsPunctuation(",") && depth == 1)
                {
                    arity++;
                }
            }

            return arity;
        }

        private int ParseMember(int start, int headerEnd, int bodyClose, int end, CodeType type)
        {
            CSharpToken terminator = _tokens[headerEnd];
            bool isStatic = HasWord(start, headerEnd, "static");
            bool isConst = HasWord(start, headerEnd, "const");
            bool isPublic = HasWord(start, headerEnd, "public");
            int parameters = FindParameterList(start, headerEnd);
            int indexer = FindIndexer(start, headerEnd);
            bool isOperator = HasWord(start, headerEnd, "operator");

            if (terminator.IsPunctuation("="))
            {
                AddField(type, LastIdentifier(start, headerEnd), isStatic, isConst, isPublic, false);

                return FindSemicolon(headerEnd, end) + 1;
            }

            if (terminator.IsPunctuation(";"))
            {
                if (parameters < 0 && indexer < 0 && !isOperator)
                {
                    AddDeclaredFields(type, start, headerEnd, isStatic, isConst, isPublic);
                }

                return headerEnd + 1;
            }

            CodeMethod method = new()
            {
                File = _file,
                Line = _tokens[start].Line,
                IsStatic = isStatic,
                IsPublic = isPublic,
            };

            if (parameters >= 0 || isOperator)
            {
                int list = parameters >= 0 ? parameters : FindOperatorParameters(start, headerEnd);
                method.Name = isOperator ? OperatorName(start, headerEnd) : _tokens[NameBefore(list)].Text;
                method.ParameterCount = list >= 0 ? CountParameters(list) : 0;
                method.Kind = isOperator ? CodeMethodKind.Operator
                    : Token(NameBefore(list) - 1).IsPunctuation("~") ? CodeMethodKind.Finalizer
                    : method.Name == type.Name && !HasReturnType(start, NameBefore(list)) ? CodeMethodKind.Constructor
                    : CodeMethodKind.Method;
            }
            else
            {
                method.Name = indexer >= 0 ? "this[]" : LastIdentifier(start, headerEnd);
                method.Kind = indexer >= 0 ? CodeMethodKind.Indexer : CodeMethodKind.Property;
                method.ParameterCount = indexer >= 0 ? CountParameters(indexer + 1) : 0;
            }

            if (terminator.IsPunctuation("=>"))
            {
                int semicolon = FindSemicolon(headerEnd + 1, end);
                AddMethod(type, method, headerEnd + 1, semicolon);

                return semicolon + 1;
            }

            if (method.Kind == CodeMethodKind.Property || method.Kind == CodeMethodKind.Indexer)
            {
                return ParseAccessors(type, method, headerEnd, bodyClose, end);
            }

            AddMethod(type, method, headerEnd + 1, bodyClose);

            return bodyClose + 1;
        }

        /// <summary>The last top-level '(' in a header that follows a member name: the parameter list; -1 if none.</summary>
        private int FindParameterList(int start, int end)
        {
            int found = -1;

            for (int index = start; index < end; index = Skip(index))
            {
                if (_tokens[index].IsPunctuation("(") && index > start)
                {
                    int name = NameBefore(index);

                    if (name >= start && _tokens[name].Kind == CSharpTokenKind.Identifier)
                    {
                        found = index;
                    }
                }
            }

            return found;
        }

        private int FindIndexer(int start, int end)
        {
            for (int index = start; index < end; index = Skip(index))
            {
                if (_tokens[index].IsKeyword("this") && Token(index + 1).IsPunctuation("["))
                {
                    return index;
                }
            }

            return -1;
        }

        private int FindOperatorParameters(int start, int end)
        {
            for (int index = start; index < end; index = Skip(index))
            {
                if (_tokens[index].IsPunctuation("("))
                {
                    return index;
                }
            }

            return -1;
        }

        private string OperatorName(int start, int end)
        {
            for (int index = start; index < end; index++)
            {
                if (_tokens[index].IsKeyword("operator"))
                {
                    return "operator " + Token(index + 1).Text;
                }
            }

            return "operator";
        }

        /// <summary>The token naming what the bracket at <paramref name="bracket"/> belongs to, past generic arguments.</summary>
        private int NameBefore(int bracket)
        {
            int index = bracket - 1;

            if (!Token(index).IsPunctuation(">"))
            {
                return index;
            }

            int depth = 0;

            for (; index >= 0; index--)
            {
                if (_tokens[index].IsPunctuation(">"))
                {
                    depth++;
                }
                else if (_tokens[index].IsPunctuation("<") && --depth == 0)
                {
                    return index - 1;
                }
            }

            return -1;
        }

        /// <summary>Whether a type comes before the name, telling a method named like its class from a constructor.</summary>
        private bool HasReturnType(int start, int name)
        {
            for (int index = start; index < name; index++)
            {
                CSharpToken token = _tokens[index];

                if (token.Kind == CSharpTokenKind.Identifier || token.IsKeyword("void"))
                {
                    return true;
                }

                if (token.Kind == CSharpTokenKind.Keyword && !IsModifier(token.Text))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsModifier(string word)
        {
            switch (word)
            {
                case "public":
                case "private":
                case "protected":
                case "internal":
                case "static":
                case "extern":
                case "unsafe":
                    return true;
                default:
                    return false;
            }
        }

        private int CountParameters(int open)
        {
            int close = _file.Matches[open];

            if (close <= open + 1)
            {
                return 0;
            }

            int count = 1;

            for (int index = open + 1; index < close; index = Skip(index))
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("<"))
                {
                    index = SkipAngles(index, close) - 1;
                }
                else if (token.IsPunctuation(","))
                {
                    count++;
                }
            }

            return count;
        }

        private int SkipAngles(int index, int end)
        {
            int depth = 0;

            for (; index < end; index++)
            {
                if (_tokens[index].IsPunctuation("<"))
                {
                    depth++;
                }
                else if (_tokens[index].IsPunctuation(">") && --depth == 0)
                {
                    return index + 1;
                }
            }

            return end;
        }

        private string LastIdentifier(int start, int end)
        {
            for (int index = end - 1; index >= start; index--)
            {
                if (_tokens[index].Kind == CSharpTokenKind.Identifier)
                {
                    return _tokens[index].Text;
                }
            }

            return "?";
        }

        /// <summary>Fields declared together, as in <c>int a, b;</c>: every top-level name before a ',' or the end.</summary>
        private void AddDeclaredFields(CodeType type, int start, int end, bool isStatic, bool isConst, bool isPublic)
        {
            for (int index = start; index < end; index = Skip(index))
            {
                CSharpToken token = _tokens[index];
                CSharpToken next = Token(index + 1);

                if (token.Kind == CSharpTokenKind.Identifier && (index + 1 == end || next.IsPunctuation(",")))
                {
                    AddField(type, token.Text, isStatic, isConst, isPublic, false);
                }
            }
        }

        private void AddField(CodeType type, string name, bool isStatic, bool isConst, bool isPublic, bool isProperty)
        {
            type.Fields.Add(new CodeField
            {
                Name = name,
                IsStatic = isStatic,
                IsConst = isConst,
                IsPublic = isPublic,
                IsProperty = isProperty,
            });
        }

        private void AddMethod(CodeType type, CodeMethod method, int bodyStart, int bodyEnd)
        {
            method.BodyStart = bodyStart;
            method.BodyEnd = bodyEnd;
            method.LastLine = Token(bodyEnd).Line;
            type.Methods.Add(method);
        }

        /// <summary>
        /// A property's accessor block. Each accessor with a body is a member of its own under the property's name;
        /// a property with none is stored state, like a field.
        /// </summary>
        private int ParseAccessors(CodeType type, CodeMethod property, int open, int close, int end)
        {
            bool hasBody = false;
            int index = open + 1;

            while (index < close)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("["))
                {
                    index = Skip(index);

                    continue;
                }

                if (token.Kind != CSharpTokenKind.Identifier || !Accessors.Contains(token.Text))
                {
                    index++;

                    continue;
                }

                CSharpToken next = Token(index + 1);

                if (next.IsPunctuation("{") || next.IsPunctuation("=>"))
                {
                    int bodyEnd = next.IsPunctuation("{") ? _file.Matches[index + 1] : FindSemicolon(index + 2, close);

                    if (bodyEnd < 0)
                    {
                        bodyEnd = close;
                    }

                    CodeMethod accessor = new()
                    {
                        Name = property.Name,
                        Kind = property.Kind,
                        File = _file,
                        Line = token.Line,
                        IsStatic = property.IsStatic,
                        IsPublic = property.IsPublic,
                        ParameterCount = property.ParameterCount,
                    };

                    AddMethod(type, accessor, index + 2, bodyEnd);
                    hasBody = true;
                    index = bodyEnd + 1;

                    continue;
                }

                index++;
            }

            if (!hasBody)
            {
                AddField(type, property.Name, property.IsStatic, false, property.IsPublic, true);
            }

            int after = close + 1;

            return Token(after).IsPunctuation("=") ? FindSemicolon(after, end) + 1 : after;
        }

        private void Own(CodeTypePart part, int firstLine, int lastLine)
        {
            for (int line = firstLine; line <= lastLine && line < _lineOwners.Length; line++)
            {
                _lineOwners[line] = part;
            }
        }

        /// <summary>Gives each type part the code lines and names on lines no nested type claimed.</summary>
        private void CountOwnedCode()
        {
            CSharpSource source = _file.Source;

            for (int line = 0; line < _lineOwners.Length; line++)
            {
                if (_lineOwners[line] != null && source.IsCodeLine(line))
                {
                    _lineOwners[line].CodeLines++;
                }
            }

            Dictionary<CodeTypePart, CodeType> typeOf = new();

            foreach (CodeType type in _types)
            {
                foreach (CodeTypePart part in type.Parts)
                {
                    if (part.File == _file)
                    {
                        typeOf[part] = type;
                    }
                }
            }

            foreach (CSharpToken token in _tokens)
            {
                if (token.Kind != CSharpTokenKind.Identifier || token.Line >= _lineOwners.Length)
                {
                    continue;
                }

                CodeTypePart owner = _lineOwners[token.Line];

                if (owner != null && typeOf.TryGetValue(owner, out CodeType type))
                {
                    type.ReferencedNames.Add(token.Text);
                }
            }
        }
    }
}
