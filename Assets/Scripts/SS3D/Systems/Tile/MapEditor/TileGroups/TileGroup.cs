using SS3D.Systems.Furniture;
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
        Window = 5,

        /// <summary>A floor with something to sit on.</summary>
        Seat = 6,

        /// <summary>A floor with furniture or a machine on it.</summary>
        Object = 7,
    }

    /// <summary>What a template is for: the two lists of the Templates tool. Never renumber: files hold it.</summary>
    public enum TileGroupUse : byte
    {
        Room = 0,

        /// <summary>A whole shuttle: open space round its hull is left out, it docks by one of its doors, and it brings its own rooms.</summary>
        Shuttle = 1,
    }

    /// <summary>A room (area) a shuttle brings with it: everything the room form sets.</summary>
    [Serializable]
    public struct TileGroupRoom
    {
        public string name;
        public string department;
        public string ambience;
        public string lighting;
        public ulong access;

        /// <summary>It runs on an APC, for a ship that makes its own power. Off in files that don't say: a shuttle's rooms need none.</summary>
        public bool needsPower;

        /// <summary>What the station AI may do with it. Files that don't say: normal.</summary>
        public Area.AreaAiAccess aiAccess;
    }

    /// <summary>The door a shuttle docks by, and the way out of it.</summary>
    [Serializable]
    public struct TileGroupDock
    {
        public Vector2Int cell;
        public Direction outward;
    }

    /// <summary>One cell of a saved group, by its offset from the group's south-west corner.</summary>
    [Serializable]
    public struct TileGroupCell
    {
        public Vector2Int cell;
        public TileGroupCellKind kind;
        public ushort decal;
        public ushort paint;

        /// <summary>Which of the group's <see cref="TileGroup.rooms"/> it is in, counted from 1; 0 for none.</summary>
        public ushort room;
    }

    /// <summary>
    /// A piece of a station saved to be placed again, on any map: a room, with its walls, machines, their setup, the items
    /// lying there, and the floor's paint. Positions count from the group's south-west corner. Kept as its own file
    /// (<see cref="TileGroupStore"/>), apart from every map. What belongs to one map stays out: patrol beacons, whose names
    /// are a map's own, the evac dock, and which room (area) a cell is in, unless the group is a shuttle, whose rooms go where it goes.
    /// The editor calls one a template.
    /// </summary>
    [Serializable]
    public sealed class TileGroup
    {
        public string name;
        public Vector2Int size;

        /// <summary>Files from before shuttles have none: rooms.</summary>
        public TileGroupUse use;

        /// <summary>The <see cref="TemplateKind.Id"/> it is listed under; empty or unknown reads as its use's catch-all.</summary>
        public string kind;

        /// <summary>How many people can sit in it, counted when it was saved.</summary>
        public int seats;

        /// <summary>A shuttle's docking door; meaningless in a room.</summary>
        public TileGroupDock dock;
        public TileGroupRoom[] rooms = Array.Empty<TileGroupRoom>();

        /// <summary>It ships with the game (<see cref="TileGroupStore"/> sets it by the folder it came from).</summary>
        [NonSerialized] public bool official;
        public TileGroupCell[] cells = Array.Empty<TileGroupCell>();
        public SavedPlacedTileObject[] tiles = Array.Empty<SavedPlacedTileObject>();
        public SavedPlacedItemObject[] items = Array.Empty<SavedPlacedItemObject>();
        public SpawnPointRecord[] spawnPoints = Array.Empty<SpawnPointRecord>();
        public SavedGasMarkerChunkPayload gasMarkers = new();

        private static readonly TileLayer[] FurnitureLayers = { TileLayer.FurnitureBase, TileLayer.FurnitureTop };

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
                    TileObjectGenericType.Wall => MapEditorPlacementRules.IsWindow(turf.tileObjectSO) ? TileGroupCellKind.Window : TileGroupCellKind.Wall,
                    TileObjectGenericType.Door => TileGroupCellKind.Door,
                    _ => OnFloor(locations),
                };
            }

            foreach (ITileLocation location in locations)
            {
                if (location != null && !location.IsFullyEmpty())
                    return TileGroupCellKind.Floor;
            }

            return TileGroupCellKind.Empty;
        }

        /// <summary>How many people can sit on <paramref name="placed"/>.</summary>
        public static int SeatsOn(PlacedTileObject placed) =>
            placed == null ? 0 : placed.GetComponentsInChildren<SeatAnchor>(true).Length;

        private static TileGroupCellKind OnFloor(ITileLocation[] locations)
        {
            TileGroupCellKind kind = TileGroupCellKind.Floor;
            foreach (TileLayer layer in FurnitureLayers)
            {
                if (locations[(int)layer] is not { } location || !location.TryGetPlacedObject(out PlacedTileObject standing) || standing == null)
                    continue;

                if (SeatsOn(standing) > 0)
                    return TileGroupCellKind.Seat;

                kind = TileGroupCellKind.Object;
            }

            return kind;
        }
    }
}
