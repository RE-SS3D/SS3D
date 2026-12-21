namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// A tile object whose mesh is not drawn facing north, such as a disposal junction. A construction ghost turns by
    /// this too, so it lies as the placed object will.
    /// </summary>
    public interface IDrawnFacing
    {
        /// <summary>The way the mesh is drawn facing.</summary>
        Direction DrawnFacing { get; }
    }
}
