using System;
using System.Collections;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Navigation;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Server: the longest walk on the station from where a body stands, through doors, for the busy round
    /// (<see cref="BusyRoundAutomation"/>). Floods the walkable tiles a few a frame, so finding it isn't a hitch itself.
    /// </summary>
    public static class BusyRoundRoute
    {
        private const int TilesPerFrame = 150;

        private static readonly Vector2Int[] Steps = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

        /// <summary>Fills <paramref name="route"/> with the tiles from the one after <paramref name="from"/> to the farthest one reached.</summary>
        public static IEnumerator FindFarthest(Vector3 from, List<Vector2Int> route)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileNavGrid grid = new(tiles.CurrentMap, tiles.QueryService, NavMode.Walker, opensDoor: _ => true);
            Vector2Int start = TileCoord.At(from).Grid;
            Dictionary<Vector2Int, Vector2Int> cameFrom = new() { [start] = start };
            Queue<Vector2Int> open = new();
            open.Enqueue(start);
            grid.BeginSearch();
            Vector2Int last = start;
            int visited = 0;
            while (open.Count > 0)
            {
                last = open.Dequeue();
                foreach (Vector2Int step in Steps)
                {
                    Vector2Int next = last + step;
                    if (!cameFrom.ContainsKey(next) && grid.IsPassable(next))
                    {
                        cameFrom.Add(next, last);
                        open.Enqueue(next);
                    }
                }

                if (++visited % TilesPerFrame == 0)
                    yield return null;
            }

            if (last == start)
                throw new InvalidOperationException($"No way to walk from {start}");

            route.Clear();
            for (Vector2Int cell = last; cell != start; cell = cameFrom[cell])
                route.Add(cell);
            route.Reverse();
        }
    }
}
