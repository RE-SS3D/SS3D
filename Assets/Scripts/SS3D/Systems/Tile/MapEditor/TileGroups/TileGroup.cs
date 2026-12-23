using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>What stands on one cell of a group, as its preview and thumbnail draw it.</summary>
    public enum TileGroupCellKind : byte
    {
        /// <summary>Not one of the group's cells.</summary>
        Outside = 0,

        /// <summary>Selected, but nothing stands there: open space.</summary>
        Empty = 1,

        /// <summary>A floor, or anything that is neither a wall nor a door.</summary>
        Floor = 2,
        Wall = 3,
        Door = 4,
    }

    /// <summary>One cell of a saved group, by its offset from the group's south-west corner.</summary>
    [Serializable]
    public struct TileGroupCell
    {
        public Vector2Int cell;
        public TileGroupCellKind kind;
        public ushort decal;
        public ushort paint;
    }

    /// <summary>
    /// A piece of a station saved to be placed again, on any map: a room, with its walls, machines, their setup, the items
    /// lying there, and the floor's paint. Positions count from the group's south-west corner. Kept as its own file
    /// (<see cref="TileGroupStore"/>), apart from every map. What belongs to one map stays out: which room (area) a cell is
    /// in, and patrol beacons, whose names are a map's own.
    /// </summary>
    [Serializable]
    public sealed class TileGroup
    {
        public string name;
        public Vector2Int size;
        public TileGroupCell[] cells = Array.Empty<TileGroupCell>();
        public SavedPlacedTileObject[] tiles = Array.Empty<SavedPlacedTileObject>();
        public SavedPlacedItemObject[] items = Array.Empty<SavedPlacedItemObject>();
        public SpawnPointRecord[] spawnPoints = Array.Empty<SpawnPointRecord>();
        public SavedGasMarkerChunkPayload gasMarkers = new();

        /// <summary>The cell held under the cursor, which a group of <paramref name="size"/> turns around.</summary>
        public static Vector2Int PivotOf(Vector2Int size) => new(size.x / 2, size.y / 2);

        /// <summary>From the group's own cells to the map, held at <paramref name="at"/>.</summary>
        public static GridTurn TurnAt(Vector2Int size, Vector2Int at, int quarters) => new(PivotOf(size), at, quarters);

        /// <summary>What stands on <paramref name="cell"/> of <paramref name="map"/>, by its tile objects.</summary>
        public static TileGroupCellKind KindAt(TileMap map, Vector2Int cell)
        {
            if (map == null || !map.TryGetTileLocations(new Vector3(cell.x, 0f, cell.y), out ITileLocation[] locations))
                return TileGroupCellKind.Empty;

            if (locations[(int)TileLayer.Turf] is { } turfLocation && turfLocation.TryGetPlacedObject(out PlacedTileObject turf)
                && turf != null)
            {
                return turf.GenericType switch
                {
                    TileObjectGenericType.Wall => TileGroupCellKind.Wall,
                    TileObjectGenericType.Door => TileGroupCellKind.Door,
                    _ => TileGroupCellKind.Floor,
                };
            }

            foreach (ITileLocation location in locations)
            {
                if (location != null && !location.IsFullyEmpty())
                    return TileGroupCellKind.Floor;
            }

            return TileGroupCellKind.Empty;
        }
    }
}
