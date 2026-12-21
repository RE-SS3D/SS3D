using System;

namespace SS3D.Attributes
{
    /// <summary>
    /// A static dictionary or set keyed by a grid that isn't a map's tiles (half-tile paint squares, coarse world cells), so
    /// it can't be a <c>CellMap</c>. The reason names the grid and is reviewed; without it analyzer rule SS3D0017 is an error.
    /// </summary>
    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    public sealed class NotTileKeyedAttribute : Attribute
    {
        public NotTileKeyedAttribute(string reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }
}
