using SS3D.Systems.Tile;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>The pieces of disposal pipe, /tg/'s <c>disposalpipe</c> types.</summary>
    public enum DisposalPipeKind : byte
    {
        /// <summary>Straight or bent; one a map places under a unit or outlet turns into its trunk.</summary>
        Segment = 0,

        /// <summary>Out ahead; the back and the right side come in.</summary>
        Junction = 1,

        /// <summary>Out ahead; the back and the left side come in.</summary>
        JunctionFlipped = 2,

        /// <summary>Out ahead; both sides come in.</summary>
        YJunction = 3,

        /// <summary>Comes in at the back and goes on ahead, except what it sorts, which turns right.</summary>
        Sorting = 4,

        /// <summary><see cref="Sorting"/> that turns left.</summary>
        SortingFlipped = 5,

        /// <summary>Open all four ways; whatever comes in turns right (/tg/ <c>rotator</c>).</summary>
        Rotator = 6,

        /// <summary><see cref="Rotator"/> that turns left.</summary>
        RotatorFlipped = 7,

        /// <summary>One end, the other up into what stands on it (/tg/ <c>trunk</c>).</summary>
        Trunk = 8,
    }

    /// <summary>
    /// Which ways a piece of pipe is open and where it sends what comes in (/tg/ <c>pipe.dm</c>, <c>pipe_sorting.dm</c>).
    /// Ends are a mask of cardinal directions, one <see cref="Bit"/> each.
    /// </summary>
    public static class DisposalPipeRouting
    {
        public static readonly Direction[] Cardinals = { Direction.North, Direction.East, Direction.South, Direction.West };

        public static byte Bit(Direction direction) => (byte)(1 << (int)direction);

        public static bool Has(byte ends, Direction direction) => (ends & Bit(direction)) != 0;

        public static int Count(byte ends)
        {
            int count = 0;
            foreach (Direction direction in Cardinals)
            {
                if (Has(ends, direction))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>The first open end of <paramref name="ends"/>, or <paramref name="fallback"/> when there is none.</summary>
        public static Direction First(byte ends, Direction fallback)
        {
            foreach (Direction direction in Cardinals)
            {
                if (Has(ends, direction))
                {
                    return direction;
                }
            }

            return fallback;
        }

        public static Direction Right(Direction facing) => TileHelper.GetNextCardinalDir(facing);

        public static Direction Left(Direction facing) => TileHelper.GetOpposite(Right(facing));

        /// <summary>The ends of a piece that doesn't shape itself; 0 for a segment.</summary>
        public static byte FixedEnds(DisposalPipeKind kind, Direction facing) => kind switch
        {
            DisposalPipeKind.Junction or DisposalPipeKind.Sorting =>
                (byte)(Bit(facing) | Bit(TileHelper.GetOpposite(facing)) | Bit(Right(facing))),
            DisposalPipeKind.JunctionFlipped or DisposalPipeKind.SortingFlipped =>
                (byte)(Bit(facing) | Bit(TileHelper.GetOpposite(facing)) | Bit(Left(facing))),
            DisposalPipeKind.YJunction => (byte)(Bit(facing) | Bit(Left(facing)) | Bit(Right(facing))),
            DisposalPipeKind.Trunk => Bit(facing),
            DisposalPipeKind.Rotator or DisposalPipeKind.RotatorFlipped =>
                (byte)(Bit(Direction.North) | Bit(Direction.East) | Bit(Direction.South) | Bit(Direction.West)),
            _ => 0,
        };

        public static bool IsSorting(DisposalPipeKind kind) =>
            kind is DisposalPipeKind.Sorting or DisposalPipeKind.SortingFlipped;

        /// <summary>
        /// Where what moves <paramref name="heading"/> goes on from a piece. <paramref name="sorted"/> is whether a sorting
        /// junction takes it aside; <paramref name="coin"/> picks a side when a junction is entered from the front. False at
        /// a dead end.
        /// </summary>
        public static bool TryExit(DisposalPipeKind kind, Direction facing, byte ends, Direction heading, bool sorted,
            bool coin, out Direction exit)
        {
            Direction entry = TileHelper.GetOpposite(heading);
            switch (kind)
            {
                case DisposalPipeKind.Sorting:
                case DisposalPipeKind.SortingFlipped:
                    Direction side = kind == DisposalPipeKind.Sorting ? Right(facing) : Left(facing);
                    exit = heading != side && sorted ? side : facing;
                    return true;

                case DisposalPipeKind.Rotator:
                    exit = Right(heading);
                    return true;

                case DisposalPipeKind.RotatorFlipped:
                    exit = Left(heading);
                    return true;

                case DisposalPipeKind.Junction:
                case DisposalPipeKind.JunctionFlipped:
                case DisposalPipeKind.YJunction:
                    if (entry != facing)
                    {
                        exit = facing;
                        return true;
                    }

                    byte sides = (byte)(ends & ~Bit(facing));
                    Direction first = First(sides, facing);
                    exit = coin ? first : First((byte)(sides & ~Bit(first)), first);
                    return true;

                default:
                    byte rest = (byte)(ends & ~Bit(entry));
                    exit = First(rest, heading);
                    return rest != 0;
            }
        }
    }
}
