using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// The Code Entropy window's side pane: what it knows about the selected type or folder, with links into the
    /// code and to the types it lists.
    /// </summary>
    internal sealed class CodeEntropyDetails : ScrollView
    {
        internal const float MutedOpacity = 0.65f;
        internal const float ChipSize = 10f;

        private const float Padding = 10f;
        private const float FactorLabelWidth = 128f;
        private const float FactorValueWidth = 40f;
        private const float BarHeight = 8f;
        private const float NumberColumnWidth = 38f;
        private const float CognitiveFine = 15f;
        private const float CognitiveBad = 50f;
        private const int ShownMethods = 40;
        private const int ShownWorst = 15;
        private const int ShownHotMethods = 12;
        private const int ShownSmells = 6;
        private const float HotMethodBad = 8f;

        private readonly CodeEntropyTreemap _treemap;

        public CodeEntropyDetails(CodeEntropyTreemap treemap)
        {
            _treemap = treemap;
            style.flexGrow = 1;
            contentContainer.style.paddingLeft = Padding;
            contentContainer.style.paddingRight = Padding;
            contentContainer.style.paddingTop = 8;
            contentContainer.style.paddingBottom = 8;
        }

        /// <summary>A type or folder this pane links to was clicked.</summary>
        public event Action<CodeEntropyNode> Navigated;

        /// <summary>The refactor brief was asked for.</summary>
        public event Action<CodeEntropyNode> BriefRequested;

        /// <summary>The analyzed folder, the title of the tree's root.</summary>
        public string Folder { get; set; }

        internal static Color LineColor => IsDarkSkin ? new Color(0f, 0f, 0f, 0.35f) : new Color(0f, 0f, 0f, 0.15f);

        private static bool IsDarkSkin => EditorGUIUtility.isProSkin;
        private static Color TrackColor => IsDarkSkin ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.08f);
        private static Color LinkColor => IsDarkSkin ? new Color(0.51f, 0.71f, 1f) : new Color(0.02f, 0.33f, 0.84f);
        private static Color HoverColor => IsDarkSkin ? new Color(1f, 1f, 1f, 0.06f) : new Color(0f, 0f, 0f, 0.06f);

        public void Show(CodeEntropyNode node)
        {
            Clear();
            Add(CreateBriefButton(node));

            if (node.IsClass)
            {
                ShowClass(node);
            }
            else
            {
                ShowFolder(node);
            }
        }

        internal static VisualElement CreateSwatch(Color color)
        {
            VisualElement swatch = new();
            swatch.style.width = ChipSize;
            swatch.style.height = ChipSize;
            swatch.style.flexShrink = 0;
            swatch.style.backgroundColor = color;
            SetCornerRadius(swatch, 2f);

            return swatch;
        }

        internal static void OpenFile(string path, int line)
        {
            Object asset = AssetDatabase.LoadAssetAtPath<Object>(path);

            if (asset != null)
            {
                AssetDatabase.OpenAsset(asset, line);
            }
            else
            {
                InternalEditorUtility.OpenFileAtLineExternal(path, line);
            }
        }

        private VisualElement CreateBriefButton(CodeEntropyNode node)
        {
            string subject = node.IsClass ? "this type" : "the worst types here";

            Button button = new(() => BriefRequested?.Invoke(node))
            {
                text = "Copy refactor brief for Claude",
                tooltip = $"Write what Code Entropy knows about {subject} as a brief, and copy a prompt pointing at "
                          + "it. Paste it into a Claude Code session on this project.",
            };

            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            button.style.marginBottom = 8;
            button.style.height = 24;

            return button;
        }

        private void ShowFolder(CodeEntropyNode node)
        {
            Add(CreateTitle(string.IsNullOrEmpty(node.Path) ? Folder : node.Path));

            if (node.Parent != null)
            {
                Add(CreateAssemblyTag(node));
            }

            Add(CreateMuted($"{node.ClassCount:N0} types · {node.CodeLines:N0} lines of code"));
            Add(CreateScore(node.Score, "entropy, averaged by lines"));
            Add(CreateHeading("Highest entropy"));

            List<CodeEntropyNode> classes = node.WorstClasses();

            for (int i = 0; i < Math.Min(ShownWorst, classes.Count); i++)
            {
                CodeEntropyNode found = classes[i];
                string text = $"{found.Class.Entropy.Score,3:0}   {found.Name}   ({found.CodeLines:N0} lines)";
                VisualElement link = CreateLink(text, () => Navigated?.Invoke(found));
                link.style.borderLeftWidth = 3;
                link.style.borderLeftColor = CodeEntropyTreemap.ColorOf(found.Score / 100f);
                Add(link);
            }

            List<CodeEntropyNode> hottest = classes.FindAll(found => found.Class.HotPath.Weight > 0f);
            hottest.Sort((a, b) => b.Class.HotPath.Weight.CompareTo(a.Class.HotPath.Weight));

            if (hottest.Count == 0)
            {
                return;
            }

            Add(CreateHeading("Highest hot-path risk"));

            for (int i = 0; i < Math.Min(ShownWorst, hottest.Count); i++)
            {
                CodeEntropyNode found = hottest[i];
                HotPathReport hotPath = found.Class.HotPath;
                string text = $"{hotPath.Risk * 100f,3:0}   {found.Name}   ({string.Join(", ", hotPath.Entries)})";
                VisualElement link = CreateLink(text, () => Navigated?.Invoke(found));
                link.style.borderLeftWidth = 3;
                link.style.borderLeftColor = CodeEntropyTreemap.ColorOf(hotPath.Risk);
                Add(link);
            }
        }

        private void ShowClass(CodeEntropyNode node)
        {
            ClassMetrics metrics = node.Class;
            CodeType type = metrics.Type;
            Add(CreateTitle(CodeEntropyAnalyzer.DisplayNameOf(type)));
            Add(CreateAssemblyTag(node));

            string space = string.IsNullOrEmpty(type.Namespace) ? "global namespace" : type.Namespace;
            Add(CreateMuted($"{(type.IsStatic ? "static " : "")}{type.Kind} in {space}"));

            foreach (CodeTypePart part in type.Parts)
            {
                Add(CreateLink($"{part.File.Path}:{part.Line}", () => OpenFile(part.File.Path, part.Line)));
            }

            Add(CreateScore(metrics.Entropy.Score, "entropy"));

            foreach (EntropyFactor factor in metrics.Entropy.Factors)
            {
                Add(CreateFactorRow(factor));
            }

            Add(CreateHeading("Findings"));
            bool hasFinding = false;

            foreach (EntropyFactor factor in metrics.Entropy.Factors)
            {
                if (factor.Finding != null)
                {
                    Add(CreateParagraph("• " + factor.Finding));
                    hasFinding = true;
                }
            }

            if (!hasFinding)
            {
                Add(CreateMuted("Nothing stands out."));
            }

            AddHotPath(metrics);

            Add(CreateHeading("Numbers"));
            Add(CreateParagraph($"{metrics.CodeLines:N0} lines of code over {metrics.FileCount} "
                                + $"file{(metrics.FileCount == 1 ? "" : "s")}\n"
                                + $"{metrics.MemberCount} members, {metrics.PublicMemberCount} public; "
                                + $"{metrics.FieldCount} fields\n"
                                + $"Cognitive complexity {metrics.CognitiveTotal} in all, "
                                + $"cyclomatic {metrics.CyclomaticTotal}\n"
                                + $"Uses {metrics.Efferent} project types, used by {metrics.Afferent}"));

            AddResponsibilities(metrics);
            AddMethods(metrics);
            AddNames("Uses", metrics.Uses);
            AddNames("Used by", metrics.UsedBy);
        }

        private void AddHotPath(ClassMetrics metrics)
        {
            HotPathReport hotPath = metrics.HotPath;

            if (hotPath.Entries.Count == 0)
            {
                Add(CreateHeading("Hot path"));
                Add(CreateMuted("No per-frame members (Update, LateUpdate, FixedUpdate, OnGUI, an UpdateEvent "
                                + "listener, a tick handler…)."));

                return;
            }

            Add(CreateHeading($"Hot path · risk {hotPath.Risk * 100f:0} / 100"));
            Add(CreateMuted($"Per frame: {string.Join(", ", hotPath.Entries)}, reaching "
                            + $"{hotPath.HotMemberCount} members. Read from the code, not measured: a smell "
                            + "in a loop weighs double, one behind a condition half. Confirm with the "
                            + "Profiler."));

            if (hotPath.Methods.Count == 0)
            {
                Add(CreateMuted("Nothing costly found on those paths."));

                return;
            }

            Add(CreateParagraph(DescribeCounts(hotPath)));

            for (int i = 0; i < Math.Min(ShownHotMethods, hotPath.Methods.Count); i++)
            {
                HotMethod hot = hotPath.Methods[i];
                CodeMethod code = hot.Method.Method;
                string reach = hot.Method.Name == hot.Entry ? "per frame" : $"from {hot.Entry}";
                reach += hot.IsConditional ? ", sometimes" : "";
                VisualElement link = CreateLink($"{hot.Weight,5:0.#}   {hot.Method.Name}   ({reach})",
                    () => OpenFile(code.File.Path, code.Line));

                link.style.borderLeftWidth = 3;
                link.style.borderLeftColor = CodeEntropyTreemap.ColorOf(hot.Weight / HotMethodBad);
                link.style.marginTop = 3;
                Add(link);

                for (int j = 0; j < Math.Min(ShownSmells, hot.Smells.Count); j++)
                {
                    HotSmell smell = hot.Smells[j];
                    VisualElement smellLink = CreateLink(smell.Describe(), () => OpenFile(code.File.Path, smell.Line));
                    smellLink.style.marginLeft = 16;
                    smellLink.style.opacity = MutedOpacity;
                    Add(smellLink);
                }

                if (hot.Smells.Count > ShownSmells)
                {
                    Label more = CreateMuted($"and {hot.Smells.Count - ShownSmells} more");
                    more.style.marginLeft = 20;
                    Add(more);
                }
            }
        }

        private static string DescribeCounts(HotPathReport hotPath)
        {
            List<string> counts = new();

            foreach (HotSmellKind kind in (HotSmellKind[])Enum.GetValues(typeof(HotSmellKind)))
            {
                int count = hotPath.CountOf(kind);

                if (count > 0)
                {
                    string noun = HotPathAnalysis.NounOf(kind);
                    counts.Add($"{count} {noun}{(count == 1 ? "" : "s")}");
                }
            }

            return string.Join(", ", counts);
        }

        private VisualElement CreateAssemblyTag(CodeEntropyNode node)
        {
            CodeEntropyNode assembly = node;

            while (assembly.Parent?.Parent != null)
            {
                assembly = assembly.Parent;
            }

            VisualElement tag = new();
            tag.style.flexDirection = FlexDirection.Row;
            tag.style.alignItems = Align.Center;
            tag.style.marginTop = 2;
            tag.style.marginBottom = 2;
            tag.Add(CreateSwatch(_treemap.AssemblyColorOf(node)));

            Label name = new(assembly.Name);
            name.style.marginLeft = 4;
            tag.Add(name);

            return tag;
        }

        private void AddResponsibilities(ClassMetrics metrics)
        {
            string count = metrics.Responsibilities == 0 ? "no shared state" : metrics.Responsibilities.ToString();
            Add(CreateHeading($"Responsibilities ({count})"));
            Add(CreateMuted("Members that share fields or call each other; groups with nothing between "
                            + "them could live apart."));

            for (int i = 0; i < metrics.Groups.Count; i++)
            {
                Responsibility group = metrics.Groups[i];
                Foldout foldout = new()
                {
                    text = $"Group {i + 1}: {group.Members.Count} members, {group.CodeLines:N0} lines",
                    value = metrics.Groups.Count > 1 && i < 4,
                };

                foldout.Add(CreateParagraph(string.Join(", ", group.Members)));

                if (group.Fields.Count > 0)
                {
                    foldout.Add(CreateMuted("State: " + string.Join(", ", group.Fields)));
                }

                Add(foldout);
            }

            AddNames("Stateless helpers", metrics.StatelessMembers);
            AddNames("Plain properties", metrics.PlainProperties);
        }

        private void AddMethods(ClassMetrics metrics)
        {
            Add(CreateHeading($"Members ({metrics.Methods.Count} with bodies)"));
            Add(CreateMethodRow(new[] { "cog", "cyc", "nest", "lines", "params" }, "member", null, Color.clear));

            for (int i = 0; i < Math.Min(ShownMethods, metrics.Methods.Count); i++)
            {
                MethodMetrics method = metrics.Methods[i];
                CodeMethod code = method.Method;
                string[] numbers =
                {
                    method.Cognitive.ToString(), method.Cyclomatic.ToString(), method.MaxNesting.ToString(),
                    method.CodeLines.ToString(), code.ParameterCount.ToString(),
                };

                float level = Mathf.InverseLerp(CognitiveFine, CognitiveBad, method.Cognitive);
                Color marker = CodeEntropyTreemap.ColorOf(level);
                Add(CreateMethodRow(numbers, method.Name, () => OpenFile(code.File.Path, code.Line), marker));
            }

            if (metrics.Methods.Count > ShownMethods)
            {
                Add(CreateMuted($"and {metrics.Methods.Count - ShownMethods} simpler ones"));
            }
        }

        private static VisualElement CreateMethodRow(string[] numbers, string name, Action clicked, Color marker)
        {
            VisualElement row = new();
            row.style.flexDirection = FlexDirection.Row;
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = marker;
            row.style.paddingLeft = 4;

            foreach (string number in numbers)
            {
                Label cell = new(number);
                cell.style.width = NumberColumnWidth;
                cell.style.flexShrink = 0;
                cell.style.unityTextAlign = TextAnchor.MiddleRight;
                cell.style.paddingRight = 6;
                cell.style.opacity = clicked == null ? MutedOpacity : 1f;
                row.Add(cell);
            }

            Label label = new(name);
            label.style.flexGrow = 1;
            label.style.flexShrink = 1;
            label.style.minWidth = 0;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            row.Add(label);

            if (clicked == null)
            {
                label.style.opacity = MutedOpacity;

                return row;
            }

            label.style.color = LinkColor;
            row.RegisterCallback<PointerEnterEvent>(_ => row.style.backgroundColor = HoverColor);
            row.RegisterCallback<PointerLeaveEvent>(_ => row.style.backgroundColor = Color.clear);
            row.RegisterCallback<ClickEvent>(_ => clicked());

            return row;
        }

        private void AddNames(string title, List<string> names)
        {
            if (names.Count == 0)
            {
                return;
            }

            Foldout foldout = new() { text = $"{title} ({names.Count})", value = false };
            foldout.Add(CreateParagraph(string.Join(", ", names)));
            Add(foldout);
        }

        private static VisualElement CreateFactorRow(EntropyFactor factor)
        {
            VisualElement row = new()
            {
                tooltip = $"{factor.Label}: {factor.Value}. Fine up to {factor.Fine:0}, bad from {factor.Bad:0}. "
                          + $"Weight {factor.Weight:0.##}.",
            };

            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 1;
            row.style.marginBottom = 1;

            Label label = new(factor.Label);
            label.style.width = FactorLabelWidth;
            label.style.flexShrink = 0;
            row.Add(label);

            VisualElement track = new();
            track.style.flexGrow = 1;
            track.style.height = BarHeight;
            track.style.backgroundColor = TrackColor;
            SetCornerRadius(track, BarHeight * 0.5f);

            VisualElement fill = new();
            fill.style.width = Length.Percent(Mathf.Max(factor.Level, 0.02f) * 100f);
            fill.style.height = BarHeight;
            fill.style.backgroundColor = CodeEntropyTreemap.ColorOf(factor.Level);
            SetCornerRadius(fill, BarHeight * 0.5f);
            track.Add(fill);
            row.Add(track);

            Label value = new(factor.Value.ToString());
            value.style.width = FactorValueWidth;
            value.style.unityTextAlign = TextAnchor.MiddleRight;
            value.style.flexShrink = 0;
            row.Add(value);

            return row;
        }

        private static VisualElement CreateScore(float score, string caption)
        {
            VisualElement row = new();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexEnd;
            row.style.marginTop = 6;
            row.style.marginBottom = 6;

            Label value = new(score.ToString("0"));
            value.style.fontSize = 28;
            value.style.unityFontStyleAndWeight = FontStyle.Bold;
            value.style.color = CodeEntropyTreemap.ColorOf(score / 100f);
            row.Add(value);

            Label label = new($"/ 100 {caption}");
            label.style.opacity = MutedOpacity;
            label.style.marginBottom = 6;
            row.Add(label);

            return row;
        }

        private static Label CreateTitle(string text)
        {
            Label title = new(text);
            title.style.fontSize = 14;
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.whiteSpace = WhiteSpace.Normal;

            return title;
        }

        private static Label CreateHeading(string text)
        {
            Label heading = new(text);
            heading.style.unityFontStyleAndWeight = FontStyle.Bold;
            heading.style.marginTop = 10;
            heading.style.marginBottom = 2;
            heading.style.paddingTop = 6;
            heading.style.borderTopWidth = 1;
            heading.style.borderTopColor = LineColor;

            return heading;
        }

        private static Label CreateParagraph(string text)
        {
            Label paragraph = new(text);
            paragraph.style.whiteSpace = WhiteSpace.Normal;
            paragraph.style.marginBottom = 2;

            return paragraph;
        }

        private static Label CreateMuted(string text)
        {
            Label muted = CreateParagraph(text);
            muted.style.opacity = MutedOpacity;

            return muted;
        }

        private static VisualElement CreateLink(string text, Action clicked)
        {
            Label link = new(text);
            link.style.color = LinkColor;
            link.style.whiteSpace = WhiteSpace.NoWrap;
            link.style.overflow = Overflow.Hidden;
            link.style.textOverflow = TextOverflow.Ellipsis;
            link.style.paddingLeft = 4;
            link.style.paddingTop = 1;
            link.style.paddingBottom = 1;
            link.RegisterCallback<PointerEnterEvent>(_ => link.style.backgroundColor = HoverColor);
            link.RegisterCallback<PointerLeaveEvent>(_ => link.style.backgroundColor = Color.clear);
            link.RegisterCallback<ClickEvent>(_ => clicked());

            return link;
        }

        private static void SetCornerRadius(VisualElement element, float radius)
        {
            element.style.borderTopLeftRadius = radius;
            element.style.borderTopRightRadius = radius;
            element.style.borderBottomLeftRadius = radius;
            element.style.borderBottomRightRadius = radius;
        }
    }
}
