using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Tile;
using Unity.Collections;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// The tiles a wide scrubber draws on: its own and the eight around it that air can reach it from. A corner tile counts
    /// when it is open to both tiles between, as /tg/'s <c>get_atmos_adjacent_turfs(alldir = TRUE)</c> has it, so a wide
    /// scrubber never draws through a wall or a shut door.
    /// </summary>
    public static class ScrubberReach
    {
        public const int MaxTiles = 9;

        /// <summary>Writes the tiles into <paramref name="into"/>, the scrubber's own first, and returns how many.</summary>
        public static int Collect(AtmosSimulation turf, TileCoord centre, TileCoord[] into)
        {
            into[0] = centre;
            int count = 1;
            if (!turf.TryGetCellIndex(centre, out int centreCell))
                return count;

            NativeArray<AtmosNeighbours>.ReadOnly links = turf.Neighbours;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    if ((x == 0 && y == 0) || !turf.TryGetCellIndex(Offset(centre, x, y), out int cell))
                        continue;

                    bool open = x == 0 || y == 0
                        ? Linked(links, centreCell, cell)
                        : OpenThrough(turf, links, centreCell, Offset(centre, x, 0), cell)
                            && OpenThrough(turf, links, centreCell, Offset(centre, 0, y), cell);
                    if (open)
                        into[count++] = Offset(centre, x, y);
                }
            }

            return count;
        }

        private static bool OpenThrough(
            AtmosSimulation turf,
            NativeArray<AtmosNeighbours>.ReadOnly links,
            int from,
            TileCoord between,
            int to) =>
            turf.TryGetCellIndex(between, out int middle) && Linked(links, from, middle) && Linked(links, middle, to);

        private static bool Linked(NativeArray<AtmosNeighbours>.ReadOnly links, int from, int to)
        {
            AtmosNeighbours cell = links[from];
            return cell.North == to || cell.East == to || cell.South == to || cell.West == to;
        }

        private static TileCoord Offset(TileCoord centre, int x, int y) =>
            new(centre.MapId, centre.Grid + new Vector2Int(x, y));
    }
}
