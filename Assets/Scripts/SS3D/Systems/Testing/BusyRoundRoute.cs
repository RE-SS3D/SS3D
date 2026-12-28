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

        /// <summary>Fills <paramref name="reached"/> with the nearest <paramref name="most"/> tiles a body could walk to, nearest first.</summary>
        public static IEnumerator Reach(Vector3 from, List<Vector2Int> reached, int most)
        {
            reached.Clear();
            yield return Flood(from, new Dictionary<Vector2Int, Vector2Int>(), reached, most);
        }

        /// <summary>
        /// Fills <paramref name="route"/> with the tiles from the one after <paramref name="from"/> to the farthest one reached,
        /// or to the last of the nearest <paramref name="most"/> for a shorter walk. None when there is no way out.
        /// </summary>
        public static IEnumerator FindFarthest(Vector3 from, List<Vector2Int> route, int most = int.MaxValue)
        {
            Dictionary<Vector2Int, Vector2Int> cameFrom = new();
            List<Vector2Int> reached = new();
            yield return Flood(from, cameFrom, reached, most);
            route.Clear();
            for (Vector2Int cell = reached[^1]; cell != reached[0]; cell = cameFrom[cell])
                route.Add(cell);
            route.Reverse();
        }

        /// <summary>The start itself comes first in <paramref name="reached"/>.</summary>
        private static IEnumerator Flood(Vector3 from, Dictionary<Vector2Int, Vector2Int> cameFrom, List<Vector2Int> reached, int most)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileNavGrid grid = new(tiles.CurrentMap, tiles.QueryService, NavMode.Walker, opensDoor: _ => true);
            Vector2Int start = TileCoord.At(from, TileMapRegistry.StationId).Grid;
            cameFrom[start] = start;
            Queue<Vector2Int> open = new();
            open.Enqueue(start);
            grid.BeginSearch();
            while (open.Count > 0 && reached.Count < most)
            {
                Vector2Int cell = open.Dequeue();
                reached.Add(cell);
                foreach (Vector2Int step in Steps)
                {
                    Vector2Int next = cell + step;
                    if (!cameFrom.ContainsKey(next) && grid.IsPassable(next))
                    {
                        cameFrom.Add(next, cell);
                        open.Enqueue(next);
                    }
                }

                if (reached.Count % TilesPerFrame == 0)
                    yield return null;
            }
        }
    }
}
