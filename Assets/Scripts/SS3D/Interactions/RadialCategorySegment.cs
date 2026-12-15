using System;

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

        public RadialCategorySegment(string id, string displayName, string iconId = null, int order = 0)
        {
            Id = id ?? string.Empty;
            DisplayName = string.IsNullOrEmpty(displayName) ? Id : displayName;
            IconId = iconId;
            Order = order;
        }

        public bool IsValid => !string.IsNullOrEmpty(Id);

        public bool Equals(RadialCategorySegment other) =>
            string.Equals(Id, other.Id, StringComparison.Ordinal);

        public override bool Equals(object obj) => obj is RadialCategorySegment other && Equals(other);

        public override int GetHashCode() => Id != null ? StringComparer.Ordinal.GetHashCode(Id) : 0;
    }
}
