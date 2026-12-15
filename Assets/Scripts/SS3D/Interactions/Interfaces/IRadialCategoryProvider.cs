using System.Collections.Generic;

namespace SS3D.Interactions.Interfaces
{
    /// <summary>
    /// Optional presentation metadata for interactions that should be grouped into nested radial menu categories
    /// on the client. Categories are purely presentation nodes and never alter discovery, RPC identifiers, or
    /// server-authoritative validation.
    /// </summary>
    public interface IRadialCategoryProvider
    {
        /// <summary>
        /// Ordered path of categories from outermost (root-level petal) to innermost parent group,
        /// or null/empty for an ungrouped root-level interaction.
        /// </summary>
        IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent);

        /// <summary>
        /// True when <see cref="IInteraction.GetIcon"/> returns a full-color 3D item/object preview sprite
        /// rather than a monochrome glyph, so the radial petal renders it at full brightness.
        /// </summary>
        bool UsesPreviewIcon => false;
    }
}
