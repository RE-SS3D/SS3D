using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Commands
{
    /// <summary>A tile object on its way to a cell, with what it takes to build it as it was.</summary>
    internal readonly struct LandingTile
    {
        public LandingTile(TileObjectSo tile, Vector2Int origin, Direction direction, SavedSetupEntry[] setup, float yaw)
        {
            Tile = tile;
            Cell = origin;
            Direction = direction;
            Setup = setup;
            Yaw = yaw;
        }

        public TileObjectSo Tile { get; }
        public Vector2Int Cell { get; }
        public Direction Direction { get; }
        public SavedSetupEntry[] Setup { get; }
        public float Yaw { get; }
        public Vector3 Origin => CellContents.WorldOf(Cell);

        public static LandingTile Of(PlacedTileObject placed) =>
            new(placed.tileObjectSO, placed.WorldOrigin, placed.Direction, ObjectSetup.Capture(placed.gameObject), placed.YawOffset);

        /// <summary>The same object after <paramref name="turn"/>: its cell, its facing and the sides its setup names.</summary>
        public LandingTile Turned(GridTurn turn) =>
            new(Tile, turn.Cell(Cell), TileSetups.Facing(Tile, Direction, turn), TileSetups.Turn(Tile, Setup, turn.Quarters), Yaw);
    }
}
