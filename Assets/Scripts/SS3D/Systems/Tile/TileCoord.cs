using System;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Identifies a tile on a specific map using world grid coordinates.
    /// </summary>
    public struct TileCoord : IEquatable<TileCoord>
    {
        public int MapId;
        public Vector2Int Grid;

        public TileCoord(int mapId, Vector2Int grid)
        {
            MapId = mapId;
            Grid = grid;
        }

        public TileCoord(int mapId, int x, int y) : this(mapId, new Vector2Int(x, y)) { }

        /// <summary>
        /// The tile of map <paramref name="mapId"/> that <paramref name="position"/>, in that map's own coordinates, lies on.
        /// For a world position ask <see cref="ITileQueryService.WorldToTile(Vector3)"/>, which knows the grid under it.
        /// </summary>
        public static TileCoord At(Vector3 position, int mapId) => new(mapId, Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));

        /// <summary>Its middle in its own map's coordinates; <see cref="TileMaps.CentreOf(TileCoord)"/> is where that lies in the world.</summary>
        public Vector3 Centre => new(Grid.x, 0f, Grid.y);

        /// <summary>The tile <paramref name="dx"/> east and <paramref name="dy"/> north of this one, on the same map.</summary>
        public TileCoord Offset(int dx, int dy) => new(MapId, Grid.x + dx, Grid.y + dy);

        public TileCoord Offset(Vector2Int by) => Offset(by.x, by.y);

        /// <summary>
        /// The first (lowest) tile of the block of <paramref name="size"/> by <paramref name="size"/> tiles this one is in: the
        /// key of what is kept for a whole chunk or region of a map.
        /// </summary>
        public TileCoord BlockOf(int size) =>
            new(MapId, Mathf.FloorToInt(Grid.x / (float)size) * size, Mathf.FloorToInt(Grid.y / (float)size) * size);

        public bool Equals(TileCoord other) =>
            MapId == other.MapId && Grid.x == other.Grid.x && Grid.y == other.Grid.y;

        public override bool Equals(object obj) => obj is TileCoord other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MapId;
                hash = (hash * 397) ^ Grid.x;
                hash = (hash * 397) ^ Grid.y;
                return hash;
            }
        }

        public override string ToString() => $"({MapId}:{Grid.x},{Grid.y})";

        public static bool operator ==(TileCoord left, TileCoord right) => left.Equals(right);

        public static bool operator !=(TileCoord left, TileCoord right) => !left.Equals(right);
    }
}
