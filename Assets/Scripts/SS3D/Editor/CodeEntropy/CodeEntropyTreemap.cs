using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Editor.CodeEntropy
{
    /// <summary>
    /// Draws a <see cref="CodeEntropyNode"/> tree as nested squarified rectangles in one mesh. Each assembly has a hue
    /// of its own, framing it and tinting its folders; types are coloured by a level from 0 (fine) to 1 (bad), and
    /// each folder header carries a swatch of its types' level averaged by lines. Click a type to select it,
    /// double-click it to open it; click a folder's header to zoom in, right-click or Backspace to zoom out.
    /// </summary>
    internal sealed class CodeEntropyTreemap : VisualElement
    {
        private const float HeaderHeight = 16f;
        private const float AssemblyHeaderHeight = 20f;
        private const float AssemblyBorder = 3f;
        private const float AssemblyGap = 4f;
        private const float FramePadding = 2f;
        private const float MinTileSize = 2f;
        private const float MinHeaderWidth = 40f;
        private const float LabelMinWidth = 34f;
        private const float LabelMinHeight = 13f;
        private const float DetailMinHeight = 28f;
        private const float SwatchSize = 8f;
        private const float HoverWidth = 2f;
        private const float SelectedWidth = 3f;
        private const float DimmedAlpha = 0.18f;
        private const float AssemblyFrameTint = 0.16f;
        private const float FolderFrameTint = 0.1f;
        private const float FolderHeaderTint = 0.3f;
        private const float FolderLineTint = 0.4f;
        private const float HoverOffset = 14f;
        private const float HoverMaxWidth = 260f;
        private const int LabelFontSize = 10;
        private const int AssemblyFontSize = 11;
        private const int MaxQuadsPerMesh = 16000;

        // Fine to bad, evenly spaced: emerald, lime, yellow, orange, red.
        private static readonly Color[] Ramp =
        {
            new(0.16f, 0.6f, 0.42f),
            new(0.54f, 0.74f, 0.28f),
            new(0.96f, 0.8f, 0.24f),
            new(0.95f, 0.5f, 0.18f),
            new(0.86f, 0.2f, 0.22f),
        };

        // Assembly hues, kept clear of the ramp's greens, yellows and reds: blue, violet, cyan, magenta, indigo.
        private static readonly float[] AssemblyHues = { 0.58f, 0.76f, 0.5f, 0.88f, 0.66f };

        private readonly struct Tile
        {
            public readonly Rect Rect;
            public readonly CodeEntropyNode Node;
            public readonly float HeaderHeight;
            public readonly bool IsAssembly;

            public Tile(Rect rect, CodeEntropyNode node, float headerHeight, bool isAssembly)
            {
                Rect = rect;
                Node = node;
                HeaderHeight = headerHeight;
                IsAssembly = isAssembly;
            }

            public bool HasHeader => HeaderHeight > 0f;
            public Rect HeaderRect => new(Rect.x, Rect.y, Rect.width, HeaderHeight);
        }

        private readonly List<Tile> _tiles = new();
        private readonly List<(Rect Rect, Color Color)> _quads = new();
        private readonly Dictionary<CodeEntropyNode, float> _levels = new();
        private readonly Dictionary<string, Color> _assemblyColors = new();
        private readonly VisualElement _labels;
        private readonly Label _hoverLabel;
        private CodeEntropyNode _root;
        private CodeEntropyNode _hovered;
        private CodeEntropyNode _selected;
        private CodeEntropySizeBy _sizeBy;
        private Func<ClassMetrics, float> _levelOf = metrics => metrics.Entropy.Score / 100f;
        private string _search = string.Empty;

        public event Action<CodeEntropyNode> Selected;
        public event Action<CodeEntropyNode> Opened;
        public event Action<CodeEntropyNode> RootChanged;

        private static readonly StyleLength Auto = new(StyleKeyword.Auto);

        private static bool IsDarkSkin => EditorGUIUtility.isProSkin;
        private static Color Background => IsDarkSkin ? new Color(0.13f, 0.13f, 0.13f) : new Color(0.72f, 0.72f, 0.72f);
        private static Color FrameColor => IsDarkSkin ? new Color(0.22f, 0.22f, 0.22f) : new Color(0.86f, 0.86f, 0.86f);
        private static Color HeaderColor => IsDarkSkin ? new Color(0.28f, 0.28f, 0.28f) : new Color(0.74f, 0.74f, 0.74f);
        private static Color LineColor => IsDarkSkin ? new Color(0.1f, 0.1f, 0.1f) : new Color(0.45f, 0.45f, 0.45f);
        private static Color HeaderText => IsDarkSkin ? new Color(0.88f, 0.88f, 0.88f) : new Color(0.08f, 0.08f, 0.08f);
        private static Color AssemblyText => Color.white;
        private static Color TileText => new(0f, 0f, 0f, 0.82f);
        private static Color HoverOutline => IsDarkSkin ? new Color(1f, 1f, 1f, 0.75f) : new Color(0f, 0f, 0f, 0.75f);
        private static Color SelectedOutline => IsDarkSkin ? Color.white : Color.black;
        private static Color NeutralAssembly => IsDarkSkin ? new Color(0.45f, 0.45f, 0.45f) : new Color(0.5f, 0.5f, 0.5f);

        public CodeEntropyTreemap()
        {
            style.flexGrow = 1;
            style.overflow = Overflow.Hidden;
            style.backgroundColor = Background;
            focusable = true;
            generateVisualContent += Draw;

            _labels = new VisualElement { pickingMode = PickingMode.Ignore };
            _labels.style.position = Position.Absolute;
            _labels.style.left = 0;
            _labels.style.top = 0;
            _labels.style.right = 0;
            _labels.style.bottom = 0;
            Add(_labels);

            _hoverLabel = new Label { pickingMode = PickingMode.Ignore };
            _hoverLabel.style.position = Position.Absolute;
            _hoverLabel.style.maxWidth = HoverMaxWidth;
            _hoverLabel.style.whiteSpace = WhiteSpace.Normal;
            _hoverLabel.style.backgroundColor = IsDarkSkin ? new Color(0.1f, 0.1f, 0.1f, 0.95f) : new Color(1f, 1f, 1f, 0.95f);
            _hoverLabel.style.paddingLeft = 6;
            _hoverLabel.style.paddingRight = 6;
            _hoverLabel.style.paddingTop = 3;
            _hoverLabel.style.paddingBottom = 3;
            _hoverLabel.style.borderLeftWidth = 3;
            _hoverLabel.style.borderTopLeftRadius = 3;
            _hoverLabel.style.borderTopRightRadius = 3;
            _hoverLabel.style.borderBottomLeftRadius = 3;
            _hoverLabel.style.borderBottomRightRadius = 3;
            _hoverLabel.style.display = DisplayStyle.None;
            Add(_hoverLabel);

            RegisterCallback<GeometryChangedEvent>(_ => Relayout());
            RegisterCallback<PointerMoveEvent>(HandlePointerMove);
            RegisterCallback<PointerLeaveEvent>(_ => SetHovered(null, Vector2.zero));
            RegisterCallback<PointerDownEvent>(HandlePointerDown);
            RegisterCallback<KeyDownEvent>(HandleKeyDown);
        }

        public CodeEntropyNode Root
        {
            get => _root;
            set
            {
                _root = value;
                _hovered = null;
                _levels.Clear();
                AssignAssemblyColors();
                Relayout();
                RootChanged?.Invoke(value);
            }
        }

        public CodeEntropySizeBy SizeBy
        {
            get => _sizeBy;
            set
            {
                _sizeBy = value;
                Relayout();
            }
        }

        public void SetLevel(Func<ClassMetrics, float> levelOf)
        {
            _levelOf = levelOf;
            _levels.Clear();
            MarkDirtyRepaint();
        }

        public void SetSearch(string search)
        {
            _search = search?.Trim() ?? string.Empty;
            RebuildLabels();
            MarkDirtyRepaint();
        }

        public void Select(CodeEntropyNode node)
        {
            _selected = node;
            MarkDirtyRepaint();
        }

        public void GoUp()
        {
            if (_root?.Parent != null)
            {
                Root = _root.Parent;
            }
        }

        public static Color ColorOf(float level)
        {
            float scaled = Mathf.Clamp01(level) * (Ramp.Length - 1);
            int lower = Mathf.Min((int)scaled, Ramp.Length - 2);

            return Color.Lerp(Ramp[lower], Ramp[lower + 1], scaled - lower);
        }

        /// <summary>The level of a type, or of a folder as its types' levels averaged by their lines.</summary>
        public float LevelOf(CodeEntropyNode node)
        {
            if (node.IsClass)
            {
                return _levelOf(node.Class);
            }

            if (_levels.TryGetValue(node, out float level))
            {
                return level;
            }

            float weighted = 0f;

            foreach (CodeEntropyNode child in node.Children)
            {
                weighted += LevelOf(child) * child.CodeLines;
            }

            level = node.CodeLines > 0 ? weighted / node.CodeLines : 0f;
            _levels[node] = level;

            return level;
        }

        /// <summary>The hue of the assembly a node sits in, grey for the tree's root.</summary>
        public Color AssemblyColorOf(CodeEntropyNode node)
        {
            CodeEntropyNode assembly = AssemblyOf(node);

            return assembly != null && _assemblyColors.TryGetValue(assembly.Name, out Color color)
                ? color
                : NeutralAssembly;
        }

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

        private static bool IsAssembly(CodeEntropyNode node)
        {
            return node.Parent != null && node.Parent.Parent == null && !node.IsClass;
        }

        /// <summary>Hues by assembly name in order, so they hold whatever is shown and however it is sized.</summary>
        private void AssignAssemblyColors()
        {
            _assemblyColors.Clear();
            CodeEntropyNode top = _root;

            while (top?.Parent != null)
            {
                top = top.Parent;
            }

            if (top == null)
            {
                return;
            }

            List<string> names = new();

            foreach (CodeEntropyNode child in top.Children)
            {
                if (!child.IsClass)
                {
                    names.Add(child.Name);
                }
            }

            names.Sort(StringComparer.Ordinal);

            for (int i = 0; i < names.Count; i++)
            {
                float hue = AssemblyHues[i % AssemblyHues.Length];
                float value = IsDarkSkin ? 0.72f : 0.62f;
                _assemblyColors[names[i]] = Color.HSVToRGB(hue, 0.62f, value);
            }
        }

        private bool Matches(CodeEntropyNode node)
        {
            return _search.Length == 0 || node.Name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Inside an assembly, the whole view is framed in its hue.</summary>
        private bool IsFramed => _root?.Parent != null;

        private void Relayout()
        {
            _tiles.Clear();
            Rect bounds = contentRect;

            if (IsFramed)
            {
                bounds = Inset(bounds, AssemblyBorder);
            }

            if (_root != null && bounds.width > 0f && bounds.height > 0f)
            {
                LayoutChildren(_root, bounds);
            }

            RebuildLabels();
            MarkDirtyRepaint();
        }

        private void LayoutChildren(CodeEntropyNode node, Rect rect)
        {
            if (node.Children.Count == 0)
            {
                return;
            }

            float[] weights = new float[node.Children.Count];

            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = node.Children[i].WeightOf(_sizeBy);
            }

            Rect[] rects = SquarifiedTreemap.Layout(weights, rect);

            // Assemblies stand apart with a gap of background between them.
            float gap = node.Parent == null ? AssemblyGap * 0.5f : 0f;

            for (int i = 0; i < rects.Length; i++)
            {
                LayoutNode(node.Children[i], gap > 0f ? Inset(rects[i], gap) : rects[i]);
            }
        }

        private void LayoutNode(CodeEntropyNode node, Rect rect)
        {
            if (rect.width < MinTileSize || rect.height < MinTileSize)
            {
                return;
            }

            if (node.IsClass)
            {
                _tiles.Add(new Tile(rect, node, 0f, false));

                return;
            }

            bool isAssembly = IsAssembly(node);
            float wantedHeader = isAssembly ? AssemblyHeaderHeight : HeaderHeight;
            float border = isAssembly ? AssemblyBorder : FramePadding;
            bool hasHeader = rect.height > wantedHeader * 2f && rect.width > MinHeaderWidth;
            float header = hasHeader ? wantedHeader : 0f;
            float top = hasHeader ? header : border;
            _tiles.Add(new Tile(rect, node, header, isAssembly));

            Rect inner = new(rect.x + border, rect.y + top, rect.width - border * 2f, rect.height - top - border);

            LayoutChildren(node, inner);
        }

        private void RebuildLabels()
        {
            _labels.Clear();

            foreach (Tile tile in _tiles)
            {
                if (tile.Node.IsClass)
                {
                    if (tile.Rect.width >= LabelMinWidth && tile.Rect.height >= LabelMinHeight)
                    {
                        AddClassLabel(tile);
                    }
                }
                else if (tile.HasHeader)
                {
                    AddHeaderLabel(tile);
                }
            }
        }

        private void AddHeaderLabel(Tile tile)
        {
            CodeEntropyNode node = tile.Node;

            if (tile.IsAssembly)
            {
                string text = $"{node.Name}   {node.CodeLines:N0} lines · {node.ClassCount:N0} types";
                Label label = CreateLabel(Inset(tile.HeaderRect, AssemblyBorder * 0.5f), text, AssemblyText);
                label.style.fontSize = AssemblyFontSize;
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                _labels.Add(label);

                return;
            }

            Rect header = tile.HeaderRect;
            Rect afterSwatch = new(header.x + SwatchSize + 4f, header.y, header.width - SwatchSize - 4f, header.height);
            Label folder = CreateLabel(afterSwatch, $"{node.Name}  {node.CodeLines:N0}", HeaderText);
            folder.style.unityFontStyleAndWeight = FontStyle.Bold;
            _labels.Add(folder);
        }

        private void AddClassLabel(Tile tile)
        {
            ClassMetrics metrics = tile.Node.Class;
            bool hasDetail = tile.Rect.height >= DetailMinHeight;
            string text = hasDetail
                ? $"{tile.Node.Name}\n{metrics.CodeLines:N0} lines · {metrics.Entropy.Score:0}"
                : tile.Node.Name;

            Label label = CreateLabel(tile.Rect, text, TileText);
            label.style.opacity = Matches(tile.Node) ? 1f : DimmedAlpha;
            _labels.Add(label);
        }

        private static Label CreateLabel(Rect rect, string text, Color color)
        {
            Label label = new(text) { pickingMode = PickingMode.Ignore };
            label.style.position = Position.Absolute;
            label.style.left = rect.x + 2f;
            label.style.top = rect.y;
            label.style.width = Mathf.Max(rect.width - 4f, 0f);
            label.style.height = rect.height;
            label.style.fontSize = LabelFontSize;
            label.style.color = color;
            label.style.overflow = Overflow.Hidden;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            label.style.textOverflow = TextOverflow.Ellipsis;
            label.style.unityTextAlign = TextAnchor.UpperLeft;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.paddingTop = 1;
            label.style.paddingBottom = 0;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;

            return label;
        }

        private void Draw(MeshGenerationContext context)
        {
            _quads.Clear();

            if (IsFramed)
            {
                AddOutline(contentRect, AssemblyColorOf(_root), AssemblyBorder);
            }

            foreach (Tile tile in _tiles)
            {
                if (tile.Node.IsClass)
                {
                    Color color = ColorOf(LevelOf(tile.Node));
                    color.a = Matches(tile.Node) ? 1f : DimmedAlpha;
                    AddBox(tile.Rect, LineColor, color, 1f);
                }
                else if (tile.IsAssembly)
                {
                    DrawAssembly(tile);
                }
                else
                {
                    DrawFolder(tile);
                }
            }

            AddOutline(_selected, SelectedOutline, SelectedWidth);
            AddOutline(_hovered, HoverOutline, HoverWidth);
            WriteQuads(context);
        }

        private void DrawAssembly(Tile tile)
        {
            Color hue = AssemblyColorOf(tile.Node);
            AddBox(tile.Rect, hue, Color.Lerp(FrameColor, hue, AssemblyFrameTint), AssemblyBorder);

            if (tile.HasHeader)
            {
                _quads.Add((tile.HeaderRect, hue));
            }
        }

        private void DrawFolder(Tile tile)
        {
            Color hue = AssemblyColorOf(tile.Node);
            AddBox(tile.Rect, Color.Lerp(LineColor, hue, FolderLineTint), Color.Lerp(FrameColor, hue, FolderFrameTint), 1f);

            if (!tile.HasHeader)
            {
                return;
            }

            Rect header = Inset(tile.HeaderRect, 1f);
            _quads.Add((header, Color.Lerp(HeaderColor, hue, FolderHeaderTint)));

            Rect swatch = new(header.x + 2f, header.y + (header.height - SwatchSize) * 0.5f, SwatchSize, SwatchSize);
            AddBox(swatch, LineColor, ColorOf(LevelOf(tile.Node)), 1f);
        }

        private void AddBox(Rect rect, Color border, Color fill, float borderWidth)
        {
            _quads.Add((rect, border));

            if (rect.width > borderWidth * 2f && rect.height > borderWidth * 2f)
            {
                _quads.Add((Inset(rect, borderWidth), fill));
            }
        }

        private void AddOutline(CodeEntropyNode node, Color color, float width)
        {
            if (node == null)
            {
                return;
            }

            foreach (Tile tile in _tiles)
            {
                if (tile.Node == node)
                {
                    AddOutline(tile.Rect, color, width);

                    return;
                }
            }
        }

        private void AddOutline(Rect rect, Color color, float width)
        {
            width = Mathf.Min(width, rect.width * 0.5f, rect.height * 0.5f);
            _quads.Add((new Rect(rect.x, rect.y, rect.width, width), color));
            _quads.Add((new Rect(rect.x, rect.yMax - width, rect.width, width), color));
            _quads.Add((new Rect(rect.x, rect.y, width, rect.height), color));
            _quads.Add((new Rect(rect.xMax - width, rect.y, width, rect.height), color));
        }

        private static Rect Inset(Rect rect, float amount)
        {
            return new Rect(rect.x + amount, rect.y + amount, Mathf.Max(rect.width - amount * 2f, 0f),
                Mathf.Max(rect.height - amount * 2f, 0f));
        }

        private void WriteQuads(MeshGenerationContext context)
        {
            for (int first = 0; first < _quads.Count; first += MaxQuadsPerMesh)
            {
                int count = Mathf.Min(MaxQuadsPerMesh, _quads.Count - first);
                MeshWriteData mesh = context.Allocate(count * 4, count * 6);

                for (int i = 0; i < count; i++)
                {
                    (Rect rect, Color color) = _quads[first + i];
                    Color32 tint = color;
                    ushort corner = (ushort)(i * 4);

                    mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, rect.yMin, Vertex.nearZ), tint = tint });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, rect.yMin, Vertex.nearZ), tint = tint });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMax, rect.yMax, Vertex.nearZ), tint = tint });
                    mesh.SetNextVertex(new Vertex { position = new Vector3(rect.xMin, rect.yMax, Vertex.nearZ), tint = tint });

                    // Clockwise, as UI Toolkit culls the other winding.
                    mesh.SetNextIndex(corner);
                    mesh.SetNextIndex((ushort)(corner + 1));
                    mesh.SetNextIndex((ushort)(corner + 2));
                    mesh.SetNextIndex(corner);
                    mesh.SetNextIndex((ushort)(corner + 2));
                    mesh.SetNextIndex((ushort)(corner + 3));
                }
            }
        }

        private bool TryHit(Vector2 point, out Tile hit)
        {
            for (int i = _tiles.Count - 1; i >= 0; i--)
            {
                if (_tiles[i].Rect.Contains(point))
                {
                    hit = _tiles[i];

                    return true;
                }
            }

            hit = default;

            return false;
        }

        private void HandlePointerMove(PointerMoveEvent pointerEvent)
        {
            Vector2 point = pointerEvent.localPosition;
            SetHovered(TryHit(point, out Tile tile) ? tile.Node : null, point);
        }

        private void SetHovered(CodeEntropyNode node, Vector2 point)
        {
            if (node == null)
            {
                _hoverLabel.style.display = DisplayStyle.None;
            }
            else
            {
                _hoverLabel.text = Describe(node);
                _hoverLabel.style.borderLeftColor = node.IsClass ? ColorOf(LevelOf(node)) : AssemblyColorOf(node);
                _hoverLabel.style.display = DisplayStyle.Flex;
                bool isRightHalf = point.x > contentRect.width - HoverMaxWidth - HoverOffset;
                bool isLowerHalf = point.y > contentRect.height * 0.6f;
                _hoverLabel.style.left = isRightHalf ? Auto : new StyleLength(point.x + HoverOffset);
                _hoverLabel.style.right = isRightHalf ? new StyleLength(contentRect.width - point.x + HoverOffset) : Auto;
                _hoverLabel.style.top = isLowerHalf ? Auto : new StyleLength(point.y + HoverOffset);
                _hoverLabel.style.bottom = isLowerHalf ? new StyleLength(contentRect.height - point.y + HoverOffset) : Auto;
                _hoverLabel.BringToFront();
            }

            if (node != _hovered)
            {
                _hovered = node;
                MarkDirtyRepaint();
            }
        }

        private static string Describe(CodeEntropyNode node)
        {
            if (!node.IsClass)
            {
                return $"<b>{node.Path}</b>\n{node.ClassCount:N0} types · {node.CodeLines:N0} lines · "
                       + $"entropy {node.Score:0} by lines";
            }

            ClassMetrics metrics = node.Class;
            HotPathReport hotPath = metrics.HotPath;
            string hot = hotPath.Entries.Count > 0
                ? $"\nper frame ({string.Join(", ", hotPath.Entries)}): hot-path risk {hotPath.Risk * 100f:0}"
                : "";

            return $"<b>{node.Name}</b>  {metrics.Entropy.Score:0}\n{metrics.CodeLines:N0} lines · "
                   + $"{metrics.MemberCount} members · cognitive max {metrics.CognitiveMax} · "
                   + $"{metrics.Responsibilities} responsibilities · uses {metrics.Efferent}{hot}";
        }

        private void HandlePointerDown(PointerDownEvent pointerEvent)
        {
            Focus();

            if (pointerEvent.button == 1)
            {
                GoUp();
                pointerEvent.StopPropagation();

                return;
            }

            if (pointerEvent.button != 0 || !TryHit(pointerEvent.localPosition, out Tile tile))
            {
                return;
            }

            bool isDoubleClick = pointerEvent.clickCount > 1;

            if (tile.Node.IsClass)
            {
                if (isDoubleClick)
                {
                    Opened?.Invoke(tile.Node);
                }
                else
                {
                    Selected?.Invoke(tile.Node);
                }
            }
            else if (isDoubleClick || (tile.HasHeader && tile.HeaderRect.Contains(pointerEvent.localPosition)))
            {
                Root = tile.Node;
            }
            else
            {
                Selected?.Invoke(tile.Node);
            }

            pointerEvent.StopPropagation();
        }

        private void HandleKeyDown(KeyDownEvent keyEvent)
        {
            if (keyEvent.keyCode == KeyCode.Backspace)
            {
                GoUp();
                keyEvent.StopPropagation();
            }
        }
    }
}
