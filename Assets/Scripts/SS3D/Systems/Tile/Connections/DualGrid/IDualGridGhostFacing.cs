namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// A dual-grid piece that runs along its facing while lone (a wall, a grille). A map editor ghost has no placed
    /// direction, so it sets the facing here (<c>ConstructionGhostAdjacency</c>).
    /// </summary>
    public interface IDualGridGhostFacing
    {
        void SetGhostDirection(Direction direction);
    }
}
