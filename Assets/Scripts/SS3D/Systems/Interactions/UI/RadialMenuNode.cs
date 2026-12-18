using System;
using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Interactions.UI
{
    /// <summary>
    /// One client-side presentation node in a radial interaction menu: either a navigable category group
    /// (<see cref="IsCategory"/>) or a leaf gameplay interaction (<see cref="Interaction"/>).
    /// </summary>
    public sealed class RadialMenuNode
    {
        public string Id { get; }
        public string Label { get; }
        public Sprite Icon { get; }
        public bool IsPreviewIcon { get; }
        public IInteraction Interaction { get; }
        public IReadOnlyList<RadialMenuNode> Children { get; }
        public int Order { get; }
        public bool HasExplicitOrder { get; }
        public int FirstSourceIndex { get; }

        public bool IsCategory => Interaction == null;

        private RadialMenuNode(
            string id,
            string label,
            Sprite icon,
            bool isPreviewIcon,
            IInteraction interaction,
            IReadOnlyList<RadialMenuNode> children,
            int order,
            bool hasExplicitOrder,
            int firstSourceIndex)
        {
            Id = id ?? string.Empty;
            Label = label ?? string.Empty;
            Icon = icon;
            IsPreviewIcon = isPreviewIcon;
            Interaction = interaction;
            Children = children ?? Array.Empty<RadialMenuNode>();
            Order = order;
            HasExplicitOrder = hasExplicitOrder;
            FirstSourceIndex = firstSourceIndex;
        }

        public static RadialMenuNode Root(IReadOnlyList<RadialMenuNode> children) =>
            new("root", string.Empty, null, false, null, children, int.MinValue, false, -1);

        public static RadialMenuNode Category(
            string id,
            string label,
            Sprite icon,
            IReadOnlyList<RadialMenuNode> children,
            int order,
            int firstSourceIndex,
            bool isPreviewIcon = false) =>
            new(id, label, icon, isPreviewIcon, null, children, order, true, firstSourceIndex);

        public static RadialMenuNode Leaf(
            IInteraction interaction,
            string label,
            Sprite icon,
            bool isPreviewIcon,
            int sourceIndex) =>
            new(
                interaction?.GetGenericName() ?? string.Empty,
                label,
                icon,
                isPreviewIcon,
                interaction,
                Array.Empty<RadialMenuNode>(),
                0,
                false,
                sourceIndex);

        internal RadialMenuNode WithOrder(int order) =>
            new(Id, Label, Icon, IsPreviewIcon, Interaction, Children, order, true, FirstSourceIndex);
    }

    /// <summary>
    /// Pure builder that transforms a flat list of viable <see cref="IInteraction"/>s into a deterministic
    /// nested <see cref="RadialMenuNode"/> tree for client presentation.
    /// <para>
    /// Rules:
    /// <list type="bullet">
    /// <item>Interactions without a category path stay at the root in their existing viable order.</item>
    /// <item>Empty categories are never emitted.</item>
    /// <item>Any category that ultimately contains only a single leaf interaction is flattened directly to that leaf.</item>
    /// <item>Any category whose only child is another category absorbs the inner category's children so navigation
    /// preserves the outer category label/icon (e.g. root "Build") without pointless single-option hops.</item>
    /// <item>Ordering at every level is deterministic: ungrouped/leaf nodes keep their pipeline order; sibling categories
    /// sort by <see cref="RadialCategorySegment.Order"/>, then first appearance, then <see cref="RadialCategorySegment.Id"/>.</item>
    /// </list>
    /// </para>
    /// </summary>
    public static class RadialMenuTreeBuilder
    {
        private sealed class MutableGroup
        {
            public readonly RadialCategorySegment Segment;
            public readonly int FirstSourceIndex;
            public readonly List<MutableEntry> Entries = new();
            public readonly Dictionary<string, MutableGroup> Subgroups = new(StringComparer.Ordinal);

            public MutableGroup(RadialCategorySegment segment, int firstSourceIndex)
            {
                Segment = segment;
                FirstSourceIndex = firstSourceIndex;
            }
        }

        private readonly struct MutableEntry
        {
            public readonly MutableGroup Group;
            public readonly RadialMenuNode Leaf;

            public MutableEntry(MutableGroup group)
            {
                Group = group;
                Leaf = null;
            }

            public MutableEntry(RadialMenuNode leaf)
            {
                Group = null;
                Leaf = leaf;
            }

            public bool IsGroup => Group != null;
            public int Order => IsGroup ? Group.Segment.Order : int.MaxValue;
            public int FirstSourceIndex => IsGroup ? Group.FirstSourceIndex : Leaf.FirstSourceIndex;
            public string TieKey => IsGroup ? Group.Segment.Id : Leaf.Id;
        }

        public static RadialMenuNode Build(
            IReadOnlyList<IInteraction> interactions,
            InteractionEvent interactionEvent,
            Func<string, Sprite> resolveCategoryIcon = null,
            Func<IInteraction, InteractionEvent, Sprite> resolveInteractionIcon = null,
            Func<IInteraction, InteractionEvent, string> resolveInteractionLabel = null)
        {
            if (interactions == null || interactions.Count == 0)
            {
                return RadialMenuNode.Root(Array.Empty<RadialMenuNode>());
            }

            resolveCategoryIcon ??= DefaultResolveCategoryIcon;
            resolveInteractionIcon ??= DefaultResolveInteractionIcon;
            resolveInteractionLabel ??= DefaultResolveInteractionLabel;

            MutableGroup root = new(new RadialCategorySegment("root", string.Empty), -1);

            for (int i = 0; i < interactions.Count; i++)
            {
                IInteraction interaction = interactions[i];
                if (interaction == null)
                {
                    continue;
                }

                string label = resolveInteractionLabel(interaction, interactionEvent);
                Sprite icon = resolveInteractionIcon(interaction, interactionEvent);
                bool previewIcon = interaction is IRadialCategoryProvider styleProvider && styleProvider.UsesPreviewIcon;
                RadialMenuNode leaf = RadialMenuNode.Leaf(interaction, label, icon, previewIcon, i);

                IReadOnlyList<RadialCategorySegment> path = interaction is IRadialCategoryProvider provider
                    ? provider.GetRadialCategoryPath(interactionEvent)
                    : null;

                MutableGroup parent = root;
                if (path != null && path.Count > 0)
                {
                    for (int p = 0; p < path.Count; p++)
                    {
                        RadialCategorySegment seg = path[p];
                        if (!seg.IsValid)
                        {
                            continue;
                        }

                        if (!parent.Subgroups.TryGetValue(seg.Id, out MutableGroup child))
                        {
                            child = new MutableGroup(seg, i);
                            parent.Subgroups[seg.Id] = child;
                            parent.Entries.Add(new MutableEntry(child));
                        }

                        parent = child;
                    }
                }

                parent.Entries.Add(new MutableEntry(leaf));
            }

            List<RadialMenuNode> rootChildren = FinalizeChildren(root, isRoot: true, resolveCategoryIcon);
            return RadialMenuNode.Root(rootChildren);
        }

        private static List<RadialMenuNode> FinalizeChildren(
            MutableGroup group,
            bool isRoot,
            Func<string, Sprite> resolveCategoryIcon)
        {
            if (group.Entries.Count == 0)
            {
                return new List<RadialMenuNode>(0);
            }

            // Build children recursively and prune empty categories.
            List<RadialMenuNode> built = new(group.Entries.Count);
            for (int i = 0; i < group.Entries.Count; i++)
            {
                MutableEntry entry = group.Entries[i];
                if (!entry.IsGroup)
                {
                    built.Add(entry.Leaf);
                    continue;
                }

                RadialMenuNode childNode = FinalizeCategory(entry.Group, resolveCategoryIcon);
                if (childNode != null)
                {
                    built.Add(childNode);
                }
            }

            // Deterministic sort:
            // - At the root, preserve each entry's original viable pipeline position (so ungrouped verbs like Drop
            //   and top-level categories like Build appear in predictable priority order).
            // - Inside a category, sort by explicit category/item order, then pipeline position, then stable ID.
            built.Sort((a, b) => CompareNodes(a, b, isRoot));
            return built;
        }

        private static RadialMenuNode FinalizeCategory(
            MutableGroup group,
            Func<string, Sprite> resolveCategoryIcon)
        {
            List<RadialMenuNode> children = FinalizeChildren(group, isRoot: false, resolveCategoryIcon);
            if (children.Count == 0)
            {
                return null;
            }

            // Single-leaf flattening: never open a submenu that only offers one executable action.
            // Inherit the collapsed category's Order so flattened singletons still sit in their category's slot.
            if (children.Count == 1 && !children[0].IsCategory)
            {
                return children[0].WithOrder(group.Segment.Order);
            }

            // Single-subcategory collapse: if this category wraps only one nested category, hoist the inner
            // category's children so we keep the outer category's petal (e.g. root "Build") without a dead hop.
            while (children.Count == 1 && children[0].IsCategory)
            {
                IReadOnlyList<RadialMenuNode> grandChildren = children[0].Children;
                if (grandChildren.Count == 0)
                {
                    return null;
                }

                if (grandChildren.Count == 1 && !grandChildren[0].IsCategory)
                {
                    return grandChildren[0].WithOrder(group.Segment.Order);
                }

                children = new List<RadialMenuNode>(grandChildren);
            }

            bool preview = group.Segment.Preview != null;
            Sprite icon = preview ? group.Segment.Preview
                : string.IsNullOrEmpty(group.Segment.IconId) ? null : resolveCategoryIcon(group.Segment.IconId);
            return RadialMenuNode.Category(
                group.Segment.Id,
                group.Segment.DisplayName,
                icon,
                children,
                group.Segment.Order,
                group.FirstSourceIndex,
                preview);
        }

        private static int CompareNodes(RadialMenuNode a, RadialMenuNode b, bool isRoot)
        {
            if (isRoot)
            {
                int sourceCmp = a.FirstSourceIndex.CompareTo(b.FirstSourceIndex);
                return sourceCmp != 0 ? sourceCmp : string.CompareOrdinal(a.Id, b.Id);
            }

            // Inside categories: strict weak ordering — direct leaves (no explicit Order) sort first in pipeline
            // order, followed by explicit-Order entries (categories and flattened single-leaf categories) sorted
            // by Order ascending, with source index and stable ID tie-breakers for a total ordering.
            if (a.HasExplicitOrder != b.HasExplicitOrder)
            {
                return a.HasExplicitOrder ? 1 : -1;
            }

            if (a.HasExplicitOrder)
            {
                int orderCmp = a.Order.CompareTo(b.Order);
                if (orderCmp != 0)
                {
                    return orderCmp;
                }
            }

            int idxCmp = a.FirstSourceIndex.CompareTo(b.FirstSourceIndex);
            if (idxCmp != 0)
            {
                return idxCmp;
            }

            return string.CompareOrdinal(a.Id, b.Id);
        }

        private static Sprite DefaultResolveCategoryIcon(string iconId) =>
            string.IsNullOrEmpty(iconId) ? null : InteractionIconLookup.Get(iconId);

        private static Sprite DefaultResolveInteractionIcon(IInteraction interaction, InteractionEvent interactionEvent) =>
            interaction.GetIcon(interactionEvent);

        private static string DefaultResolveInteractionLabel(IInteraction interaction, InteractionEvent interactionEvent) =>
            interaction.GetName(interactionEvent);
    }
}
