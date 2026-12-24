namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// What the grille (<see cref="DualGridGrilleConnector"/>, on FurnitureBase) joins: the grilles beside it, and the walls
    /// and door sides beside it on Turf, as a wall joins them (<see cref="WallConnectionRule"/>). Under the glass panel it
    /// so takes the glass's shape, and alone it runs into the walls it meets.
    /// </summary>
    public sealed class GrilleConnectionRule : ICrossLayerConnectionRule
    {
        private readonly WallConnectionRule _walls;

        public GrilleConnectionRule(TileMap map)
        {
            _walls = new WallConnectionRule(map);
        }

        public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour) =>
            neighbour != null && neighbour.TryGetComponent(out DualGridGrilleConnector _);

        public bool IsConnectedAcrossLayers(PlacedTileObject self, Direction direction, TileMap map)
        {
            if (self == null || map == null)
                return false;

            PlacedTileObject turf = map.GetNeighbourPlacedObjects(TileLayer.Turf, TileFootprint.Position(map, self))[(int)direction];
            return turf != null && _walls.IsConnected(self, turf);
        }
    }
}
