using System;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// One client-side category segment in a nested radial interaction menu path.
    /// Keeps the stable non-localized <see cref="Id"/> separate from <see cref="DisplayName"/>
    /// and never represents an executable gameplay interaction.
    /// </summary>
    public readonly struct RadialCategorySegment : IEquatable<RadialCategorySegment>
    {
        public readonly string Id;
        public readonly string DisplayName;
        public readonly string IconId;
        public readonly int Order;

        /// <summary>A picture of a thing in the category, drawn in its own colours, in place of the glyph.</summary>
        public readonly Sprite Preview;

        public RadialCategorySegment(string id, string displayName, string iconId = null, int order = 0, Sprite preview = null)
        {
            Id = id ?? string.Empty;
            DisplayName = string.IsNullOrEmpty(displayName) ? Id : displayName;
            IconId = iconId;
            Order = order;
            Preview = preview;
        }

        public bool IsValid => !string.IsNullOrEmpty(Id);

        public bool Equals(RadialCategorySegment other) =>
            string.Equals(Id, other.Id, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is RadialCategorySegment other && Equals(other);

        public override int GetHashCode() => Id != null ? StringComparer.Ordinal.GetHashCode(Id) : 0;
    }
}
