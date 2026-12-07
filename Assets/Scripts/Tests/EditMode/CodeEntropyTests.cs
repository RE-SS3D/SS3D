using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Editor.CodeEntropy;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The code entropy analyzer's pure parts (<see cref="CodeEntropyWindow"/>): lexing, finding types and members,
    /// complexity and cohesion of small known snippets, and the treemap layout.
    /// </summary>
    public class CodeEntropyTests
    {
        private static IReadOnlyList<CodeType> Parse(params string[] files)
        {
            CodeStructureParser parser = new();

            for (int i = 0; i < files.Length; i++)
            {
                parser.Parse($"File{i}.cs", CSharpLexer.Lex(files[i]));
            }

            return parser.Types;
        }

        private static ClassMetrics Measure(string code, string typeName)
        {
            List<ClassMetrics> classes = CodeMetrics.Measure(Parse(code));

            return classes.Single(metrics => metrics.Type.Name == typeName);
        }

        private static MethodMetrics MeasureMethod(string body)
        {
            ClassMetrics metrics = Measure("class C { " + body + " }", "C");

            return metrics.Methods.Single();
        }

        [Test]
        public void Lexer_DropsCommentsAndLiteralText_ButLexesInterpolationHoles()
        {
            const string code = "// if (a) { \n"
                                + "/* while { */ int x = 1;\n"
                                + "string s = \"{ if\";\n"
                                + "string v = @\"a \"\" { b\";\n"
                                + "string i = $\"{hole} {{ {other:F2}\";\n"
                                + "char c = '{';\n"
                                + "string r = \"\"\" { \" if \"\"\";\n";

            List<CSharpToken> tokens = CSharpLexer.Lex(code).Tokens;

            Assert.IsFalse(tokens.Any(token => token.Text == "if" || token.Text == "while"), "a keyword inside text");
            Assert.IsFalse(tokens.Any(token => token.Text == "{" || token.Text == "}"), "a brace inside text");
            Assert.IsTrue(tokens.Any(token => token.Text == "hole"), "the interpolation hole wasn't lexed");
            Assert.IsTrue(tokens.Any(token => token.Text == "other"), "the formatted hole wasn't lexed");
            Assert.IsFalse(tokens.Any(token => token.Text == "F2"), "the format specifier was lexed as code");
            Assert.AreEqual(6, tokens.Count(token => token.Text == ";"));
        }

        [Test]
        public void Lexer_CountsOnlyLinesHoldingCode()
        {
            const string code = "using System;\n"
                                + "\n"
                                + "// a comment\n"
                                + "#region Things\n"
                                + "class C\n"
                                + "{\n"
                                + "    /* a\n"
                                + "       block */\n"
                                + "    int _x; // trailing\n"
                                + "}\n"
                                + "#endregion\n";

            Assert.AreEqual(5, CSharpLexer.Lex(code).CodeLineCount);
        }

        [Test]
        public void Complexity_OfNestedLoopsWithAJump_MatchesSonarsExample()
        {
            MethodMetrics method = MeasureMethod(@"
                int SumOfPrimes(int max)
                {
                    int total = 0;
                    for (int i = 1; i <= max; ++i)
                    {
                        for (int j = 2; j < i; ++j)
                        {
                            if (i % j == 0)
                            {
                                goto OUT;
                            }
                        }
                        total += i;
                    OUT:;
                    }
                    return total;
                }");

            Assert.AreEqual(7, method.Cognitive);
            Assert.AreEqual(4, method.Cyclomatic);
            Assert.AreEqual(3, method.MaxNesting);
        }

        [Test]
        public void Complexity_OfASwitch_IsOneToReadButAPathPerCase()
        {
            MethodMetrics method = MeasureMethod(@"
                string GetWords(int number)
                {
                    switch (number)
                    {
                        case 1: return ""one"";
                        case 2: return ""a couple"";
                        case 3: return ""a few"";
                        default: return ""lots"";
                    }
                }");

            Assert.AreEqual(1, method.Cognitive);
            Assert.AreEqual(4, method.Cyclomatic);
        }

        [Test]
        public void Complexity_CountsEachRunOfLikeLogicalOperatorsOnce()
        {
            MethodMetrics method = MeasureMethod("void M(bool a, bool b, bool c, bool d) { if (a && b && c || d) { } }");

            Assert.AreEqual(3, method.Cognitive);
            Assert.AreEqual(5, method.Cyclomatic);
        }

        [Test]
        public void Complexity_OfAnElseIfChain_DoesNotNestDeeper()
        {
            MethodMetrics method = MeasureMethod(@"
                void M(int[] xs)
                {
                    foreach (int x in xs)
                    {
                        if (x == 1) { }
                        else if (x == 2) { }
                        else { }
                    }
                }");

            Assert.AreEqual(5, method.Cognitive);
            Assert.AreEqual(4, method.Cyclomatic);
        }

        [Test]
        public void Complexity_NestsInsideLambdas_AndTellsTernariesFromNullables()
        {
            MethodMetrics lambda = MeasureMethod("void M(List<bool> xs) { xs.ForEach(x => { if (x) { } }); }");
            MethodMetrics ternary = MeasureMethod("int M(bool c) { int? a = null; int b = c ? 1 : 2; return b; }");

            Assert.AreEqual(2, lambda.Cognitive);
            Assert.AreEqual(1, ternary.Cognitive);
            Assert.AreEqual(2, ternary.Cyclomatic);
        }

        [Test]
        public void Recursion_AddsToCognitiveComplexity()
        {
            MethodMetrics method = MeasureMethod("int Fact(int n) { return n <= 1 ? 1 : n * Fact(n - 1); }");

            Assert.AreEqual(2, method.Cognitive);
        }

        [Test]
        public void Responsibilities_SplitMembersSharingNothing()
        {
            ClassMetrics split = Measure(@"
                class Split
                {
                    private int _a;
                    private int _b;
                    private int _c;
                    public int C => _c;
                    public Split() { _a = 1; _b = 2; }
                    void A1() { _a++; }
                    void A2() { _a--; }
                    void B1() { _b++; }
                    void B2() { B1(); }
                    static int Add(int x, int y) => x + y;
                }", "Split");

            Assert.AreEqual(2, split.Responsibilities);
            CollectionAssert.AreEquivalent(new[] { "Add" }, split.StatelessMembers);
            CollectionAssert.AreEquivalent(new[] { "C" }, split.PlainProperties);
            CollectionAssert.AreEquivalent(new[] { "B1", "B2" }, split.Groups.Single(g => g.Fields.Contains("_b")).Members);
        }

        [Test]
        public void Responsibilities_OfACohesiveClass_IsOne()
        {
            ClassMetrics cohesive = Measure(@"
                class Cohesive
                {
                    private int _a;
                    private int _b;
                    int Sum { get { return _a + _b; } }
                    void A() { _a++; }
                    void B() { _b++; }
                }", "Cohesive");

            Assert.AreEqual(1, cohesive.Responsibilities);
        }

        [Test]
        public void Parser_MergesPartials_AndKeepsNestedTypesApart()
        {
            IReadOnlyList<CodeType> types = Parse(
                "namespace N { partial class P { void A() { } } }",
                "namespace N;\npartial class P\n{\n    void B() { }\n\n    class Inner\n    {\n        void C() { }\n    }\n}");

            CodeType partial = types.Single(type => type.FullName == "N.P");
            CodeType inner = types.Single(type => type.FullName == "N.P.Inner");

            Assert.AreEqual(2, types.Count);
            Assert.AreEqual(2, partial.Parts.Count);
            CollectionAssert.AreEquivalent(new[] { "A", "B" }, partial.Methods.Select(method => method.Name));
            CollectionAssert.AreEquivalent(new[] { "C" }, inner.Methods.Select(method => method.Name));
            Assert.AreEqual(4, inner.CodeLines);
            Assert.AreEqual(1 + 4, partial.CodeLines);
        }

        [Test]
        public void Parser_TellsConstructorsPropertiesAndFieldsApart()
        {
            CodeType type = Parse(@"
                class C<T> where T : class, new()
                {
                    private const int Limit = 3;
                    private int _a, _b;
                    private readonly Dictionary<string, List<T>> _map = new();
                    public int Auto { get; set; }
                    public int Computed => _a + _b;
                    public int Both { get { return _a; } set { _a = value; } }
                    public C(int a) : base() { _a = a; }
                    public static C<T> Create<TOther>(int a, string b = ""(x)"") where TOther : struct => new C<T>(a);
                    (int, int) Pair() => (_a, _b);
                    event System.Action Changed;
                    ~C() { }
                }").Single();

            CollectionAssert.AreEquivalent(new[] { "Limit", "_a", "_b", "_map", "Auto", "Changed" },
                type.Fields.Select(field => field.Name));

            Dictionary<string, CodeMethodKind> kinds = new();

            foreach (CodeMethod method in type.Methods)
            {
                kinds[method.Name] = method.Kind;
            }

            Assert.AreEqual(CodeMethodKind.Property, kinds["Computed"]);
            Assert.AreEqual(CodeMethodKind.Property, kinds["Both"]);
            Assert.AreEqual(1, type.Methods.Count(method => method.Kind == CodeMethodKind.Constructor));
            Assert.AreEqual(CodeMethodKind.Method, kinds["Create"]);
            Assert.AreEqual(CodeMethodKind.Method, kinds["Pair"]);
            Assert.AreEqual(2, type.Methods.Single(method => method.Name == "Create").ParameterCount);
            Assert.AreEqual(2, type.Methods.Count(method => method.Name == "Both"));
            Assert.AreEqual(1, type.Methods.Count(method => method.Kind == CodeMethodKind.Finalizer));
        }

        [Test]
        public void Coupling_CountsProjectTypesNamed_BothWays()
        {
            List<CodeType> types = Parse(
                "class A { B _b; C Make() => new C(); }",
                "class B { }",
                "class C { B _b; }").ToList();

            List<ClassMetrics> classes = CodeMetrics.Measure(types);
            ClassMetrics a = classes.Single(metrics => metrics.Type.Name == "A");
            ClassMetrics b = classes.Single(metrics => metrics.Type.Name == "B");

            CollectionAssert.AreEqual(new[] { "B", "C" }, a.Uses);
            CollectionAssert.AreEqual(new[] { "A", "C" }, b.UsedBy);
        }

        [Test]
        public void HotPath_FollowsDirectCalls_AndWeighsLoopsAndConditions()
        {
            HotPathReport hotPath = Measure(@"
                class Mover
                {
                    private List<int> _items;
                    private Style _style;

                    void Update()
                    {
                        Move();
                        if (_items.Count < 3) { }
                        Debug.Log($""moved {_items.Count}"");
                        _button.clicked += () => Rebuild();
                        if (_style == null) { Prepare(); }
                    }

                    void Move()
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            var body = GetComponent<Rigidbody>();
                            var offset = new Vector3(1, 2, 3);
                            foreach (int item in _items) { }
                        }

                        var near = _items.Where(x => x > 1).ToList();
                    }

                    void Prepare() { _style = new Style(); }

                    void Rebuild() { var list = new List<int>(); }
                }", "Mover").HotPath;

            CollectionAssert.AreEqual(new[] { "Update" }, hotPath.Entries);
            Assert.AreEqual(3, hotPath.HotMemberCount, "Rebuild only runs from a lambda");
            Assert.AreEqual(1, hotPath.CountOf(HotSmellKind.Lookup));
            Assert.AreEqual(1, hotPath.CountOf(HotSmellKind.Allocation), "Vector3 is a struct");
            Assert.AreEqual(2, hotPath.CountOf(HotSmellKind.Linq), "Count < 3 is a comparison");
            Assert.AreEqual(2, hotPath.CountOf(HotSmellKind.Lambda));
            Assert.AreEqual(1, hotPath.CountOf(HotSmellKind.Logging));
            Assert.AreEqual(0, hotPath.CountOf(HotSmellKind.Strings), "the log's own text is the log's cost");
            Assert.AreEqual(1, hotPath.CountOf(HotSmellKind.NestedLoops));
            Assert.IsTrue(hotPath.Methods.Single(method => method.Method.Name == "Prepare").IsConditional);

            // Move: lookup 1.5 doubled in its loop, two LINQ calls, a lambda, nested loops; Update: a log and a
            // lambda; Prepare: an allocation halved behind its condition.
            Assert.AreEqual(3f + 4f + 1f + 1f + 2f + 0.5f, hotPath.Weight, 1e-4f);
        }

        [Test]
        public void HotPath_TreatsWhatFollowsAGuardClauseAsConditional()
        {
            HotPathReport hotPath = Measure(@"
                class Lazy
                {
                    private GUIStyle _style;
                    void OnGUI() { Styles(); }
                    void Styles()
                    {
                        if (_style != null)
                        {
                            return;
                        }

                        _style = new GUIStyle();
                    }
                }", "Lazy").HotPath;

            HotSmell smell = hotPath.Methods.Single().Smells.Single();

            Assert.IsTrue(smell.IsConditional);
            Assert.AreEqual(0.5f, hotPath.Weight, 1e-4f);
        }

        [Test]
        public void HotPath_StartsFromListenersHandedToUpdateEventsAndTicks()
        {
            HotPathReport hotPath = Measure(@"
                class Listener
                {
                    void OnStart()
                    {
                        AddHandle(LateUpdateEvent.AddListener(Follow));
                        TimeManager.OnTick += Step;
                        TimeManager.OnPostTick += () => Skip();
                    }

                    void Follow() { var list = new List<int>(); }
                    void Step() { }
                    void Skip() { }
                    void HandleUpdate(ref EventContext context, in UpdateEvent updateEvent) { }
                }", "Listener").HotPath;

            CollectionAssert.AreEquivalent(new[] { "Follow", "Step", "HandleUpdate" }, hotPath.Entries);
            Assert.AreEqual(1, hotPath.CountOf(HotSmellKind.Allocation));
        }

        [Test]
        public void Analyzer_NamesAnAssemblyAsItsDefinitionDoes()
        {
            Assert.AreEqual("SS3D.Tests.AssetAudit", CodeEntropyAnalyzer.AssemblyNameOf(
                "Assets/Scripts/Tests/AssetAudit/SS3D.Tests.EditMode.asmdef", "{\n    \"name\": \"SS3D.Tests.AssetAudit\",\n}"));
            Assert.AreEqual("Broken", CodeEntropyAnalyzer.AssemblyNameOf("Assets/Broken.asmdef", "not json"));
        }

        [Test]
        public void Analyzer_TellsRuntimeFromEditorAutomationAndTestCode()
        {
            const string runtime = "{ \"name\": \"SS3D.Systems\", \"includePlatforms\": [] }";
            const string editor = "{ \"name\": \"SS3D.Editor\", \"includePlatforms\": [\n        \"Editor\"\n    ] }";
            const string tests = "{ \"name\": \"SS3D.Tests.PlayMode\", \"defineConstraints\": [ \"UNITY_INCLUDE_TESTS\" ] }";

            Assert.AreEqual(CodeKind.Runtime, CodeEntropyAnalyzer.AssemblyKindOf(runtime));
            Assert.AreEqual(CodeKind.Editor, CodeEntropyAnalyzer.AssemblyKindOf(editor));
            Assert.AreEqual(CodeKind.Tests, CodeEntropyAnalyzer.AssemblyKindOf(tests));

            Assert.AreEqual(CodeKind.Runtime, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Systems/Combat", CodeKind.Runtime));
            Assert.AreEqual(CodeKind.Runtime, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Systems/MapEditor", CodeKind.Runtime));
            Assert.AreEqual(CodeKind.Automation, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Systems/Testing", CodeKind.Runtime));
            Assert.AreEqual(CodeKind.Automation, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Editor/Automation/Lifecycle", CodeKind.Editor));
            Assert.AreEqual(CodeKind.Editor, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Systems/Cargo/Editor", CodeKind.Runtime));
            Assert.AreEqual(CodeKind.Editor, CodeEntropyAnalyzer.KindOf("Assets/Scripts/SS3D/Editor/CodeEntropy", CodeKind.Editor));
            Assert.AreEqual(CodeKind.Tests, CodeEntropyAnalyzer.KindOf("Assets/Scripts/Tests/Common", CodeKind.Tests));
        }

        [Test]
        public void Report_BuildsTheTreeOfTheKindsShown()
        {
            List<ClassMetrics> classes = CodeMetrics.Measure(Parse("class Game { }", "class Tool { }"));
            CodeEntropyReport report = new()
            {
                Classes = classes,
                Files = new Dictionary<string, CodeEntropyFile>
                {
                    ["File0.cs"] = new() { Assembly = "Game", Folder = "", Kind = CodeKind.Runtime },
                    ["File1.cs"] = new() { Assembly = "Game.Editor", Folder = "", Kind = CodeKind.Editor },
                },
            };

            Assert.AreEqual(2, report.BuildTree(CodeKind.All).ClassCount);
            CodeEntropyNode runtime = report.BuildTree(CodeKind.Runtime);
            Assert.AreEqual(1, runtime.ClassCount);
            Assert.AreEqual("Game", runtime.Children.Single().Name);
        }

        [Test]
        public void Brief_CarriesTheFindingsAndWhereToLook()
        {
            List<ClassMetrics> classes = CodeMetrics.Measure(Parse(@"
                namespace N
                {
                    class Tangled
                    {
                        int _a; int _b;
                        void A(bool x, bool y) { if (x) { if (y) { if (x && y) { if (x) { _a++; } } } } }
                        void B() { _b++; }
                    }
                }"));

            CodeEntropyNode root = CodeEntropyAnalyzer.BuildTree(classes, _ => ("Game.Core", "Logic"));
            CodeEntropyNode node = root.Children[0].Children[0].Children[0];
            string brief = CodeEntropyBrief.ComposeClass(node, new System.DateTime(2026, 10, 23));
            string survey = CodeEntropyBrief.ComposeFolder(root, new[] { node }, new System.DateTime(2026, 10, 23));

            StringAssert.Contains("# Lower the code entropy of Tangled", brief);
            StringAssert.Contains("assembly Game.Core", brief);
            StringAssert.Contains("`File0.cs:4`", brief);
            StringAssert.Contains("A nests 4 levels deep.", brief);
            StringAssert.Contains("2 groups of members share no state or calls", brief);
            StringAssert.Contains("| Tangled |", survey);
        }

        [Test]
        public void Treemap_TilesItsBoundsExactly([Values(0, 1, 2)] int seed)
        {
            System.Random random = new(seed);
            List<float> weights = seed == 0
                ? new List<float> { 6f, 6f, 4f, 3f, 2f, 2f, 1f }
                : Enumerable.Range(0, 60).Select(_ => (float)(random.NextDouble() * random.NextDouble() * 100.0 + 0.1))
                    .ToList();

            weights.Sort((x, y) => y.CompareTo(x));
            Rect bounds = new(10f, 20f, 600f, 400f);
            Rect[] rects = SquarifiedTreemap.Layout(weights, bounds);
            float total = weights.Sum();
            float area = bounds.width * bounds.height;

            for (int i = 0; i < rects.Length; i++)
            {
                Rect rect = rects[i];
                Assert.AreEqual(weights[i] / total * area, rect.width * rect.height, area * 1e-4f, $"tile {i} area");
                Assert.GreaterOrEqual(rect.xMin, bounds.xMin - 1e-3f);
                Assert.GreaterOrEqual(rect.yMin, bounds.yMin - 1e-3f);
                Assert.LessOrEqual(rect.xMax, bounds.xMax + 1e-3f);
                Assert.LessOrEqual(rect.yMax, bounds.yMax + 1e-3f);

                for (int j = i + 1; j < rects.Length; j++)
                {
                    float overlapWidth = Mathf.Min(rect.xMax, rects[j].xMax) - Mathf.Max(rect.xMin, rects[j].xMin);
                    float overlapHeight = Mathf.Min(rect.yMax, rects[j].yMax) - Mathf.Max(rect.yMin, rects[j].yMin);
                    bool overlaps = overlapWidth > 1e-2f && overlapHeight > 1e-2f;
                    Assert.IsFalse(overlaps, $"tiles {i} and {j} overlap");
                }
            }
        }
    }
}
