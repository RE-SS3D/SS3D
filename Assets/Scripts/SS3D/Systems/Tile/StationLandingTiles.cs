#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Random floor on the station, for things that must stay aboard (/tg/ <c>stationloving</c> <c>relocate</c>
    /// picks a random safe station turf): a walkable tile (floor, no wall or door) inside a mapped area.
    /// </summary>
    public static class StationLandingTiles
    {
        private static readonly List<Vector3> Candidates = new();

        /// <summary>Whether something may be put down here.</summary>
        public static bool IsLandingTile(TileOccupancy occupancy, ushort areaId) =>
            areaId != 0 && occupancy.HasPlenum && !occupancy.HasWall && !occupancy.IsDoor;

        /// <summary>Server: the deck at the middle of a random landing tile. False without a map or any such tile.</summary>
        public static bool TryPick(System.Random random, out Vector3 deck)
        {
            deck = default;
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
                return false;

            TileMap map = tiles.CurrentMap;
            ITileQueryService query = tiles.QueryService;
            Candidates.Clear();
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                for (int x = 0; x < TileChunk.ChunkSize; x++)
                {
                    for (int y = 0; y < TileChunk.ChunkSize; y++)
                    {
                        TileCoord coord = query.WorldToTile(chunk.GetWorldPosition(x, y), map.MapId);
                        if (query.TryGetOccupancy(coord, out TileOccupancy occupancy)
                            && IsLandingTile(occupancy, chunk.GetAreaId(x, y)))
                        {
                            Candidates.Add(query.TileToWorld(coord));
                        }
                    }
                }
            }

            if (Candidates.Count == 0)
                return false;

            deck = Candidates[random.Next(Candidates.Count)];
            Candidates.Clear();
            return true;
        }
    }
}
