using System;
using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// One pass over a member's body tokens counting decisions, breaks in flow and nesting. It also maps which
    /// tokens sit behind a condition, inside a loop or inside a lambda, and the class's own members it calls.
    /// </summary>
    internal sealed class MethodBody
    {
        public int Cyclomatic = 1;
        public int Cognitive;
        public int MaxNesting;
        public int MaxLoopNesting;
        public readonly HashSet<string> OwnNames = new();

        /// <summary>Calls to the class's own members by name, outside lambdas: the name and its token.</summary>
        public readonly List<(string Name, int Index)> DirectCalls = new();

        private readonly CodeMethod _method;
        private readonly List<CSharpToken> _tokens;
        private readonly int[] _matches;
        private readonly int _start;
        private readonly int _end;
        private readonly int[] _nesting;
        private readonly int[] _loopNesting;
        private readonly int[] _conditional;
        private readonly int[] _lambdas;
        private readonly HashSet<int> _doWhiles = new();

        public MethodBody(CodeMethod method)
        {
            _method = method;
            _tokens = method.File.Tokens;
            _matches = method.File.Matches;
            _start = Math.Max(method.BodyStart, 0);
            _end = Math.Min(method.BodyEnd, _tokens.Count);
            _nesting = new int[Math.Max(_end - _start, 0) + 1];
            _loopNesting = new int[_nesting.Length];
            _conditional = new int[_nesting.Length];
            _lambdas = new int[_nesting.Length];
        }

        /// <summary>Whether the token runs only when some condition holds: if, else, switch, catch, ?:, ??.</summary>
        public bool IsConditional(int index)
        {
            return index >= _start && index < _end && _conditional[index - _start] > 0;
        }

        public bool IsInLoop(int index)
        {
            return index >= _start && index < _end && _loopNesting[index - _start] > 0;
        }

        /// <summary>Whether the token sits in a lambda or anonymous delegate, which may run later or never.</summary>
        public bool IsInLambda(int index)
        {
            return index >= _start && index < _end && _lambdas[index - _start] > 0;
        }

        /// <summary>An arrow that makes a delegate, not a switch expression's arm.</summary>
        public bool IsLambdaArrow(int arrow)
        {
            int depth = 0;

            for (int index = arrow - 1; index >= _start; index--)
            {
                CSharpToken token = _tokens[index];

                if (token.Kind != CSharpTokenKind.Punctuation)
                {
                    continue;
                }

                if (token.Text == ")" || token.Text == "]" || token.Text == "}")
                {
                    depth++;
                }
                else if (token.Text == "(" || token.Text == "[" || token.Text == "{")
                {
                    if (depth == 0)
                    {
                        return !(token.Text == "{" && Token(index - 1).IsKeyword("switch"));
                    }

                    depth--;
                }
            }

            return true;
        }

        private void Mark(int[] depths, int first, int last)
        {
            first = Math.Max(first, _start);
            last = Math.Min(last, _end - 1);

            for (int index = first; index <= last; index++)
            {
                depths[index - _start]++;
            }
        }

        /// <summary>Whether a statement leaves its block: return, throw, continue or break, braced or not.</summary>
        private bool Exits(int first, int last)
        {
            int depth = 0;

            for (int index = first; index <= last && index < _end; index++)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("{") || token.IsPunctuation("("))
                {
                    depth++;
                }
                else if (token.IsPunctuation("}") || token.IsPunctuation(")"))
                {
                    depth--;
                }
                else if (depth <= 1 && token.Kind == CSharpTokenKind.Keyword
                                    && (token.Text == "return" || token.Text == "throw"
                                                               || token.Text == "continue" || token.Text == "break"))
                {
                    bool isBraced = _tokens[first].IsPunctuation("{");

                    return isBraced ? depth == 1 : depth == 0;
                }
            }

            return false;
        }

        /// <summary>The closing brace of the block holding <paramref name="index"/>, or the body's end.</summary>
        private int EnclosingBlockEnd(int index)
        {
            int depth = 0;

            for (int before = index - 1; before >= _start; before--)
            {
                CSharpToken token = _tokens[before];

                if (token.IsPunctuation("}"))
                {
                    depth++;
                }
                else if (token.IsPunctuation("{") && depth-- == 0)
                {
                    return Match(before);
                }
            }

            return _end - 1;
        }

        /// <summary>The last token of the expression going on after <paramref name="index"/>.</summary>
        private int ExpressionEnd(int index)
        {
            for (index++; index < _end; index++)
            {
                CSharpToken token = _tokens[index];

                if (token.Kind != CSharpTokenKind.Punctuation)
                {
                    continue;
                }

                switch (token.Text)
                {
                    case "(":
                    case "[":
                    case "{":
                        index = Match(index);
                        break;
                    case ",":
                    case ";":
                    case ")":
                    case "]":
                    case "}":
                        return index - 1;
                }
            }

            return _end - 1;
        }

        private CSharpToken Token(int index)
        {
            return index >= _start && index < _end ? _tokens[index] : default;
        }

        private int Nesting(int index)
        {
            return index >= _start && index < _end ? _nesting[index - _start] : 0;
        }

        /// <summary>Everything from <paramref name="first"/> to <paramref name="last"/> sits one level deeper.</summary>
        private void Nest(int first, int last)
        {
            first = Math.Max(first, _start);
            last = Math.Min(last, _end - 1);

            for (int index = first; index <= last; index++)
            {
                int depth = ++_nesting[index - _start];
                MaxNesting = Math.Max(MaxNesting, depth);
            }
        }

        /// <summary>Like <see cref="Nest"/>, counting loops inside loops only.</summary>
        private void NestLoop(int first, int last)
        {
            first = Math.Max(first, _start);
            last = Math.Min(last, _end - 1);

            for (int index = first; index <= last; index++)
            {
                int depth = ++_loopNesting[index - _start];
                MaxLoopNesting = Math.Max(MaxLoopNesting, depth);
            }
        }

        private int Match(int index)
        {
            int match = index >= 0 && index < _matches.Length ? _matches[index] : -1;

            return match > index && match < _end ? match : _end - 1;
        }

        /// <summary>The index after the bracket group opening at <paramref name="index"/>, if one opens there.</summary>
        private int AfterGroup(int index)
        {
            return Token(index).IsPunctuation("(") ? Match(index) + 1 : index;
        }

        /// <summary>The last token of the statement starting at <paramref name="index"/>.</summary>
        private int StatementEnd(int index)
        {
            CSharpToken token = Token(index);

            if (index >= _end)
            {
                return _end - 1;
            }

            if (token.IsPunctuation("{"))
            {
                return Match(index);
            }

            if (token.Kind == CSharpTokenKind.Keyword)
            {
                switch (token.Text)
                {
                    case "if":
                    {
                        int last = StatementEnd(AfterGroup(index + 1));

                        return Token(last + 1).IsKeyword("else") ? StatementEnd(last + 2) : last;
                    }
                    case "for":
                    case "foreach":
                    case "while":
                    case "lock":
                    case "fixed":
                    case "using" when Token(index + 1).IsPunctuation("("):
                        return StatementEnd(AfterGroup(index + 1));
                    case "switch" when Token(index + 1).IsPunctuation("("):
                        return Match(AfterGroup(index + 1));
                    case "checked":
                    case "unchecked":
                    case "unsafe":
                        if (Token(index + 1).IsPunctuation("{"))
                        {
                            return Match(index + 1);
                        }

                        break;
                    case "do":
                    {
                        int last = StatementEnd(index + 1);

                        return Token(last + 1).IsKeyword("while") ? AfterGroup(last + 2) : last;
                    }
                    case "try":
                    {
                        int last = StatementEnd(index + 1);

                        while (Token(last + 1).IsKeyword("catch"))
                        {
                            int next = AfterGroup(last + 2);
                            next = Token(next).IsWord("when") ? AfterGroup(next + 1) : next;
                            last = StatementEnd(next);
                        }

                        return Token(last + 1).IsKeyword("finally") ? StatementEnd(last + 2) : last;
                    }
                }
            }

            for (; index < _end; index++)
            {
                CSharpToken current = _tokens[index];

                if (current.IsPunctuation(";"))
                {
                    return index;
                }

                if (current.Kind == CSharpTokenKind.Punctuation
                    && (current.Text == "(" || current.Text == "[" || current.Text == "{"))
                {
                    index = Match(index);
                }
            }

            return _end - 1;
        }

        public void Walk()
        {
            string lastLogical = null;

            for (int index = _start; index < _end; index++)
            {
                CSharpToken token = _tokens[index];

                switch (token.Kind)
                {
                    case CSharpTokenKind.Keyword:
                        WalkKeyword(index, token.Text);
                        break;
                    case CSharpTokenKind.Identifier:
                        WalkIdentifier(index, token.Text);
                        break;
                    case CSharpTokenKind.Punctuation:
                        lastLogical = WalkPunctuation(index, token.Text, lastLogical);
                        break;
                }
            }
        }

        private void Structure(int index)
        {
            Cognitive += 1 + Nesting(index);
        }

        private void WalkKeyword(int index, string word)
        {
            switch (word)
            {
                case "if":
                {
                    bool isElseIf = Token(index - 1).IsKeyword("else");
                    Cognitive += isElseIf ? 1 : 1 + Nesting(index);
                    Cyclomatic++;
                    int body = AfterGroup(index + 1);
                    int bodyEnd = StatementEnd(body);
                    Nest(body, bodyEnd);
                    Mark(_conditional, body, bodyEnd);

                    // A guard clause: what follows it runs only when the guard lets it through.
                    if (!Token(bodyEnd + 1).IsKeyword("else") && Exits(body, bodyEnd))
                    {
                        Mark(_conditional, bodyEnd + 1, EnclosingBlockEnd(index));
                    }

                    break;
                }
                case "else":
                    if (!Token(index + 1).IsKeyword("if"))
                    {
                        Cognitive++;
                        int elseEnd = StatementEnd(index + 1);
                        Nest(index + 1, elseEnd);
                        Mark(_conditional, index + 1, elseEnd);
                    }

                    break;
                case "switch":
                    Structure(index);

                    if (Token(index + 1).IsPunctuation("{"))
                    {
                        int close = Match(index + 1);
                        Cyclomatic += Math.Max(CountArms(index + 1, close) - 1, 0);
                        Nest(index + 1, close);
                        Mark(_conditional, index + 1, close);
                    }
                    else
                    {
                        int block = AfterGroup(index + 1);
                        Nest(block, Match(block));
                        Mark(_conditional, block, Match(block));
                    }

                    break;
                case "for":
                case "foreach":
                case "while":
                {
                    if (_doWhiles.Contains(index))
                    {
                        break;
                    }

                    Structure(index);
                    Cyclomatic++;
                    int body = AfterGroup(index + 1);
                    int bodyEnd = StatementEnd(body);
                    Nest(body, bodyEnd);
                    NestLoop(body, bodyEnd);

                    break;
                }
                case "do":
                {
                    Structure(index);
                    Cyclomatic++;
                    int last = StatementEnd(index + 1);
                    Nest(index + 1, last);
                    NestLoop(index + 1, last);
                    _doWhiles.Add(last + 1);

                    break;
                }
                case "catch":
                {
                    Structure(index);
                    Cyclomatic++;
                    int body = AfterGroup(index + 1);
                    body = Token(body).IsWord("when") ? AfterGroup(body + 1) : body;
                    int catchEnd = StatementEnd(body);
                    Nest(body, catchEnd);
                    Mark(_conditional, body, catchEnd);

                    break;
                }
                case "case":
                    Cyclomatic++;
                    break;
                case "goto":
                    Cognitive++;
                    break;
                case "delegate":
                {
                    int block = AfterGroup(index + 1);

                    if (Token(block).IsPunctuation("{"))
                    {
                        Mark(_lambdas, block, Match(block));
                    }

                    break;
                }
            }
        }

        private int CountArms(int open, int close)
        {
            int arms = 0;

            for (int index = open + 1; index < close; index++)
            {
                CSharpToken token = _tokens[index];

                if (token.IsPunctuation("=>"))
                {
                    arms++;
                }
                else if (token.Kind == CSharpTokenKind.Punctuation
                         && (token.Text == "(" || token.Text == "[" || token.Text == "{"))
                {
                    index = Match(index);
                }
            }

            return arms;
        }

        private void WalkIdentifier(int index, string name)
        {
            CSharpToken previous = Token(index - 1);
            bool isQualified = previous.IsPunctuation(".") || previous.IsPunctuation("?.")
                                                            || previous.IsPunctuation("::");
            bool isOwnMember = !isQualified || Token(index - 2).IsKeyword("this");

            if (isOwnMember)
            {
                OwnNames.Add(name);

                if (Token(index + 1).IsPunctuation("(") && !IsInLambda(index))
                {
                    DirectCalls.Add((name, index));
                }
            }

            if (name == "when")
            {
                Cyclomatic++;
            }
            else if (isOwnMember && name == _method.Name && Token(index + 1).IsPunctuation("("))
            {
                // Recursion.
                Cognitive++;
            }
        }

        private string WalkPunctuation(int index, string text, string lastLogical)
        {
            switch (text)
            {
                case "&&":
                case "||":
                    Cyclomatic++;

                    if (lastLogical != text)
                    {
                        Cognitive++;
                    }

                    return text;
                case "??":
                case "??=":
                    Cyclomatic++;
                    Mark(_conditional, index + 1, ExpressionEnd(index));

                    return lastLogical;
                case "?":
                    if (IsConditionalOperator(index))
                    {
                        Cyclomatic++;
                        Structure(index);
                        Mark(_conditional, index + 1, ExpressionEnd(index));
                    }

                    return null;
                case "=>":
                    if (Token(index + 1).IsPunctuation("{"))
                    {
                        Nest(index + 1, Match(index + 1));
                    }

                    if (IsLambdaArrow(index))
                    {
                        int last = Token(index + 1).IsPunctuation("{") ? Match(index + 1) : ExpressionEnd(index);
                        Mark(_lambdas, index + 1, last);
                    }

                    return null;
                case ";":
                case "{":
                case "}":
                case "(":
                case ")":
                case ",":
                case ":":
                    // A new expression: the next '&&' or '||' starts a new sequence.
                    return null;
                default:
                    return lastLogical;
            }
        }

        /// <summary>Tells the conditional operator's '?' from a nullable type's, by what follows.</summary>
        private bool IsConditionalOperator(int index)
        {
            CSharpToken next = Token(index + 1);

            if (next.Kind == CSharpTokenKind.Punctuation)
            {
                switch (next.Text)
                {
                    case ")":
                    case ",":
                    case ">":
                    case "]":
                    case "[":
                    case ";":
                    case "=":
                    case "{":
                    case "?":
                        return false;
                }
            }

            if (next.Kind == CSharpTokenKind.Identifier)
            {
                CSharpToken after = Token(index + 2);

                if (after.Kind == CSharpTokenKind.Punctuation)
                {
                    switch (after.Text)
                    {
                        case "=":
                        case ";":
                        case ",":
                        case ")":
                        case "{":
                        case "=>":
                            return false;
                    }
                }

                if (after.IsKeyword("in"))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
