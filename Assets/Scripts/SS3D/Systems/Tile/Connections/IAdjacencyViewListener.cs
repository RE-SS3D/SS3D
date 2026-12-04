namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// A component beside a <see cref="TileAdjacencyView"/> that follows its object's shape: called after each new set
    /// of connections has turned the object and swapped its mesh, on the server and on every client. Wall panels use it
    /// to re-fit themselves when a wall becomes a corner or an end.
    /// </summary>
    public interface IAdjacencyViewListener
    {
        /// <param name="connections">The eight neighbour bits, one per <see cref="Direction"/> (bit n is direction n).</param>
        void OnAdjacencyApplied(byte connections);
    }
}
