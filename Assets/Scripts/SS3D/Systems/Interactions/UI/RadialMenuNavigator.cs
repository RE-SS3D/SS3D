using System;
using System.Collections.Generic;
using SS3D.Interactions.Interfaces;

namespace SS3D.Systems.Interactions.UI
{
    public enum RadialSelectKind : byte
    {
        None = 0,
        OpenedCategory = 1,
        SelectedInteraction = 2,
    }

    public readonly struct RadialSelectResult
    {
        public readonly RadialSelectKind Kind;
        public readonly RadialMenuNode Node;
        public readonly IInteraction Interaction;

        private RadialSelectResult(RadialSelectKind kind, RadialMenuNode node, IInteraction interaction)
        {
            Kind = kind;
            Node = node;
            Interaction = interaction;
        }

        public static RadialSelectResult None => default;

        public static RadialSelectResult Category(RadialMenuNode node) =>
            new(RadialSelectKind.OpenedCategory, node, null);

        public static RadialSelectResult Leaf(RadialMenuNode node) =>
            new(RadialSelectKind.SelectedInteraction, node, node?.Interaction);
    }

    /// <summary>
    /// Pure navigation stack over a <see cref="RadialMenuNode"/> tree.
    /// Keeps submenu traversal completely decoupled from UI Toolkit elements and gameplay RPCs.
    /// </summary>
    public sealed class RadialMenuNavigator
    {
        private readonly List<RadialMenuNode> _stack = new(4);

        public RadialMenuNode Current => _stack.Count > 0 ? _stack[_stack.Count - 1] : null;

        public IReadOnlyList<RadialMenuNode> CurrentNodes => Current != null ? Current.Children : Array.Empty<RadialMenuNode>();

        /// <summary>0 at the root wheel, 1 inside a first-level category, etc.</summary>
        public int Depth => Math.Max(0, _stack.Count - 1);

        public bool IsAtRoot => _stack.Count <= 1;

        public string CurrentCategoryLabel => IsAtRoot ? string.Empty : Current?.Label ?? string.Empty;

        public void Reset(RadialMenuNode root)
        {
            _stack.Clear();
            if (root != null)
            {
                _stack.Add(root);
            }
        }

        public void Clear() => _stack.Clear();

        /// <summary>
        /// Selects petal <paramref name="index"/> at the current level.
        /// Selecting a category pushes it onto the stack and returns <see cref="RadialSelectKind.OpenedCategory"/>;
        /// selecting a leaf returns <see cref="RadialSelectKind.SelectedInteraction"/> without mutating the stack.
        /// </summary>
        public RadialSelectResult Select(int index)
        {
            IReadOnlyList<RadialMenuNode> nodes = CurrentNodes;
            if (index < 0 || index >= nodes.Count)
            {
                return RadialSelectResult.None;
            }

            RadialMenuNode picked = nodes[index];
            if (picked == null)
            {
                return RadialSelectResult.None;
            }

            if (picked.IsCategory)
            {
                if (picked.Children.Count == 0)
                {
                    return RadialSelectResult.None;
                }

                _stack.Add(picked);
                return RadialSelectResult.Category(picked);
            }

            return picked.Interaction != null
                ? RadialSelectResult.Leaf(picked)
                : RadialSelectResult.None;
        }

        /// <summary>
        /// Navigates back to the parent wheel. Returns false when already at the root (signaling the caller to close).
        /// </summary>
        public bool TryGoBack()
        {
            if (_stack.Count <= 1)
            {
                return false;
            }

            _stack.RemoveAt(_stack.Count - 1);
            return true;
        }
    }
}
