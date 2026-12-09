using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    internal enum CSharpTokenKind
    {
        Identifier,
        Keyword,
        Punctuation,
        Number,
        String,
        Char,
    }

    internal readonly struct CSharpToken
    {
        public readonly CSharpTokenKind Kind;
        public readonly string Text;
        public readonly int Line;

        public CSharpToken(CSharpTokenKind kind, string text, int line)
        {
            Kind = kind;
            Text = text;
            Line = line;
        }

        public bool IsPunctuation(string text)
        {
            return Kind == CSharpTokenKind.Punctuation && Text == text;
        }

        public bool IsKeyword(string text)
        {
            return Kind == CSharpTokenKind.Keyword && Text == text;
        }

        public bool IsWord(string text)
        {
            return (Kind == CSharpTokenKind.Identifier || Kind == CSharpTokenKind.Keyword) && Text == text;
        }

        public override string ToString()
        {
            return $"{Kind} '{Text}' @{Line}";
        }
    }

    /// <summary>A lexed C# file: its tokens, and which lines hold code rather than blanks, comments or directives.</summary>
    internal sealed class CSharpSource
    {
        public readonly List<CSharpToken> Tokens;
        public readonly int LineCount;
        private readonly int[] _codeLinesBefore;

        public CSharpSource(List<CSharpToken> tokens, List<bool> codeLines)
        {
            Tokens = tokens;
            LineCount = codeLines.Count - 1;
            _codeLinesBefore = new int[codeLines.Count + 1];

            for (int line = 0; line < codeLines.Count; line++)
            {
                _codeLinesBefore[line + 1] = _codeLinesBefore[line] + (codeLines[line] ? 1 : 0);
            }
        }

        public int CodeLineCount => _codeLinesBefore[_codeLinesBefore.Length - 1];

        public bool IsCodeLine(int line)
        {
            return line >= 0 && line + 1 < _codeLinesBefore.Length && _codeLinesBefore[line + 1] > _codeLinesBefore[line];
        }

        /// <summary>Lines holding code from <paramref name="first"/> to <paramref name="last"/>, both included.</summary>
        public int CountCodeLines(int first, int last)
        {
            first = System.Math.Max(first, 0);
            last = System.Math.Min(last, _codeLinesBefore.Length - 2);

            return last < first ? 0 : _codeLinesBefore[last + 1] - _codeLinesBefore[first];
        }
    }

    /// <summary>
    /// A small C# tokenizer for the code entropy analyzer: enough to find declarations, branches and names, not to
    /// compile. Comments, directive lines and literal text are dropped; interpolation holes are lexed as code.
    /// </summary>
    internal sealed class CSharpLexer
    {
        public const string StringText = "\"\"";
        public const string InterpolatedText = "$\"\"";
        public const string CharText = "''";

        private static readonly HashSet<string> Keywords = new()
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
            "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit",
            "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int",
            "interface", "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out",
            "override", "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
            "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try",
            "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile",
            "while",
        };

        // Longest first. '<' and '>' always stand alone so nested generics never read as a shift.
        private static readonly string[] Operators =
        {
            "??=", "...", "&&", "||", "??", "?.", "=>", "==", "!=", "<=", ">=", "::", "++", "--", "+=", "-=", "*=",
            "/=", "%=", "&=", "|=", "^=", "->", "..",
        };

        private static readonly Dictionary<char, string> SingleCharacters = new();

        private readonly string _text;
        private readonly List<CSharpToken> _tokens;
        private readonly List<bool> _codeLines = new() { false, false };
        private int _index;
        private int _line = 1;
        private bool _isLineStart = true;

        static CSharpLexer()
        {
            foreach (char character in "{}()[];,.:?=<>+-*/%&|^!~@#$\\'\"`")
            {
                SingleCharacters[character] = character.ToString();
            }
        }

        private CSharpLexer(string text)
        {
            _text = text;
            _tokens = new List<CSharpToken>(text.Length / 5);
        }

        public static CSharpSource Lex(string text)
        {
            CSharpLexer lexer = new(text);
            lexer.LexCode(false);

            return new CSharpSource(lexer._tokens, lexer._codeLines);
        }

        private char Peek(int offset)
        {
            int index = _index + offset;

            return index < _text.Length ? _text[index] : '\0';
        }

        private void NewLine()
        {
            _line++;
            _isLineStart = true;

            while (_codeLines.Count <= _line)
            {
                _codeLines.Add(false);
            }
        }

        private void Emit(CSharpTokenKind kind, string text, int line)
        {
            _tokens.Add(new CSharpToken(kind, text, line));

            for (int codeLine = line; codeLine <= _line; codeLine++)
            {
                _codeLines[codeLine] = true;
            }
        }

        /// <summary>Lexes code until the end, or in an interpolation hole until its closing brace or format colon.</summary>
        private void LexCode(bool isHole)
        {
            int depth = 0;

            while (_index < _text.Length)
            {
                char character = _text[_index];

                if (character == '\n')
                {
                    _index++;
                    NewLine();

                    continue;
                }

                if (char.IsWhiteSpace(character))
                {
                    _index++;

                    continue;
                }

                if (character == '#' && _isLineStart && !isHole)
                {
                    SkipToLineEnd();

                    continue;
                }

                _isLineStart = false;

                if (isHole && depth == 0 && (character == '}' || (character == ':' && Peek(1) != ':')))
                {
                    if (character == ':')
                    {
                        SkipFormatSpecifier();
                    }

                    return;
                }

                if (character == '/' && Peek(1) == '/')
                {
                    SkipToLineEnd();

                    continue;
                }

                if (character == '/' && Peek(1) == '*')
                {
                    SkipBlockComment();

                    continue;
                }

                if (TryLexString())
                {
                    continue;
                }

                if (character == '\'')
                {
                    LexChar();

                    continue;
                }

                if (IsIdentifierStart(character) || (character == '@' && IsIdentifierStart(Peek(1))))
                {
                    LexIdentifier();

                    continue;
                }

                if (char.IsDigit(character) || (character == '.' && char.IsDigit(Peek(1))))
                {
                    LexNumber();

                    continue;
                }

                string punctuation = MatchPunctuation();

                if (punctuation == "(" || punctuation == "[" || punctuation == "{")
                {
                    depth++;
                }
                else if (punctuation == ")" || punctuation == "]" || punctuation == "}")
                {
                    depth--;
                }

                Emit(CSharpTokenKind.Punctuation, punctuation, _line);
                _index += punctuation.Length;
            }
        }

        private void SkipToLineEnd()
        {
            while (_index < _text.Length && _text[_index] != '\n')
            {
                _index++;
            }
        }

        private void SkipBlockComment()
        {
            _index += 2;

            while (_index < _text.Length && !(_text[_index] == '*' && Peek(1) == '/'))
            {
                if (_text[_index] == '\n')
                {
                    NewLine();
                    _isLineStart = false;
                }

                _index++;
            }

            _index += 2;
        }

        private void SkipFormatSpecifier()
        {
            while (_index < _text.Length && _text[_index] != '}' && _text[_index] != '\n')
            {
                _index++;
            }
        }

        private bool TryLexString()
        {
            int start = _index;
            int dollars = 0;
            bool isVerbatim = false;

            while (_index < _text.Length && (_text[_index] == '$' || _text[_index] == '@'))
            {
                if (_text[_index] == '$')
                {
                    dollars++;
                }
                else
                {
                    isVerbatim = true;
                }

                _index++;
            }

            if (_index >= _text.Length || _text[_index] != '"')
            {
                _index = start;

                return false;
            }

            int startLine = _line;

            if (!isVerbatim && Peek(1) == '"' && Peek(2) == '"')
            {
                SkipRawString();
            }
            else
            {
                LexStringBody(dollars > 0, isVerbatim);
            }

            Emit(CSharpTokenKind.String, dollars > 0 ? InterpolatedText : StringText, startLine);

            return true;
        }

        private void LexStringBody(bool isInterpolated, bool isVerbatim)
        {
            _index++;

            while (_index < _text.Length)
            {
                char character = _text[_index];

                if (character == '\n')
                {
                    if (!isVerbatim)
                    {
                        return;
                    }

                    _index++;
                    NewLine();
                    _isLineStart = false;

                    continue;
                }

                if (character == '\\' && !isVerbatim)
                {
                    _index += 2;

                    continue;
                }

                if (character == '"')
                {
                    if (isVerbatim && Peek(1) == '"')
                    {
                        _index += 2;

                        continue;
                    }

                    _index++;

                    return;
                }

                if (isInterpolated && (character == '{' || character == '}'))
                {
                    if (Peek(1) == character)
                    {
                        _index += 2;

                        continue;
                    }

                    _index++;

                    if (character == '{')
                    {
                        LexCode(true);

                        if (_index < _text.Length && _text[_index] == '}')
                        {
                            _index++;
                        }
                    }

                    continue;
                }

                _index++;
            }
        }

        private void SkipRawString()
        {
            int quotes = 0;

            while (_index < _text.Length && _text[_index] == '"')
            {
                quotes++;
                _index++;
            }

            while (_index < _text.Length)
            {
                if (_text[_index] == '\n')
                {
                    NewLine();
                    _isLineStart = false;
                    _index++;

                    continue;
                }

                int run = 0;

                while (_index + run < _text.Length && _text[_index + run] == '"')
                {
                    run++;
                }

                if (run >= quotes)
                {
                    _index += run;

                    return;
                }

                _index += System.Math.Max(run, 1);
            }
        }

        private void LexChar()
        {
            int startLine = _line;
            _index++;

            while (_index < _text.Length && _text[_index] != '\'' && _text[_index] != '\n')
            {
                _index += _text[_index] == '\\' ? 2 : 1;
            }

            _index++;
            Emit(CSharpTokenKind.Char, CharText, startLine);
        }

        private void LexIdentifier()
        {
            bool isVerbatim = _text[_index] == '@';

            if (isVerbatim)
            {
                _index++;
            }

            int start = _index;

            while (_index < _text.Length && IsIdentifierPart(_text[_index]))
            {
                _index++;
            }

            string word = _text.Substring(start, _index - start);
            bool isKeyword = !isVerbatim && Keywords.Contains(word);

            Emit(isKeyword ? CSharpTokenKind.Keyword : CSharpTokenKind.Identifier, word, _line);
        }

        private void LexNumber()
        {
            int start = _index;

            while (_index < _text.Length)
            {
                char character = _text[_index];
                bool isPoint = character == '.' && char.IsDigit(Peek(1));

                if (!IsIdentifierPart(character) && !isPoint)
                {
                    break;
                }

                _index++;
            }

            Emit(CSharpTokenKind.Number, _text.Substring(start, _index - start), _line);
        }

        private string MatchPunctuation()
        {
            foreach (string candidate in Operators)
            {
                if (string.CompareOrdinal(_text, _index, candidate, 0, candidate.Length) == 0)
                {
                    return candidate;
                }
            }

            char character = _text[_index];

            return SingleCharacters.TryGetValue(character, out string text) ? text : character.ToString();
        }

        private static bool IsIdentifierStart(char character)
        {
            return char.IsLetter(character) || character == '_';
        }

        private static bool IsIdentifierPart(char character)
        {
            return char.IsLetterOrDigit(character) || character == '_';
        }
    }
}
