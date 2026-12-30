using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SS3D.Localization.Fluent
{
    internal static class FluentParser
    {
        internal static Dictionary<string, FluentMessage> ParseResource(string source, out Dictionary<string, FluentMessage> terms)
        {
            Dictionary<string, FluentMessage> messages = new();
            terms = new();
            string normalized = source.Replace("\r\n", "\n").Replace('\r', '\n');
            if (normalized.Length > 0 && normalized[0] == '\uFEFF')
            {
                normalized = normalized.Substring(1);
            }

            string[] lines = normalized.Split('\n');
            int index = 0;
            while (index < lines.Length)
            {
                string line = lines[index];
                if (IsBlank(line) || line.TrimStart().StartsWith("#", StringComparison.Ordinal))
                {
                    index++;
                    continue;
                }

                int indent = CountIndent(line);
                string trimmed = line.Substring(indent);
                int equals = FindHeaderEquals(trimmed);
                if (equals <= 0)
                {
                    throw new FormatException($"Expected a Fluent message at line {index + 1}: '{line}'.");
                }

                string id = trimmed.Substring(0, equals).Trim();
                string rest = trimmed.Substring(equals + 1).TrimStart();
                bool isTerm = id.StartsWith("-", StringComparison.Ordinal);
                if (isTerm)
                {
                    id = id.Substring(1);
                }

                if (!IsValidIdentifier(id))
                {
                    throw new FormatException($"Invalid Fluent identifier '{id}' at line {index + 1}.");
                }

                index++;
                List<string> continuation = new();
                while (index < lines.Length)
                {
                    string next = lines[index];
                    if (next.Length == 0)
                    {
                        break;
                    }

                    if (CountIndent(next) <= indent)
                    {
                        break;
                    }

                    continuation.Add(next);
                    index++;
                }

                FluentMessage message = BuildEntry(id, rest, continuation);
                if (isTerm)
                {
                    terms[id] = message;
                }
                else
                {
                    messages[id] = message;
                }
            }

            return messages;
        }

        private static FluentMessage BuildEntry(string id, string firstRest, List<string> continuation)
        {
            FluentMessage message = new(id);
            List<List<string>> blocks = new();
            List<string> blockFirst = new();
            string currentAttr = null;
            List<string> currentLines = null;
            string mainRest = firstRest;

            foreach (string rawLine in continuation)
            {
                string trimmed = rawLine.TrimStart();
                if (TryParseAttributeHeader(trimmed, out string attrName, out string attrRest))
                {
                    if (currentAttr != null)
                    {
                        message.Attributes[currentAttr] = BuildPattern(blockFirst.Count > 0 ? blockFirst[0] : string.Empty, currentLines);
                    }

                    currentAttr = attrName;
                    blockFirst.Clear();
                    blockFirst.Add(attrRest);
                    currentLines = new List<string>();
                    continue;
                }

                if (currentAttr != null)
                {
                    currentLines.Add(rawLine);
                }
                else
                {
                    blockFirst.Add(rawLine);
                }
            }

            if (currentAttr != null)
            {
                message.Attributes[currentAttr] = BuildPattern(blockFirst.Count > 0 ? blockFirst[0] : string.Empty, currentLines);
                blockFirst.RemoveAt(0);
            }

            if (!string.IsNullOrWhiteSpace(mainRest) || blockFirst.Count > 0)
            {
                message.Value = BuildPattern(mainRest, blockFirst);
            }

            return message;
        }

        private static bool TryParseAttributeHeader(string trimmed, out string name, out string rest)
        {
            name = null;
            rest = null;
            if (trimmed.Length == 0 || trimmed[0] != '.')
            {
                return false;
            }

            int i = 1;
            if (i >= trimmed.Length || !IsIdentifierStart(trimmed[i]))
            {
                return false;
            }

            while (i < trimmed.Length && IsIdentifierPart(trimmed[i]))
            {
                i++;
            }

            int nameEnd = i;
            while (i < trimmed.Length && (trimmed[i] == ' ' || trimmed[i] == '\t'))
            {
                i++;
            }

            if (i >= trimmed.Length || trimmed[i] != '=')
            {
                return false;
            }

            name = trimmed.Substring(1, nameEnd - 1);
            rest = trimmed.Substring(i + 1).TrimStart();
            return true;
        }

        private static List<PatternNode> BuildPattern(string firstLine, List<string> continuation)
        {
            StringBuilder builder = new();
            bool hasFirst = !string.IsNullOrWhiteSpace(firstLine);
            if (hasFirst)
            {
                builder.Append(firstLine.TrimEnd());
            }

            int minIndent = int.MaxValue;
            foreach (string line in continuation)
            {
                if (IsBlank(line))
                {
                    continue;
                }

                minIndent = Math.Min(minIndent, CountIndent(line));
            }

            if (minIndent == int.MaxValue)
            {
                minIndent = 0;
            }

            bool firstAppended = hasFirst;
            foreach (string line in continuation)
            {
                string content = IsBlank(line) ? string.Empty : line.Substring(Math.Min(minIndent, line.Length));
                if (firstAppended)
                {
                    builder.Append('\n');
                }

                builder.Append(content.TrimEnd());
                firstAppended = true;
            }

            string pattern = builder.ToString().TrimEnd();
            if (pattern.Length == 0)
            {
                return new List<PatternNode>();
            }

            return new PatternParser(pattern).Parse(stopAtNewline: false);
        }

        private static int FindHeaderEquals(string trimmed)
        {
            int i = 0;
            if (trimmed.Length == 0)
            {
                return -1;
            }

            if (trimmed[0] == '-')
            {
                i = 1;
            }

            if (i >= trimmed.Length || !IsIdentifierStart(trimmed[i]))
            {
                return -1;
            }

            i++;
            while (i < trimmed.Length && IsIdentifierPart(trimmed[i]))
            {
                i++;
            }

            while (i < trimmed.Length && (trimmed[i] == ' ' || trimmed[i] == '\t'))
            {
                i++;
            }

            return i < trimmed.Length && trimmed[i] == '=' ? i : -1;
        }

        private static bool IsValidIdentifier(string id)
        {
            if (string.IsNullOrEmpty(id) || !IsIdentifierStart(id[0]))
            {
                return false;
            }

            for (int i = 1; i < id.Length; i++)
            {
                if (!IsIdentifierPart(id[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

        private static int CountIndent(string line)
        {
            int count = 0;
            while (count < line.Length && (line[count] == ' ' || line[count] == '\t'))
            {
                count++;
            }

            return count;
        }

        private static bool IsIdentifierStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || (c >= '0' && c <= '9') || c == '_' || c == '-';

        private sealed class PatternParser
        {
            private readonly string _source;
            private int _position;

            public PatternParser(string source)
            {
                _source = source;
            }

            public List<PatternNode> Parse(bool stopAtNewline)
            {
                List<PatternNode> nodes = new();
                StringBuilder text = new();

                while (_position < _source.Length)
                {
                    char c = _source[_position];
                    if (c == '\n')
                    {
                        if (stopAtNewline && NextNonWhitespaceIsVariantOrClose())
                        {
                            break;
                        }

                        text.Append(c);
                        _position++;
                        continue;
                    }

                    if (c == '}' && stopAtNewline)
                    {
                        break;
                    }

                    if (c == '{')
                    {
                        FlushText(nodes, text);
                        _position++;
                        FluentExpression expression = ParsePlaceable();
                        nodes.Add(new ExpressionNode(expression));
                        continue;
                    }

                    if (c == '\\')
                    {
                        _position++;
                        if (_position >= _source.Length)
                        {
                            break;
                        }

                        char escaped = _source[_position++];
                        switch (escaped)
                        {
                            case '{':
                                text.Append('{');
                                break;
                            case '}':
                                text.Append('}');
                                break;
                            case '\\':
                                text.Append('\\');
                                break;
                            case '"':
                                text.Append('"');
                                break;
                            case 'u':
                                if (_position + 4 <= _source.Length
                                    && int.TryParse(_source.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                {
                                    text.Append((char)code);
                                    _position += 4;
                                }
                                else
                                {
                                    text.Append('u');
                                }

                                break;
                            default:
                                text.Append(escaped);
                                break;
                        }

                        continue;
                    }

                    text.Append(c);
                    _position++;
                }

                FlushText(nodes, text);
                return nodes;
            }

            private bool NextNonWhitespaceIsVariantOrClose()
            {
                int i = _position;
                while (i < _source.Length && (_source[i] == ' ' || _source[i] == '\t' || _source[i] == '\n' || _source[i] == '\r'))
                {
                    i++;
                }

                if (i >= _source.Length)
                {
                    return true;
                }

                char c = _source[i];
                return c == '[' || c == '*' || c == '}';
            }

            private void FlushText(List<PatternNode> nodes, StringBuilder text)
            {
                if (text.Length == 0)
                {
                    return;
                }

                nodes.Add(new TextNode(text.ToString()));
                text.Clear();
            }

            private FluentExpression ParsePlaceable()
            {
                SkipWhitespace();
                FluentExpression expression = ParseExpression();
                SkipWhitespace();
                if (_position >= _source.Length || _source[_position] != '}')
                {
                    throw new FormatException($"Unterminated Fluent placeable in '{_source}'.");
                }

                _position++;
                return expression;
            }

            private FluentExpression ParseExpression()
            {
                SkipWhitespace();
                FluentExpression expression = ParsePrimary();
                SkipWhitespace();
                if (_position + 1 < _source.Length && _source[_position] == '-' && _source[_position + 1] == '>')
                {
                    _position += 2;
                    return ParseSelect(expression);
                }

                return expression;
            }

            private FluentExpression ParsePrimary()
            {
                if (_position >= _source.Length)
                {
                    throw new FormatException("Unexpected end of Fluent expression.");
                }

                char c = _source[_position];
                if (c == '$')
                {
                    _position++;
                    return new VariableExpression(ReadIdentifier());
                }

                if (c == '"')
                {
                    return new StringLiteralExpression(ReadStringLiteral());
                }

                if (char.IsDigit(c) || (c == '-' && _position + 1 < _source.Length && char.IsDigit(_source[_position + 1])))
                {
                    return new NumberLiteralExpression(ReadNumber());
                }

                if (c == '-')
                {
                    _position++;
                    string id = ReadIdentifier();
                    string attribute = ReadOptionalAttribute();
                    return new TermReferenceExpression(id, attribute);
                }

                if (IsIdentifierStart(c))
                {
                    string id = ReadIdentifier();
                    if (_position < _source.Length && _source[_position] == '(')
                    {
                        return ParseFunctionCall(id);
                    }

                    string attribute = ReadOptionalAttribute();
                    return new MessageReferenceExpression(id, attribute);
                }

                throw new FormatException($"Unexpected character '{c}' in Fluent expression.");
            }

            private FluentExpression ParseFunctionCall(string id)
            {
                _position++;
                List<FunctionCallArgument> arguments = new();
                while (true)
                {
                    SkipWhitespace();
                    if (_position >= _source.Length)
                    {
                        throw new FormatException($"Unterminated function call '{id}'.");
                    }

                    if (_source[_position] == ')')
                    {
                        _position++;
                        break;
                    }

                    string argumentName = null;
                    if (IsIdentifierStart(_source[_position]))
                    {
                        int save = _position;
                        string candidate = ReadIdentifier();
                        SkipWhitespace();
                        if (_position < _source.Length && _source[_position] == ':')
                        {
                            _position++;
                            SkipWhitespace();
                            argumentName = candidate;
                        }
                        else
                        {
                            _position = save;
                        }
                    }

                    FluentExpression value = ParseExpression();
                    arguments.Add(new FunctionCallArgument(argumentName, value));
                    SkipWhitespace();
                    if (_position < _source.Length && _source[_position] == ',')
                    {
                        _position++;
                        continue;
                    }

                    if (_position < _source.Length && _source[_position] == ')')
                    {
                        _position++;
                        break;
                    }

                    throw new FormatException($"Malformed function call '{id}'.");
                }

                return new FunctionCallExpression(id, arguments);
            }

            private SelectExpression ParseSelect(FluentExpression selector)
            {
                List<SelectVariant> variants = new();
                while (true)
                {
                    SkipWhitespace();
                    if (_position >= _source.Length)
                    {
                        throw new FormatException("Unterminated Fluent select expression.");
                    }

                    if (_source[_position] == '}')
                    {
                        break;
                    }

                    bool isDefault = false;
                    if (_source[_position] == '*')
                    {
                        isDefault = true;
                        _position++;
                        SkipWhitespace();
                    }

                    if (_position >= _source.Length || _source[_position] != '[')
                    {
                        throw new FormatException($"Expected a Fluent variant key in '{_source}'.");
                    }

                    _position++;
                    int keyStart = _position;
                    while (_position < _source.Length && _source[_position] != ']')
                    {
                        _position++;
                    }

                    if (_position >= _source.Length)
                    {
                        throw new FormatException("Unterminated Fluent variant key.");
                    }

                    string key = _source.Substring(keyStart, _position - keyStart).Trim();
                    _position++;
                    SkipWhitespace();
                    List<PatternNode> pattern = Parse(stopAtNewline: true);
                    variants.Add(new SelectVariant(key, isDefault, pattern));
                }

                return new SelectExpression(selector, variants);
            }

            private string ReadIdentifier()
            {
                int start = _position;
                if (_position >= _source.Length || !IsIdentifierStart(_source[_position]))
                {
                    throw new FormatException($"Expected a Fluent identifier in '{_source}'.");
                }

                _position++;
                while (_position < _source.Length && IsIdentifierPart(_source[_position]))
                {
                    _position++;
                }

                return _source.Substring(start, _position - start);
            }

            private string ReadOptionalAttribute()
            {
                if (_position < _source.Length && _source[_position] == '.')
                {
                    _position++;
                    return ReadIdentifier();
                }

                return null;
            }

            private string ReadStringLiteral()
            {
                _position++;
                StringBuilder builder = new();
                while (_position < _source.Length)
                {
                    char c = _source[_position++];
                    if (c == '"')
                    {
                        return builder.ToString();
                    }

                    if (c == '\\' && _position < _source.Length)
                    {
                        char escaped = _source[_position++];
                        switch (escaped)
                        {
                            case '"':
                                builder.Append('"');
                                break;
                            case '\\':
                                builder.Append('\\');
                                break;
                            case 'u':
                                if (_position + 4 <= _source.Length
                                    && int.TryParse(_source.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                {
                                    builder.Append((char)code);
                                    _position += 4;
                                }

                                break;
                            default:
                                builder.Append(escaped);
                                break;
                        }

                        continue;
                    }

                    builder.Append(c);
                }

                throw new FormatException("Unterminated Fluent string literal.");
            }

            private double ReadNumber()
            {
                int start = _position;
                if (_source[_position] == '-')
                {
                    _position++;
                }

                while (_position < _source.Length && char.IsDigit(_source[_position]))
                {
                    _position++;
                }

                if (_position < _source.Length && _source[_position] == '.')
                {
                    _position++;
                    while (_position < _source.Length && char.IsDigit(_source[_position]))
                    {
                        _position++;
                    }
                }

                return double.Parse(_source.Substring(start, _position - start), CultureInfo.InvariantCulture);
            }

            private void SkipWhitespace()
            {
                while (_position < _source.Length
                       && (_source[_position] == ' ' || _source[_position] == '\t' || _source[_position] == '\n' || _source[_position] == '\r'))
                {
                    _position++;
                }
            }
        }
    }
}
