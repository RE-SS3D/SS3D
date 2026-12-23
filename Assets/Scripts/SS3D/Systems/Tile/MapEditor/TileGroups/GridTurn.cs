using SS3D.Systems.Tile.FloorVisuals;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// Carries a set of cells to a new place on the grid, turned by quarter turns: the cell <see cref="From"/> ends on
    /// <see cref="To"/> and everything else turns around it, clockwise seen from above. The default changes nothing.
    /// </summary>
    public readonly struct GridTurn
    {
        public GridTurn(Vector2Int from, Vector2Int to, int quarters)
        {
            From = from;
            To = to;
            Quarters = quarters & 3;
        }

        public Vector2Int From { get; }
        public Vector2Int To { get; }

        /// <summary>Clockwise quarter turns, 0 to 3.</summary>
        public int Quarters { get; }

        public bool IsIdentity => Quarters == 0 && From == To;

        /// <summary>A move by <paramref name="step"/> without a turn.</summary>
        public static GridTurn By(Vector2Int step) => new(Vector2Int.zero, step, 0);

        /// <summary>The turn an edit carries in its <see cref="Direction"/>: East is one quarter turn, South two, West three.</summary>
        public static int QuartersOf(Direction direction) => ((int)direction / 2) & 3;

        /// <summary>The reverse of <see cref="QuartersOf"/>.</summary>
        public static Direction DirectionOf(int quarters) => (Direction)((quarters & 3) * 2);

        public Vector2Int Cell(Vector2Int cell)
        {
            Vector2Int offset = cell - From;
            for (int i = 0; i < Quarters; i++)
                offset = new Vector2Int(offset.y, -offset.x);

            return To + offset;
        }

        /// <summary>A point that need not be on a cell's centre (an item); its height stays.</summary>
        public Vector3 Position(Vector3 position)
        {
            float x = position.x - From.x;
            float z = position.z - From.y;
            for (int i = 0; i < Quarters; i++)
                (x, z) = (z, -x);

            return new Vector3(To.x + x, position.y, To.y + z);
        }

        public Direction Facing(Direction direction) => (Direction)(((int)direction + Quarters * 2) & 7);

        public Quaternion Rotation(Quaternion rotation) =>
            Quarters == 0 ? rotation : Quaternion.Euler(0f, Quarters * 90f, 0f) * rotation;

        /// <summary>A tile's floor paint, its four squares turned with the tile.</summary>
        public ushort Paint(ushort paint)
        {
            if (Quarters == 0 || paint == 0)
                return paint;

            ushort turned = 0;
            for (int square = 0; square < 4; square++)
            {
                int x = square & 1;
                int y = square >> 1;
                for (int i = 0; i < Quarters; i++)
                    (x, y) = (y, 1 - x);

                turned = FloorPaint.Set(turned, y * 2 + x, FloorPaint.Get(paint, square));
            }

            return turned;
        }
    }
}
