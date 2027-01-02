using System.Collections.Generic;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Area
{
    public static class AreaBoundaryEvaluator
    {
        public static bool BlocksAreaExpansion(
            TileCoord from,
            TileCoord to,
            ITileQueryService query,
            AreaId expandingAreaId,
            ushort existingTargetAreaId)
        {
            if (from.MapId != to.MapId)
                return true;

            if (IsTurfWall(query, from) || IsTurfWall(query, to))
                return true;

            if (IsTurfDoor(query, from) || IsTurfDoor(query, to))
                return true;

            if (existingTargetAreaId != AreaId.None && existingTargetAreaId != expandingAreaId.Value)
                return true;

            return !IsWalkable(query, to);
        }

        public static bool IsWalkable(ITileQueryService query, TileCoord coord)
        {
            if (!query.TryGetOccupancy(coord, out TileOccupancy occupancy) || !occupancy.HasPlenum)
                return false;

            return !IsTurfWall(query, coord);
        }

        /// <summary>How many walkable tiles each area has on <paramref name="map"/>, by its id.</summary>
        public static Dictionary<ushort, int> CountWalkable(TileMap map, ITileQueryService query)
        {
            Dictionary<ushort, int> counts = new();
            foreach (TileChunk chunk in map.GetAllChunks())
                for (int y = 0; y < TileConstants.ChunkSize; y++)
                    for (int x = 0; x < TileConstants.ChunkSize; x++)
                    {
                        ushort id = chunk.GetAreaId(x, y);
                        if (id != AreaId.None && IsWalkable(query, TileCoord.At(chunk.GetWorldPosition(x, y), map.MapId)))
                            counts[id] = counts.GetValueOrDefault(id) + 1;
                    }
            return counts;
        }

        /// <summary>Ids of the areas that own at least one walkable tile on any of the maps.</summary>
        public static HashSet<ushort> CollectWalkableAreaIds(IEnumerable<TileMap> maps, ITileQueryService query)
        {
            HashSet<ushort> spatial = new();
            foreach (TileMap map in maps)
            foreach (TileChunk chunk in map.GetAllChunks())
                for (int y = 0; y < TileConstants.ChunkSize; y++)
                    for (int x = 0; x < TileConstants.ChunkSize; x++)
                    {
                        ushort id = chunk.GetAreaId(x, y);
                        if (id == AreaId.None || spatial.Contains(id)) continue;
                        TileCoord coord = TileCoord.At(chunk.GetWorldPosition(x, y), map.MapId);
                        if (IsWalkable(query, coord)) spatial.Add(id);
                    }
            return spatial;
        }

        public static bool IsTurfDoor(ITileQueryService query, TileCoord coord)
        {
            return TryGetTurfGenericType(query, coord, out TileObjectGenericType genericType)
                && genericType == TileObjectGenericType.Door;
        }

        public static bool IsTurfWall(ITileQueryService query, TileCoord coord)
        {
            return TryGetTurfGenericType(query, coord, out TileObjectGenericType genericType)
                && genericType == TileObjectGenericType.Wall;
        }

        private static bool TryGetTurfGenericType(
            ITileQueryService query,
            TileCoord coord,
            out TileObjectGenericType genericType)
        {
            genericType = TileObjectGenericType.None;

            if (!query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant))
                return false;

            if (occupant is not PlacedTileObject placed)
                return false;

            genericType = placed.GenericType;
            return true;
        }
    }
}
