using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// A disk-space-analyzer view of the code: every type a rectangle sized by its lines, nested by assembly and
    /// folder, coloured by how hard it is to work in (<see cref="EntropyScore"/>).
    /// </summary>
    public sealed class CodeEntropyWindow : EditorWindow
    {
        public const string MenuPath = "Tools/SS3D/Code Entropy";

        private const string WindowTitle = "Code Entropy";
        private const string WindowIconName = "cs Script Icon";
        private const string DefaultFolder = "Assets/Scripts/SS3D";
        private const string AssemblyPrefix = "SS3D.";
        private const float DetailsWidth = 340f;
        private const float HighScore = 50f;
        private const int ProgressStep = 40;
        private const int LegendSteps = 10;
        private const float LegendStepWidth = 9f;

        private enum ColorBy
        {
            Entropy,
            CognitiveComplexity,
            CyclomaticComplexity,
            Responsibilities,
            Coupling,
            Size,
            HotPathRisk,
        }

        [SerializeField] private string _folder = DefaultFolder;
        [SerializeField] private ColorBy _colorBy;
        [SerializeField] private CodeEntropySizeBy _sizeBy;
        [SerializeField] private CodeKind _shown = CodeKind.All;

        private static readonly CodeKind[] Kinds = { CodeKind.Runtime, CodeKind.Editor, CodeKind.Automation, CodeKind.Tests };

        private CodeEntropyReport _report;
        private CodeEntropyNode _tree;
        private CodeEntropyTreemap _treemap;
        private ToolbarButton _folderButton;
        private ToolbarMenu _kindMenu;
        private ToolbarMenu _assemblyMenu;
        private ToolbarBreadcrumbs _breadcrumbs;
        private CodeEntropyDetails _details;
        private Label _status;

        [MenuItem(MenuPath)]
        public static void Open()
        {
            CodeEntropyWindow window = GetWindow<CodeEntropyWindow>();
            window.titleContent = new GUIContent(WindowTitle, EditorGUIUtility.IconContent(WindowIconName).image);
            window.minSize = new Vector2(640f, 360f);
        }

        private void CreateGUI()
        {
            VisualElement root = rootVisualElement;

            Toolbar toolbar = new();
            toolbar.Add(new ToolbarButton(Analyze) { text = "Analyze", tooltip = "Read and measure the folder again." });

            _folderButton = new ToolbarButton(PickFolder) { tooltip = "The folder whose C# files are measured." };
            toolbar.Add(_folderButton);

            _kindMenu = new ToolbarMenu
            {
                tooltip = "Which code counts: runtime, editor, automation (Automation and Testing folders) or tests. "
                          + "Scores, totals and lists cover only what is shown.",
            };
            toolbar.Add(_kindMenu);
            UpdateKindMenu();

            ToolbarMenu colorMenu = new() { tooltip = "What the colour of each type shows." };
            toolbar.Add(colorMenu);

            foreach (ColorBy colorBy in (ColorBy[])Enum.GetValues(typeof(ColorBy)))
            {
                colorMenu.menu.AppendAction(ObjectNames.NicifyVariableName(colorBy.ToString()), _ =>
                {
                    _colorBy = colorBy;
                    ApplyColor(colorMenu);
                }, _ => _colorBy == colorBy ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }

            ToolbarMenu sizeMenu = new() { tooltip = "What the area of each type shows." };
            toolbar.Add(sizeMenu);

            foreach (CodeEntropySizeBy sizeBy in (CodeEntropySizeBy[])Enum.GetValues(typeof(CodeEntropySizeBy)))
            {
                sizeMenu.menu.AppendAction(ObjectNames.NicifyVariableName(sizeBy.ToString()), _ =>
                {
                    _sizeBy = sizeBy;
                    ApplySize(sizeMenu);
                }, _ => _sizeBy == sizeBy ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal);
            }

            _assemblyMenu = new ToolbarMenu { text = "All assemblies", tooltip = "Zoom to an assembly." };
            toolbar.Add(_assemblyMenu);

            VisualElement spacer = new();
            spacer.style.flexGrow = 1;
            toolbar.Add(spacer);

            ToolbarSearchField search = new() { tooltip = "Dim the types whose name doesn't contain this." };
            search.RegisterValueChangedCallback(changeEvent => _treemap.SetSearch(changeEvent.newValue));
            toolbar.Add(search);
            root.Add(toolbar);

            // A deep path gives way before the ramp does.
            _breadcrumbs = new ToolbarBreadcrumbs();
            _breadcrumbs.style.flexShrink = 1;
            _breadcrumbs.style.minWidth = 0;
            _breadcrumbs.style.overflow = Overflow.Hidden;
            Toolbar breadcrumbBar = new();
            breadcrumbBar.Add(_breadcrumbs);

            VisualElement breadcrumbSpacer = new();
            breadcrumbSpacer.style.flexGrow = 1;
            breadcrumbBar.Add(breadcrumbSpacer);
            breadcrumbBar.Add(CreateRamp());
            root.Add(breadcrumbBar);

            TwoPaneSplitView split = new(1, DetailsWidth, TwoPaneSplitViewOrientation.Horizontal);
            split.style.flexGrow = 1;
            root.Add(split);

            _treemap = new CodeEntropyTreemap();
            _treemap.Selected += ShowDetails;
            _treemap.Opened += node => OpenClass(node.Class);
            _treemap.RootChanged += HandleRootChanged;
            split.Add(_treemap);

            _details = new CodeEntropyDetails(_treemap);
            _details.Navigated += ShowDetails;
            _details.BriefRequested += CopyBrief;
            split.Add(_details);

            _status = new Label();
            _status.style.fontSize = 11;
            _status.style.opacity = CodeEntropyDetails.MutedOpacity;
            _status.style.paddingLeft = 6;
            _status.style.paddingRight = 6;
            _status.style.paddingTop = 2;
            _status.style.paddingBottom = 2;
            _status.style.borderTopWidth = 1;
            _status.style.borderTopColor = CodeEntropyDetails.LineColor;
            root.Add(_status);

            ApplyColor(colorMenu);
            ApplySize(sizeMenu);
            UpdateFolderButton();
            Analyze();
        }

        private void Analyze()
        {
            if (!Directory.Exists(_folder))
            {
                _status.text = $"{_folder} doesn't exist. Pick another folder.";

                return;
            }

            try
            {
                _report = CodeEntropyAnalyzer.Analyze(_folder, ShowProgress);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            RebuildKindMenu();
            ShowTree();
        }

        /// <summary>Builds the tree of the kinds shown, staying where the view was if that place is still in it.</summary>
        private void ShowTree()
        {
            string previousPath = _treemap.Root?.Path;
            _tree = _report.BuildTree(_shown);
            _tree.Sort(_sizeBy);
            RebuildAssemblyMenu();
            _treemap.Root = FindNode(_tree, previousPath) ?? _tree;
            UpdateStatus();
        }

        private void SetShown(CodeKind shown)
        {
            // Showing nothing would leave an empty view; keep the last kind instead.
            if ((shown & CodeKind.All) == 0)
            {
                return;
            }

            _shown = shown;
            UpdateKindMenu();

            if (_report != null)
            {
                ShowTree();
            }
        }

        private void RebuildKindMenu()
        {
            Dictionary<CodeKind, int> counts = new();

            foreach (ClassMetrics metrics in _report.Classes)
            {
                CodeKind kind = _report.KindOf(metrics);
                counts[kind] = counts.TryGetValue(kind, out int count) ? count + 1 : 1;
            }

            DropdownMenu menu = _kindMenu.menu;
            menu.MenuItems().Clear();
            menu.AppendAction("Everything", _ => SetShown(CodeKind.All), _ => StatusOf(_shown == CodeKind.All));
            menu.AppendAction("Runtime only", _ => SetShown(CodeKind.Runtime), _ => StatusOf(_shown == CodeKind.Runtime));
            menu.AppendSeparator();

            foreach (CodeKind kind in Kinds)
            {
                int types = counts.TryGetValue(kind, out int count) ? count : 0;
                menu.AppendAction($"{kind}   {types:N0} types", _ => SetShown(_shown ^ kind),
                    _ => types == 0 ? DropdownMenuAction.Status.Disabled : StatusOf((_shown & kind) != 0));
            }
        }

        private void UpdateKindMenu()
        {
            List<string> names = new();

            foreach (CodeKind kind in Kinds)
            {
                if ((_shown & kind) != 0)
                {
                    names.Add(kind.ToString());
                }
            }

            _kindMenu.text = _shown == CodeKind.All ? "Code: All" : $"Code: {string.Join(" + ", names)}";
        }

        private static DropdownMenuAction.Status StatusOf(bool isChecked)
        {
            return isChecked ? DropdownMenuAction.Status.Checked : DropdownMenuAction.Status.Normal;
        }

        private static void ShowProgress(int index, int count, string path)
        {
            if (index % ProgressStep == 0)
            {
                EditorUtility.DisplayProgressBar(WindowTitle, path, (float)index / count);
            }
        }

        private static CodeEntropyNode FindNode(CodeEntropyNode node, string path)
        {
            if (string.IsNullOrEmpty(path) || node.Path == path)
            {
                return string.IsNullOrEmpty(path) ? null : node;
            }

            foreach (CodeEntropyNode child in node.Children)
            {
                if (!child.IsClass && path.StartsWith(child.Path, StringComparison.Ordinal))
                {
                    CodeEntropyNode found = FindNode(child, path);

                    if (found != null)
                    {
                        return found;
                    }
                }
            }

            return null;
        }

        private void PickFolder()
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath)?.Replace('\\', '/');
            string picked = EditorUtility.OpenFolderPanel("Folder to analyze", _folder, string.Empty);

            if (string.IsNullOrEmpty(picked))
            {
                return;
            }

            picked = picked.Replace('\\', '/');

            if (projectRoot != null && picked.StartsWith(projectRoot + "/", StringComparison.OrdinalIgnoreCase))
            {
                picked = picked.Substring(projectRoot.Length + 1);
            }

            _folder = picked;
            UpdateFolderButton();
            _treemap.Root = null;
            Analyze();
        }

        private void UpdateFolderButton()
        {
            _folderButton.text = $"{_folder} ▾";
            _details.Folder = _folder;
        }

        private void ApplyColor(ToolbarMenu menu)
        {
            menu.text = $"Colour: {ObjectNames.NicifyVariableName(_colorBy.ToString())}";
            _treemap.SetLevel(LevelFunctionOf(_colorBy));
        }

        private void ApplySize(ToolbarMenu menu)
        {
            menu.text = $"Size: {ObjectNames.NicifyVariableName(_sizeBy.ToString())}";
            _tree?.Sort(_sizeBy);
            _treemap.SizeBy = _sizeBy;
        }

        private static Func<ClassMetrics, float> LevelFunctionOf(ColorBy colorBy)
        {
            switch (colorBy)
            {
                case ColorBy.CognitiveComplexity:
                    return metrics => metrics.Entropy.Get(EntropyFactorKind.Cognitive).Level;
                case ColorBy.CyclomaticComplexity:
                    return metrics => metrics.Entropy.Get(EntropyFactorKind.Cyclomatic).Level;
                case ColorBy.Responsibilities:
                    return metrics => metrics.Entropy.Get(EntropyFactorKind.Responsibilities).Level;
                case ColorBy.Coupling:
                    return metrics => metrics.Entropy.Get(EntropyFactorKind.Coupling).Level;
                case ColorBy.Size:
                    return metrics => metrics.Entropy.Get(EntropyFactorKind.Size).Level;
                case ColorBy.HotPathRisk:
                    return metrics => metrics.HotPath.Risk;
                default:
                    return metrics => metrics.Entropy.Score / 100f;
            }
        }

        private void HandleRootChanged(CodeEntropyNode node)
        {
            UpdateAssemblyMenu(node);
            _breadcrumbs.Clear();

            List<CodeEntropyNode> chain = new();

            for (CodeEntropyNode current = node; current != null; current = current.Parent)
            {
                chain.Insert(0, current);
            }

            foreach (CodeEntropyNode crumb in chain)
            {
                _breadcrumbs.PushItem(crumb.Name, () => _treemap.Root = crumb);
            }

            if (node != null)
            {
                ShowDetails(node);
            }
        }

        /// <summary>Totals over the kinds shown.</summary>
        private void UpdateStatus()
        {
            int types = 0;
            int highLines = 0;
            int classLines = 0;

            foreach (ClassMetrics metrics in _report.Classes)
            {
                if ((_report.KindOf(metrics) & _shown) == 0)
                {
                    continue;
                }

                types++;
                classLines += metrics.CodeLines;
                highLines += metrics.Entropy.Score >= HighScore ? metrics.CodeLines : 0;
            }

            int files = 0;
            int codeLines = 0;

            foreach (CodeEntropyFile file in _report.Files.Values)
            {
                if ((file.Kind & _shown) != 0)
                {
                    files++;
                    codeLines += file.CodeLines;
                }
            }

            float highShare = classLines > 0 ? (float)highLines / classLines : 0f;
            _status.text = $"{types:N0} types in {files:N0} files · {codeLines:N0} lines of code · {highShare:P0} of "
                           + $"it in types scoring {HighScore:0} or more · read in "
                           + $"{_report.Elapsed.TotalSeconds:0.00} s";
        }

        /// <summary>The colour ramp from fine to bad.</summary>
        private static VisualElement CreateRamp()
        {
            VisualElement ramp = new();
            ramp.style.flexDirection = FlexDirection.Row;
            ramp.style.alignItems = Align.Center;
            ramp.style.flexShrink = 0;

            Label fine = new("fine");
            fine.style.fontSize = 10;
            fine.style.opacity = CodeEntropyDetails.MutedOpacity;
            fine.style.marginLeft = 6;
            fine.style.marginRight = 3;
            ramp.Add(fine);

            for (int i = 0; i < LegendSteps; i++)
            {
                VisualElement step = new();
                step.style.width = LegendStepWidth;
                step.style.height = CodeEntropyDetails.ChipSize;
                step.style.backgroundColor = CodeEntropyTreemap.ColorOf(i / (LegendSteps - 1f));
                ramp.Add(step);
            }

            Label bad = new("bad");
            bad.style.fontSize = 10;
            bad.style.opacity = CodeEntropyDetails.MutedOpacity;
            bad.style.marginLeft = 3;
            bad.style.marginRight = 4;
            ramp.Add(bad);

            return ramp;
        }

        /// <summary>The assembly menu: the whole tree, then each assembly, largest first.</summary>
        private void RebuildAssemblyMenu()
        {
            DropdownMenu menu = _assemblyMenu.menu;
            menu.MenuItems().Clear();
            menu.AppendAction("All", _ => _treemap.Root = _tree, _ => StatusOf(_treemap.Root == _tree));
            menu.AppendSeparator();

            List<CodeEntropyNode> assemblies = new(_tree.Children);
            assemblies.Sort((a, b) => b.CodeLines.CompareTo(a.CodeLines));

            foreach (CodeEntropyNode assembly in assemblies)
            {
                menu.AppendAction($"{ShortNameOf(assembly)}   {assembly.CodeLines:N0} lines",
                    _ => _treemap.Root = assembly, _ => StatusOf(AssemblyOf(_treemap.Root) == assembly));
            }
        }

        private void UpdateAssemblyMenu(CodeEntropyNode root)
        {
            CodeEntropyNode assembly = AssemblyOf(root);
            _assemblyMenu.text = assembly == null ? "All assemblies" : ShortNameOf(assembly);
        }

        /// <summary>The assembly a node sits in; null for the tree's root or none.</summary>
        private static CodeEntropyNode AssemblyOf(CodeEntropyNode node)
        {
            if (node?.Parent == null)
            {
                return null;
            }

            while (node.Parent.Parent != null)
            {
                node = node.Parent;
            }

            return node;
        }

        private static string ShortNameOf(CodeEntropyNode assembly)
        {
            return assembly.Name.StartsWith(AssemblyPrefix, StringComparison.Ordinal)
                ? assembly.Name.Substring(AssemblyPrefix.Length)
                : assembly.Name;
        }

        private void ShowDetails(CodeEntropyNode node)
        {
            _treemap.Select(node);
            _details.Show(node);
        }

        /// <summary>
        /// Writes the brief under <c>Library/</c> and copies a prompt pointing at it, to paste into a Claude Code
        /// session on this project.
        /// </summary>
        private void CopyBrief(CodeEntropyNode node)
        {
            DateTime now = DateTime.Now;
            string brief = node.IsClass
                ? CodeEntropyBrief.ComposeClass(node, now)
                : CodeEntropyBrief.ComposeFolder(node, node.WorstClasses(), now);

            string path;

            try
            {
                path = CodeEntropyBrief.Write(Path.GetDirectoryName(Application.dataPath), brief, now);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogError($"{WindowTitle}: couldn't write the brief. {exception.Message}");

                return;
            }

            EditorGUIUtility.systemCopyBuffer = $"Read the code entropy brief at {path} and carry it out: confirm the "
                                                + "findings, then propose a refactoring plan before editing.";
            ShowNotification(new GUIContent("Copied. Paste it into a Claude session on this project."));
        }

        private static void OpenClass(ClassMetrics metrics)
        {
            CodeTypePart part = metrics.Type.MainPart;
            CodeEntropyDetails.OpenFile(part.File.Path, part.Line);
        }
    }
}
