using System;
using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    internal enum HotSmellKind
    {
        Allocation,
        Linq,
        Strings,
        Lambda,
        Lookup,
        Logging,
        NestedLoops,
    }

    /// <summary>Something costly done on a per-frame path, found by reading the code, not by measuring it.</summary>
    internal readonly struct HotSmell
    {
        public readonly HotSmellKind Kind;
        public readonly string What;
        public readonly int Line;
        public readonly float Weight;
        public readonly bool IsInLoop;
        public readonly bool IsConditional;

        public HotSmell(HotSmellKind kind, string what, int line, float weight, bool isInLoop, bool isConditional)
        {
            Kind = kind;
            What = what;
            Line = line;
            Weight = weight;
            IsInLoop = isInLoop;
            IsConditional = isConditional;
        }

        public string Describe()
        {
            string where = IsInLoop ? ", in a loop" : "";
            string when = IsConditional ? ", behind a condition" : "";

            return $"{What} (line {Line}{where}{when})";
        }
    }

    internal sealed class HotMethod
    {
        public MethodMetrics Method;

        /// <summary>The per-frame member this one is reached from.</summary>
        public string Entry;

        /// <summary>Reached only through calls behind a condition, so maybe not every frame.</summary>
        public bool IsConditional;

        public float Weight;
        public readonly List<HotSmell> Smells = new();
    }

    internal sealed class HotPathReport
    {
        /// <summary>The class's per-frame members, such as Update or OnUpdate.</summary>
        public readonly List<string> Entries = new();

        /// <summary>Members on a per-frame path with something costly in them, worst first.</summary>
        public readonly List<HotMethod> Methods = new();

        /// <summary>Members on a per-frame path, with smells or not.</summary>
        public int HotMemberCount;

        public float Weight;

        /// <summary>0 with nothing found, 1 at <see cref="HotPathAnalysis.BadWeight"/> or more.</summary>
        public float Risk;

        public int CountOf(HotSmellKind kind)
        {
            int count = 0;

            foreach (HotMethod method in Methods)
            {
                foreach (HotSmell smell in method.Smells)
                {
                    count += smell.Kind == kind ? 1 : 0;
                }
            }

            return count;
        }
    }

    /// <summary>
    /// A static guess at per-frame cost. Starts from the members Unity or the game call every frame or tick (by name,
    /// or handed to an update event or tick as a listener), follows the class's own direct calls from them (not
    /// calls inside lambdas, which may run later or never), and flags
    /// what tends to cost there: garbage (allocations, LINQ, strings, lambdas), lookups by search (GetComponent,
    /// Find, Camera.main), logging and loops inside loops. A smell inside a loop weighs double; one behind a
    /// condition, or in a member only reached behind one, weighs half. Calls into other classes aren't followed,
    /// and nothing here knows how often a path really runs: the Profiler does.
    /// </summary>
    internal static class HotPathAnalysis
    {
        public const float BadWeight = 20f;

        private const float LoopFactor = 2f;
        private const float ConditionalFactor = 0.5f;

        // Unity's per-frame messages, the names SS3D gives its PlayerLoop listeners (HandleUpdate for UpdateEvent and
        // so on) and FishNet tick handlers, and Tick methods. A listener named otherwise is found by its subscription.
        public static readonly HashSet<string> EntryPoints = new()
        {
            "Update", "LateUpdate", "FixedUpdate", "OnGUI", "OnRenderObject", "OnWillRenderObject", "OnAnimatorMove",
            "OnAnimatorIK", "OnTriggerStay", "OnCollisionStay", "OnTriggerStay2D", "OnCollisionStay2D",
            "HandleUpdate", "HandleLateUpdate", "HandleFixedUpdate", "HandleTick", "HandlePreTick", "HandlePostTick",
            "OnUpdate", "OnTick", "Tick",
        };

        // Events whose listeners run every frame or tick, as in TimeManager.OnTick += Step.
        private static readonly HashSet<string> TickEvents = new()
        {
            "OnTick", "OnPreTick", "OnPostTick", "OnUpdate", "OnLateUpdate", "OnFixedUpdate",
        };

        // Coimbra's PlayerLoop events end so, as in UpdateEvent.AddListener(Step).
        private const string UpdateEventSuffix = "UpdateEvent";

        private static readonly HashSet<string> KnownStructs = new()
        {
            "Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int", "Quaternion", "Color", "Color32", "Rect",
            "RectInt", "Bounds", "BoundsInt", "Ray", "Ray2D", "Plane", "Matrix4x4", "RaycastHit", "RaycastHit2D",
            "LayerMask", "ContactPoint", "ContactPoint2D", "Keyframe", "EmitParams", "MinMaxCurve", "MinMaxGradient",
            "LOD", "AnimatorStateInfo", "DisabledScope", "Scene", "Resolution", "RenderTargetIdentifier", "ShaderTagId",
            "ProfilerMarker", "Hash128", "SphericalHarmonicsL2", "float2", "float3", "float4", "float3x3",
            "float4x4", "int2", "int3", "int4", "uint2", "uint3", "uint4", "bool2", "bool3", "bool4", "double2",
            "double3", "quaternion", "half", "half2", "half3", "half4", "Random", "DateTime", "TimeSpan", "Guid",
            "KeyValuePair", "ValueTuple", "Span", "ReadOnlySpan", "NativeArray", "NativeList", "NativeHashMap",
            "NativeParallelHashMap", "NativeQueue", "NativeSlice", "JobHandle", "CancellationToken",
            "FixedString32Bytes", "FixedString64Bytes", "FixedString128Bytes", "NetworkObjectReference",
            "ClientRpcParams", "ServerRpcParams", "RpcParams", "GradientColorKey", "GradientAlphaKey",
        };

        private static readonly HashSet<string> LinqMethods = new()
        {
            "Where", "Select", "SelectMany", "Any", "All", "First", "FirstOrDefault", "Last", "LastOrDefault",
            "Single", "SingleOrDefault", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "GroupBy",
            "ToList", "ToArray", "ToDictionary", "ToHashSet", "Count", "Sum", "Average", "Aggregate", "Distinct",
            "Skip", "Take", "Concat", "Zip", "Except", "Intersect", "Union", "Cast", "OfType", "Max", "Min",
        };

        private static readonly HashSet<string> MathOwners = new() { "Mathf", "Math", "math" };

        private static readonly HashSet<string> Lookups = new()
        {
            "GetComponent", "GetComponents", "GetComponentInChildren", "GetComponentsInChildren",
            "GetComponentInParent", "GetComponentsInParent", "TryGetComponent", "FindObjectOfType",
            "FindObjectsOfType", "FindFirstObjectByType", "FindAnyObjectByType", "FindObjectsByType", "FindWithTag",
            "FindGameObjectWithTag", "FindGameObjectsWithTag", "SendMessage", "SendMessageUpwards",
            "BroadcastMessage",
        };

        private static readonly HashSet<string> FindOwners = new() { "GameObject", "transform", "Transform" };

        private static readonly HashSet<string> AllocatingCalls = new()
        {
            "RaycastAll", "SphereCastAll", "CapsuleCastAll", "BoxCastAll", "OverlapSphere", "OverlapBox",
            "OverlapCapsule", "OverlapCircleAll", "OverlapPointAll", "OverlapAreaAll", "Instantiate", "AddComponent",
        };

        private static readonly HashSet<string> StringMethods = new()
        {
            "ToString", "Split", "Substring", "Replace", "ToLower", "ToUpper", "ToLowerInvariant",
            "ToUpperInvariant", "Trim", "PadLeft", "PadRight",
        };

        private static readonly HashSet<string> StringBuilders = new() { "Format", "Concat", "Join" };

        public static float WeightOf(HotSmellKind kind)
        {
            switch (kind)
            {
                case HotSmellKind.Linq:
                    return 2f;
                case HotSmellKind.Lookup:
                    return 1.5f;
                default:
                    return 1f;
            }
        }

        public static string NounOf(HotSmellKind kind)
        {
            switch (kind)
            {
                case HotSmellKind.Allocation:
                    return "allocation";
                case HotSmellKind.Linq:
                    return "LINQ call";
                case HotSmellKind.Strings:
                    return "string built";
                case HotSmellKind.Lambda:
                    return "lambda";
                case HotSmellKind.Lookup:
                    return "lookup";
                case HotSmellKind.Logging:
                    return "log call";
                default:
                    return "nested loop";
            }
        }

        public static HotPathReport Analyze(ClassMetrics metrics, ICollection<string> projectStructs)
        {
            HotPathReport report = new();
            Dictionary<string, List<MethodMetrics>> byName = new();
            Dictionary<MethodMetrics, (string Entry, bool IsConditional)> reached = new();
            Dictionary<MethodMetrics, MethodBody> bodies = new();
            Queue<MethodMetrics> pending = new();
            HashSet<string> listeners = FindListeners(metrics);

            foreach (MethodMetrics method in metrics.Methods)
            {
                if (!byName.TryGetValue(method.Name, out List<MethodMetrics> sameName))
                {
                    sameName = new List<MethodMetrics>();
                    byName.Add(method.Name, sameName);
                }

                sameName.Add(method);
                bool isEntry = EntryPoints.Contains(method.Name) || listeners.Contains(method.Name);

                if (method.Method.Kind == CodeMethodKind.Method && isEntry)
                {
                    reached[method] = (method.Name, false);
                    pending.Enqueue(method);

                    if (!report.Entries.Contains(method.Name))
                    {
                        report.Entries.Add(method.Name);
                    }
                }
            }

            // A member is reached for sure if some chain of calls from an entry runs it unconditionally.
            while (pending.Count > 0)
            {
                MethodMetrics caller = pending.Dequeue();
                (string entry, bool isCallerConditional) = reached[caller];
                MethodBody body = BodyOf(caller, bodies);

                foreach ((string name, int index) in body.DirectCalls)
                {
                    if (name == caller.Name || !byName.TryGetValue(name, out List<MethodMetrics> callees))
                    {
                        continue;
                    }

                    bool isConditional = isCallerConditional || body.IsConditional(index);

                    foreach (MethodMetrics callee in callees)
                    {
                        bool isKnown = reached.TryGetValue(callee, out (string Entry, bool IsConditional) known);

                        if (!isKnown || (known.IsConditional && !isConditional))
                        {
                            reached[callee] = (entry, isConditional);
                            pending.Enqueue(callee);
                        }
                    }
                }
            }

            report.HotMemberCount = reached.Count;

            foreach (KeyValuePair<MethodMetrics, (string Entry, bool IsConditional)> hot in reached)
            {
                HotMethod method = new()
                {
                    Method = hot.Key,
                    Entry = hot.Value.Entry,
                    IsConditional = hot.Value.IsConditional,
                };

                new SmellFinder(hot.Key, BodyOf(hot.Key, bodies), projectStructs, method).Find();

                if (method.Smells.Count == 0)
                {
                    continue;
                }

                foreach (HotSmell smell in method.Smells)
                {
                    method.Weight += smell.Weight;
                }

                report.Methods.Add(method);
                report.Weight += method.Weight;
            }

            report.Methods.Sort((a, b) => b.Weight.CompareTo(a.Weight));
            report.Risk = Math.Clamp(report.Weight / BadWeight, 0f, 1f);

            return report;
        }

        /// <summary>
        /// The names the class's members hand to an update event or tick as listeners:
        /// <c>UpdateEvent.AddListener(Name)</c>, <c>TimeManager.OnTick += Name</c>.
        /// </summary>
        private static HashSet<string> FindListeners(ClassMetrics metrics)
        {
            HashSet<string> listeners = new();

            foreach (MethodMetrics method in metrics.Methods)
            {
                List<CSharpToken> tokens = method.Method.File.Tokens;
                int end = Math.Min(method.Method.BodyEnd, tokens.Count);

                for (int index = Math.Max(method.Method.BodyStart, 0); index < end; index++)
                {
                    string listener = ListenerAt(tokens, index);

                    if (listener != null)
                    {
                        listeners.Add(listener);
                    }
                }
            }

            return listeners;
        }

        private static string ListenerAt(List<CSharpToken> tokens, int index)
        {
            CSharpToken token = tokens[index];

            if (token.Kind != CSharpTokenKind.Identifier)
            {
                return null;
            }

            bool isAddListener = token.Text.EndsWith(UpdateEventSuffix, StringComparison.Ordinal)
                                 && At(tokens, index + 1).IsPunctuation(".")
                                 && At(tokens, index + 2).IsWord("AddListener")
                                 && At(tokens, index + 3).IsPunctuation("(")
                                 && At(tokens, index + 5).IsPunctuation(")");

            if (isAddListener)
            {
                return NameAt(tokens, index + 4);
            }

            bool isSubscription = TickEvents.Contains(token.Text) && At(tokens, index + 1).IsPunctuation("+=")
                                                                  && At(tokens, index + 3).IsPunctuation(";");

            return isSubscription ? NameAt(tokens, index + 2) : null;
        }

        private static CSharpToken At(List<CSharpToken> tokens, int index)
        {
            return index >= 0 && index < tokens.Count ? tokens[index] : default;
        }

        private static string NameAt(List<CSharpToken> tokens, int index)
        {
            CSharpToken token = At(tokens, index);

            return token.Kind == CSharpTokenKind.Identifier ? token.Text : null;
        }

        private static MethodBody BodyOf(MethodMetrics method,
            Dictionary<MethodMetrics, MethodBody> bodies)
        {
            if (!bodies.TryGetValue(method, out MethodBody body))
            {
                body = new MethodBody(method.Method);
                body.Walk();
                bodies.Add(method, body);
            }

            return body;
        }

        /// <summary>One pass over a member's body tokens collecting its smells.</summary>
        private sealed class SmellFinder
        {
            private readonly MethodMetrics _method;
            private readonly MethodBody _body;
            private readonly ICollection<string> _projectStructs;
            private readonly HotMethod _hot;
            private readonly List<CSharpToken> _tokens;
            private readonly int[] _matches;
            private readonly int _start;
            private readonly int _end;

            public SmellFinder(MethodMetrics method, MethodBody body, ICollection<string> projectStructs,
                HotMethod hot)
            {
                _method = method;
                _body = body;
                _projectStructs = projectStructs;
                _hot = hot;
                _tokens = method.Method.File.Tokens;
                _matches = method.Method.File.Matches;
                _start = Math.Max(method.Method.BodyStart, 0);
                _end = Math.Min(method.Method.BodyEnd, _tokens.Count);
            }

            private CSharpToken Token(int index)
            {
                return index >= _start && index < _end ? _tokens[index] : default;
            }

            private void Add(HotSmellKind kind, string what, int index)
            {
                bool isInLoop = _body.IsInLoop(index);
                bool isConditional = _body.IsConditional(index);
                float weight = WeightOf(kind) * (isInLoop ? LoopFactor : 1f);
                weight *= isConditional || _hot.IsConditional ? ConditionalFactor : 1f;
                _hot.Smells.Add(new HotSmell(kind, what, _tokens[index].Line, weight, isInLoop, isConditional));
            }

            public void Find()
            {
                // Inside a log call's arguments or a throw, building text is the log's or the error's cost.
                int quietUntil = -1;

                for (int index = _start; index < _end; index++)
                {
                    if (index <= quietUntil)
                    {
                        continue;
                    }

                    CSharpToken token = _tokens[index];

                    switch (token.Kind)
                    {
                        case CSharpTokenKind.Identifier:
                            quietUntil = Math.Max(quietUntil, CheckIdentifier(index, token));
                            break;
                        case CSharpTokenKind.Keyword:
                            if (token.Text == "throw")
                            {
                                quietUntil = StatementEnd(index);
                            }
                            else if (token.Text == "new")
                            {
                                string allocation = AllocationAt(index);

                                if (allocation != null)
                                {
                                    Add(HotSmellKind.Allocation, allocation, index);
                                }
                            }
                            else if (token.Text == "delegate")
                            {
                                Add(HotSmellKind.Lambda, "anonymous delegate", index);
                            }

                            break;
                        case CSharpTokenKind.String:
                            CheckString(index, token);
                            break;
                        case CSharpTokenKind.Punctuation:
                            if (token.Text == "=>" && _body.IsLambdaArrow(index))
                            {
                                Add(HotSmellKind.Lambda, "lambda", index);
                            }

                            break;
                    }
                }

                int loops = _method.MaxLoopNesting;

                if (loops >= 2)
                {
                    float weight = (loops - 1f) * (_hot.IsConditional ? ConditionalFactor : 1f);
                    _hot.Smells.Add(new HotSmell(HotSmellKind.NestedLoops, $"loops nest {loops} deep",
                        _method.Method.Line, weight, false, false));
                }
            }

            /// <summary>Records what the identifier at <paramref name="index"/> costs; returns where to stay quiet until.</summary>
            private int CheckIdentifier(int index, CSharpToken token)
            {
                string name = token.Text;
                bool isMember = Token(index - 1).IsPunctuation(".") || Token(index - 1).IsPunctuation("?.");
                string owner = isMember ? Token(index - 2).Text : null;
                CSharpToken next = Token(index + 1);
                bool isCall = next.IsPunctuation("(") || (next.IsPunctuation("<") && IsGenericCall(index + 1));

                if (isCall && ((owner == "Debug" && name.StartsWith("Log", StringComparison.Ordinal))
                               || (!isMember && name == "print")))
                {
                    Add(HotSmellKind.Logging, owner != null ? $"{owner}.{name}" : name, index);
                    int open = next.IsPunctuation("(") ? index + 1 : SkipAngles(index + 1);

                    return Token(open).IsPunctuation("(") ? Match(open) : index;
                }

                if (isMember && isCall && LinqMethods.Contains(name) && !MathOwners.Contains(owner))
                {
                    Add(HotSmellKind.Linq, $"LINQ {name}", index);
                }
                else if (isCall && Lookups.Contains(name))
                {
                    Add(HotSmellKind.Lookup, name, index);
                }
                else if (isCall && isMember && name == "Find" && FindOwners.Contains(owner))
                {
                    Add(HotSmellKind.Lookup, $"{owner}.Find", index);
                }
                else if (isMember && name == "main" && owner == "Camera")
                {
                    Add(HotSmellKind.Lookup, "Camera.main", index);
                }
                else if (isCall && (AllocatingCalls.Contains(name) || (owner == "Resources" && name == "Load")))
                {
                    Add(HotSmellKind.Allocation, name, index);
                }
                else if (isCall && isMember && StringMethods.Contains(name))
                {
                    Add(HotSmellKind.Strings, name, index);
                }
                else if (isCall && isMember && StringBuilders.Contains(name) && (owner == "string" || owner == "String"))
                {
                    Add(HotSmellKind.Strings, $"string.{name}", index);
                }

                return index;
            }

            private void CheckString(int index, CSharpToken token)
            {
                if (token.Text == CSharpLexer.InterpolatedText)
                {
                    Add(HotSmellKind.Strings, "interpolated string", index);
                }
                else if (Token(index - 1).IsPunctuation("+") || Token(index + 1).IsPunctuation("+"))
                {
                    Add(HotSmellKind.Strings, "string concatenation", index);
                }
            }

            /// <summary>What a <c>new</c> allocates on the heap, or null for a value type or one it can't tell.</summary>
            private string AllocationAt(int index)
            {
                CSharpToken next = Token(index + 1);

                if (next.IsPunctuation("["))
                {
                    return "new[]";
                }

                if (next.IsPunctuation("{"))
                {
                    return "anonymous object";
                }

                if (next.Kind == CSharpTokenKind.Keyword)
                {
                    if (Token(index + 2).IsPunctuation("["))
                    {
                        return $"new {next.Text}[]";
                    }

                    return next.Text == "string" || next.Text == "object" ? $"new {next.Text}" : null;
                }

                if (next.Kind != CSharpTokenKind.Identifier)
                {
                    return null;
                }

                int name = index + 1;

                while (Token(name + 1).IsPunctuation(".") && Token(name + 2).Kind == CSharpTokenKind.Identifier)
                {
                    name += 2;
                }

                string type = _tokens[name].Text;
                int after = Token(name + 1).IsPunctuation("<") ? SkipAngles(name + 1) : name + 1;

                if (Token(after).IsPunctuation("["))
                {
                    return $"new {type}[]";
                }

                return KnownStructs.Contains(type) || _projectStructs.Contains(type) ? null : $"new {type}";
            }

            /// <summary>Whether the '&lt;' at <paramref name="open"/> opens type arguments followed by a call, not a comparison.</summary>
            private bool IsGenericCall(int open)
            {
                int depth = 0;

                for (int index = open; index < _end; index++)
                {
                    CSharpToken token = _tokens[index];

                    if (token.IsPunctuation("<"))
                    {
                        depth++;
                    }
                    else if (token.IsPunctuation(">"))
                    {
                        if (--depth == 0)
                        {
                            return Token(index + 1).IsPunctuation("(");
                        }
                    }
                    else if (token.Kind == CSharpTokenKind.Punctuation && token.Text != "." && token.Text != ","
                             && token.Text != "[" && token.Text != "]" && token.Text != "?")
                    {
                        return false;
                    }
                    else if (token.Kind != CSharpTokenKind.Punctuation && token.Kind != CSharpTokenKind.Identifier
                             && token.Kind != CSharpTokenKind.Keyword)
                    {
                        return false;
                    }
                }

                return false;
            }

            private int Match(int index)
            {
                int match = index >= 0 && index < _matches.Length ? _matches[index] : -1;

                return match > index ? match : index;
            }

            private int SkipAngles(int index)
            {
                int depth = 0;

                for (; index < _end; index++)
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

                return _end;
            }

            private int StatementEnd(int index)
            {
                for (; index < _end; index++)
                {
                    CSharpToken token = _tokens[index];

                    if (token.IsPunctuation(";"))
                    {
                        return index;
                    }

                    if (token.Kind == CSharpTokenKind.Punctuation && (token.Text == "(" || token.Text == "["))
                    {
                        index = Match(index);
                    }
                }

                return _end;
            }
        }
    }
}
