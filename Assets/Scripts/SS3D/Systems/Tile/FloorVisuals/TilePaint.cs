namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// The map editor's tile paints, valued by the palette index a painted square holds (<see cref="FloorPaint"/>). Named
    /// for /tg/station's floor tile colours (<c>tilecoloring.dm</c>; its "neutral" is Grey, "dark" Black and "bar"
    /// Maroon). Saved maps store these values: append new paints at the end, never renumber one, and stay at or under
    /// <see cref="FloorPaint.MaxColors"/>.
    /// </summary>
    public enum TilePaint : byte
    {
        None = 0,
        DarkBlue = 1,
        Red = 2,
        Yellow = 3,
        Blue = 4,
        Purple = 5,
        Brown = 6,
        Green = 7,
        Grey = 8,
        Black = 9,
        White = 10,
        DarkGreen = 11,
        DarkRed = 12,
        Maroon = 13,
    }
}
