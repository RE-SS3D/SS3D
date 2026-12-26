namespace SS3D.Systems.Tile.Connections.DualGrid
{
    /// <summary>
    /// What the grille (<see cref="DualGridGrilleConnector"/>, on FurnitureBase) joins: the grilles beside it, and the walls
    /// and door sides beside it on Turf, as a wall joins them (<see cref="WallConnectionRule"/>). Under the glass panel it
    /// so takes the glass's shape, and alone it runs into the walls it meets. Under a shuttle window it stays apart from
    /// the station's walls, and from grilles under its windows, as the window does (<see cref="ShuttleHullRules"/>).
    /// </summary>
    public sealed class GrilleConnectionRule : ICrossLayerConnectionRule
    {
        private readonly TileMap _map;
        private readonly WallConnectionRule _walls;

        public GrilleConnectionRule(TileMap map)
        {
            _map = map;
            _walls = new WallConnectionRule(map);
        }

        public bool IsConnected(PlacedTileObject self, PlacedTileObject neighbour) =>
            neighbour != null && neighbour.TryGetComponent(out DualGridGrilleConnector _)
            && !ShuttleHullRules.KeepsApart(WallOver(self), WallOver(neighbour));

        public bool IsConnectedAcrossLayers(PlacedTileObject self, Direction direction, TileMap map)
        {
            if (self == null || map == null)
                return false;

            PlacedTileObject turf = map.GetNeighbourPlacedObjects(TileLayer.Turf, TileFootprint.Position(map, self))[(int)direction];
            return turf != null && !ShuttleHullRules.KeepsApart(WallOver(self), turf) && _walls.IsConnected(self, turf);
        }

        /// <summary>What stands on Turf in <paramref name="grille"/>'s cell: the window over it, or null.</summary>
        private PlacedTileObject WallOver(PlacedTileObject grille) =>
            grille != null && _map != null && _map.TryGetTileLocation(TileLayer.Turf, TileFootprint.Position(_map, grille), out ITileLocation turf)
                && turf.TryGetPlacedObject(out PlacedTileObject standing)
                ? standing
                : null;
    }
}
