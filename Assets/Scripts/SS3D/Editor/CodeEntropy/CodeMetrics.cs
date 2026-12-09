using System;
using System.Collections.Generic;

namespace SS3D.Editor.CodeEntropy
{
    internal sealed class MethodMetrics
    {
        public CodeMethod Method;
        public int Cyclomatic;
        public int Cognitive;
        public int MaxNesting;
        public int MaxLoopNesting;
        public int CodeLines;

        /// <summary>Names the body mentions on their own or through <c>this.</c>: the class's own members it may use.</summary>
        public HashSet<string> OwnNames;

        public string Name => Method.Name;
    }

    /// <summary>One group of members tied together by the state they share or by calling each other.</summary>
    internal sealed class Responsibility
    {
        public readonly List<string> Members = new();
        public readonly List<string> Fields = new();
        public int CodeLines;
        public bool HasMethod;
    }

    internal sealed class ClassMetrics
    {
        public CodeType Type;
        public int CodeLines;
        public int FieldCount;
        public int MemberCount;
        public int PublicMemberCount;
        public int CyclomaticTotal;
        public int CognitiveTotal;
        public MethodMetrics MostCyclomatic;
        public MethodMetrics MostCognitive;
        public MethodMetrics DeepestNesting;
        public MethodMetrics Longest;
        public MethodMetrics MostParameters;

        /// <summary>LCOM4: groups of members sharing no state or calls. 0 when the class keeps no state to share.</summary>
        public int Responsibilities;

        public readonly List<Responsibility> Groups = new();
        public readonly List<string> StatelessMembers = new();

        /// <summary>Properties that only expose state no method of the class uses.</summary>
        public readonly List<string> PlainProperties = new();

        public readonly List<MethodMetrics> Methods = new();
        public readonly List<string> Uses = new();
        public readonly List<string> UsedBy = new();
        public EntropyResult Entropy;

        /// <summary>A static guess at what its per-frame paths cost; not part of <see cref="Entropy"/>.</summary>
        public HotPathReport HotPath;

        public int CyclomaticMax => MostCyclomatic?.Cyclomatic ?? 0;
        public int CognitiveMax => MostCognitive?.Cognitive ?? 0;
        public int MaxNesting => DeepestNesting?.MaxNesting ?? 0;
        public int LongestMethod => Longest?.CodeLines ?? 0;
        public int MaxParameters => MostParameters?.Method.ParameterCount ?? 0;
        public int Efferent => Uses.Count;
        public int Afferent => UsedBy.Count;
        public int FileCount => Type.Parts.Count;
    }

    /// <summary>
    /// Complexity, cohesion and coupling measured from tokens. Cyclomatic counts decisions; cognitive follows
    /// SonarSource's rules (breaks in flow cost more the deeper they nest); responsibilities is LCOM4.
    /// </summary>
    internal static class CodeMetrics
    {
        public static List<ClassMetrics> Measure(IReadOnlyList<CodeType> types)
        {
            List<ClassMetrics> classes = new(types.Count);

            foreach (CodeType type in types)
            {
                classes.Add(MeasureClass(type));
            }

            MeasureCoupling(classes);

            HashSet<string> structs = new();

            foreach (CodeType type in types)
            {
                if (type.Kind == "struct")
                {
                    structs.Add(type.Name);
                }
            }

            foreach (ClassMetrics metrics in classes)
            {
                metrics.HotPath = HotPathAnalysis.Analyze(metrics, structs);
            }

            foreach (ClassMetrics metrics in classes)
            {
                metrics.Entropy = EntropyScore.Score(metrics);
            }

            return classes;
        }

        public static ClassMetrics MeasureClass(CodeType type)
        {
            ClassMetrics metrics = new()
            {
                Type = type,
                CodeLines = type.CodeLines,
                FieldCount = type.Fields.Count,
            };

            HashSet<string> memberNames = new();

            foreach (CodeField field in type.Fields)
            {
                memberNames.Add(field.Name);
                metrics.PublicMemberCount += field.IsPublic ? 1 : 0;
            }

            foreach (CodeMethod method in type.Methods)
            {
                MethodMetrics measured = MeasureMethod(method);
                metrics.Methods.Add(measured);
                metrics.CyclomaticTotal += measured.Cyclomatic;
                metrics.CognitiveTotal += measured.Cognitive;

                if (memberNames.Add(method.Name))
                {
                    metrics.PublicMemberCount += method.IsPublic ? 1 : 0;
                }

                metrics.MostCyclomatic = Most(metrics.MostCyclomatic, measured, m => m.Cyclomatic);
                metrics.MostCognitive = Most(metrics.MostCognitive, measured, m => m.Cognitive);
                metrics.DeepestNesting = Most(metrics.DeepestNesting, measured, m => m.MaxNesting);
                metrics.Longest = Most(metrics.Longest, measured, m => m.CodeLines);
                metrics.MostParameters = Most(metrics.MostParameters, measured, m => m.Method.ParameterCount);
            }

            metrics.MemberCount = memberNames.Count;
            metrics.Methods.Sort((a, b) => b.Cognitive != a.Cognitive ? b.Cognitive.CompareTo(a.Cognitive)
                : b.CodeLines.CompareTo(a.CodeLines));

            MeasureCohesion(metrics);

            return metrics;
        }

        private static MethodMetrics Most(MethodMetrics best, MethodMetrics candidate, Func<MethodMetrics, int> value)
        {
            return best == null || value(candidate) > value(best) ? candidate : best;
        }

        public static MethodMetrics MeasureMethod(CodeMethod method)
        {
            MethodBody body = new(method);
            body.Walk();

            return new MethodMetrics
            {
                Method = method,
                Cyclomatic = body.Cyclomatic,
                Cognitive = body.Cognitive,
                MaxNesting = body.MaxNesting,
                MaxLoopNesting = body.MaxLoopNesting,
                CodeLines = method.File.Source.CountCodeLines(method.Line, method.LastLine),
                OwnNames = body.OwnNames,
            };
        }

        /// <summary>
        /// LCOM4 over methods and property bodies, constructors left out since they touch everything. Two members
        /// join when they use the same field or one calls the other. Members using no state and joined to none are
        /// set apart as stateless helpers, and groups of properties alone as plain properties, rather than counted as
        /// responsibilities.
        /// </summary>
        private static void MeasureCohesion(ClassMetrics metrics)
        {
            HashSet<string> fields = new();

            foreach (CodeField field in metrics.Type.Fields)
            {
                if (!field.IsConst)
                {
                    fields.Add(field.Name);
                }
            }

            List<MethodMetrics> nodes = new();
            Dictionary<string, List<int>> nodesByName = new();

            foreach (MethodMetrics method in metrics.Methods)
            {
                CodeMethodKind kind = method.Method.Kind;

                if (kind == CodeMethodKind.Constructor || kind == CodeMethodKind.Finalizer
                                                       || kind == CodeMethodKind.Operator)
                {
                    continue;
                }

                if (!nodesByName.TryGetValue(method.Name, out List<int> sameName))
                {
                    sameName = new List<int>();
                    nodesByName.Add(method.Name, sameName);
                }

                sameName.Add(nodes.Count);
                nodes.Add(method);
            }

            int[] parents = new int[nodes.Count];
            bool[] isLinked = new bool[nodes.Count];
            Dictionary<string, int> firstUser = new();

            for (int i = 0; i < parents.Length; i++)
            {
                parents[i] = i;
            }

            // Overloads and a property's get and set are one member.
            foreach (List<int> sameName in nodesByName.Values)
            {
                for (int i = 1; i < sameName.Count; i++)
                {
                    Union(parents, sameName[0], sameName[i]);
                }
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                foreach (string name in nodes[i].OwnNames)
                {
                    if (fields.Contains(name))
                    {
                        isLinked[i] = true;

                        if (firstUser.TryGetValue(name, out int other))
                        {
                            Union(parents, i, other);
                        }
                        else
                        {
                            firstUser.Add(name, i);
                        }
                    }

                    if (name != nodes[i].Name && nodesByName.TryGetValue(name, out List<int> callees))
                    {
                        isLinked[i] = true;

                        foreach (int callee in callees)
                        {
                            isLinked[callee] = true;
                            Union(parents, i, callee);
                        }
                    }
                }
            }

            Dictionary<int, Responsibility> groups = new();
            HashSet<string> listed = new();

            for (int i = 0; i < nodes.Count; i++)
            {
                int root = Find(parents, i);
                bool isGroupLinked = false;

                foreach (int member in nodesByName[nodes[i].Name])
                {
                    isGroupLinked |= isLinked[member];
                }

                if (!isGroupLinked)
                {
                    if (listed.Add(nodes[i].Name))
                    {
                        metrics.StatelessMembers.Add(nodes[i].Name);
                    }

                    continue;
                }

                if (!groups.TryGetValue(root, out Responsibility group))
                {
                    group = new Responsibility();
                    groups.Add(root, group);
                }

                if (!group.Members.Contains(nodes[i].Name))
                {
                    group.Members.Add(nodes[i].Name);
                }

                group.CodeLines += nodes[i].CodeLines;
                group.HasMethod |= nodes[i].Method.Kind == CodeMethodKind.Method;

                foreach (string name in nodes[i].OwnNames)
                {
                    if (fields.Contains(name) && !group.Fields.Contains(name))
                    {
                        group.Fields.Add(name);
                    }
                }
            }

            // A property alone with its field (Value => _value) exposes state; it is no job of its own.
            foreach (Responsibility group in groups.Values)
            {
                if (group.HasMethod)
                {
                    metrics.Groups.Add(group);
                }
                else
                {
                    metrics.PlainProperties.AddRange(group.Members);
                }
            }

            metrics.Groups.Sort((a, b) => b.CodeLines.CompareTo(a.CodeLines));
            metrics.Responsibilities = metrics.Groups.Count;
        }

        private static int Find(int[] parents, int node)
        {
            while (parents[node] != node)
            {
                parents[node] = parents[parents[node]];
                node = parents[node];
            }

            return node;
        }

        private static void Union(int[] parents, int a, int b)
        {
            parents[Find(parents, a)] = Find(parents, b);
        }

        /// <summary>Project types each class names, and the classes naming it, matched by simple name.</summary>
        private static void MeasureCoupling(List<ClassMetrics> classes)
        {
            Dictionary<string, List<ClassMetrics>> byName = new();

            foreach (ClassMetrics metrics in classes)
            {
                if (!byName.TryGetValue(metrics.Type.Name, out List<ClassMetrics> named))
                {
                    named = new List<ClassMetrics>();
                    byName.Add(metrics.Type.Name, named);
                }

                named.Add(metrics);
            }

            foreach (ClassMetrics metrics in classes)
            {
                HashSet<string> own = new() { metrics.Type.Name };

                foreach (CodeType nested in metrics.Type.NestedTypes)
                {
                    own.Add(nested.Name);
                }

                foreach (string name in metrics.Type.ReferencedNames)
                {
                    if (own.Contains(name) || !byName.TryGetValue(name, out List<ClassMetrics> used))
                    {
                        continue;
                    }

                    metrics.Uses.Add(name);

                    foreach (ClassMetrics user in used)
                    {
                        user.UsedBy.Add(metrics.Type.Name);
                    }
                }

                metrics.Uses.Sort(StringComparer.Ordinal);
            }

            foreach (ClassMetrics metrics in classes)
            {
                metrics.UsedBy.Sort(StringComparer.Ordinal);
            }
        }
    }
}
