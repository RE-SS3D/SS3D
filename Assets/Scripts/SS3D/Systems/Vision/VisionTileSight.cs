using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// Which tiles of a grid a tile has a straight line to, taking each tile as solid or not (systems/fov.md Rooms).
    /// Symmetric shadowcasting (Albert Ford's): if one floor tile sees another, that one sees it back, and a wall shows
    /// when any part of it is in the line.
    /// </summary>
    public static class VisionTileSight
    {
        private const int Quadrants = 4;

        /// <summary>
        /// Sets <paramref name="sight"/> to 1 for every tile of the <paramref name="size"/> square seen from
        /// <paramref name="origin"/>, leaving the rest as it was, so casts from several tiles add up. Glass stops no
        /// line; an open door does with <paramref name="doorsStop"/>, and shows itself.
        /// </summary>
        public static void Cast(SightTileKind[] kinds, byte[] sight, int size, Vector2Int origin, bool doorsStop = false)
        {
            sight[origin.x + (origin.y * size)] = 1;

            for (int quadrant = 0; quadrant < Quadrants; quadrant++)
                Scan(kinds, sight, size, origin, doorsStop, quadrant, 1, new Slope(-1, 1), new Slope(1, 1));
        }

        /// <summary>One row of a quadrant, between the two slopes, then the rows its gaps lead on to.</summary>
        private static void Scan(SightTileKind[] kinds, byte[] sight, int size, Vector2Int origin, bool doorsStop,
            int quadrant, int depth, Slope start, Slope end)
        {
            if (depth >= size)
                return;

            // The row's tiles, a tile half in at either end counting toward the inside.
            int first = FloorDivide((2 * depth * start.Up) + start.Along, 2 * start.Along);
            int last = -FloorDivide(-((2 * depth * end.Up) - end.Along), 2 * end.Along);

            bool hasPrevious = false;
            bool previousSolid = false;
            for (int column = first; column <= last; column++)
            {
                Vector2Int cell = origin + (quadrant switch
                {
                    0 => new Vector2Int(column, depth),
                    1 => new Vector2Int(column, -depth),
                    2 => new Vector2Int(depth, column),
                    _ => new Vector2Int(-depth, column),
                });
                bool inside = cell.x >= 0 && cell.y >= 0 && cell.x < size && cell.y < size;
                int index = cell.x + (cell.y * size);
                bool solid = !inside || kinds[index] == SightTileKind.Solid
                    || (doorsStop && kinds[index] == SightTileKind.Doorway);

                // A floor tile shows only when its middle is between the slopes, which makes sight go both ways.
                bool middleIn = column * start.Along >= depth * start.Up && column * end.Along <= depth * end.Up;
                if (inside && (solid || middleIn))
                    sight[index] = 1;

                if (hasPrevious && previousSolid && !solid)
                    start = new Slope((2 * column) - 1, 2 * depth);
                if (hasPrevious && !previousSolid && solid)
                    Scan(kinds, sight, size, origin, doorsStop, quadrant, depth + 1, start,
                        new Slope((2 * column) - 1, 2 * depth));

                hasPrevious = true;
                previousSolid = solid;
            }

            if (hasPrevious && !previousSolid)
                Scan(kinds, sight, size, origin, doorsStop, quadrant, depth + 1, start, end);
        }

        private static int FloorDivide(int value, int divisor) =>
            value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

        /// <summary>Sideways over forwards, kept as two whole numbers so a line through a tile's corner is exact.</summary>
        private readonly struct Slope
        {
            public readonly int Up;
            public readonly int Along;

            public Slope(int up, int along)
            {
                Up = up;
                Along = along;
            }
        }
    }
}
