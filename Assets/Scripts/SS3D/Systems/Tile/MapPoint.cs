using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// A world position on the map it stands over, for what is read between tile centres (wind) and points somewhere: read it
    /// at <see cref="Position"/>, and turn the answer back with <see cref="ToWorld"/>. On the station both are the world's.
    /// </summary>
    public readonly struct MapPoint
    {
        private readonly MapFrame _frame;

        private MapPoint(MapFrame frame, int mapId, Vector3 world)
        {
            _frame = frame;
            Position = frame.ToMap(world);
            Tile = TileCoord.At(Position, mapId);
        }

        /// <summary>The tile it lies on.</summary>
        public TileCoord Tile { get; }

        /// <summary>Where it is in the map's own coordinates.</summary>
        public Vector3 Position { get; }

        /// <summary>Where it is on this peer's <see cref="TileChart"/>, for what is read from a texture of tiles (the gas atlas).</summary>
        public Vector3 Chart => TileMaps.OnChart(Tile.MapId, Position);

        /// <summary>On the grid under <paramref name="world"/>, else on the station's map, as <see cref="TileMaps.TileUnder"/>.</summary>
        public static MapPoint Under(Vector3 world) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGetUnder(world, out TileMap map)
                ? On(map, world)
                : new MapPoint(default, TileMapRegistry.StationId, world);

        /// <summary>
        /// On the hull <paramref name="world"/> is over or beside (<see cref="TileMapRegistry.TryGetHull"/>), else on the
        /// station's map: for a hole in a shuttle's floor, which has none of its own.
        /// </summary>
        public static MapPoint Near(Vector3 world) =>
            SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.TryGetHull(world, out TileMap map)
                ? On(map, world)
                : new MapPoint(default, TileMapRegistry.StationId, world);

        public static MapPoint On(TileMap map, Vector3 world) => new(map.Frame, map.MapId, world);

        /// <summary>What moves with its map (<see cref="MapFrame.Root"/>); null on the station's.</summary>
        public Transform Root => _frame.Root;

        /// <summary>A direction of the map, in the world.</summary>
        public Vector3 ToWorld(Vector3 direction) => _frame.IsWorld ? direction : _frame.Root.rotation * direction;
    }
}
