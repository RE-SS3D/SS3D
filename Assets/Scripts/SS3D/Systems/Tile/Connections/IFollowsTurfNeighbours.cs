namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// An engine-driven connector on FurnitureBase whose shape also reads the Turf beside it (the grille joins the walls
    /// around it, <see cref="DualGrid.GrilleConnectionRule"/>). The engine queues only a placed object's own layer, so
    /// <see cref="TileMap"/> queues these through <see cref="AdjacencyEngine.QueueTurfFollowers"/> when a Turf object
    /// beside them is placed or cleared.
    /// </summary>
    public interface IFollowsTurfNeighbours : IEngineDrivenAdjacency
    {
    }
}
