using System.Globalization;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// What a loose disposal construct becomes when it is welded down (/tg/ <c>disposal_pipe_recipes</c>), or a broken
    /// stub. The order is the construct prefab's looks and what goes over the network.
    /// </summary>
    public enum DisposalPiece : byte
    {
        Pipe = 0,
        BentPipe = 1,
        Junction = 2,
        JunctionFlipped = 3,
        YJunction = 4,
        Sorting = 5,
        SortingFlipped = 6,
        Unit = 7,
        Outlet = 8,
        Chute = 9,
        Broken = 10,
        Rotator = 11,
        RotatorFlipped = 12,
        Trunk = 13,
    }

    /// <summary>The facts of each <see cref="DisposalPiece"/>.</summary>
    public static class DisposalPieces
    {
        public const int Count = (int)DisposalPiece.Trunk + 1;

        public static bool IsPipe(DisposalPiece piece) =>
            piece is <= DisposalPiece.SortingFlipped or DisposalPiece.Rotator or DisposalPiece.RotatorFlipped
                or DisposalPiece.Trunk;

        /// <summary>A unit, outlet or chute, which is solid once wrenched down (/tg/ <c>pipe_type.density</c>).</summary>
        public static bool IsMachine(DisposalPiece piece) =>
            piece is DisposalPiece.Unit or DisposalPiece.Outlet or DisposalPiece.Chute;

        /// <summary>The tile object it is welded into; null for a broken stub, which is nothing but scrap.</summary>
        public static string TileName(DisposalPiece piece) => piece switch
        {
            DisposalPiece.Pipe or DisposalPiece.BentPipe => "DisposalPipes",
            DisposalPiece.Junction => "DisposalJunction",
            DisposalPiece.JunctionFlipped => "DisposalJunctionFlipped",
            DisposalPiece.YJunction => "DisposalYJunction",
            DisposalPiece.Sorting => "DisposalSorting",
            DisposalPiece.SortingFlipped => "DisposalSortingFlipped",
            DisposalPiece.Rotator => "DisposalRotator",
            DisposalPiece.RotatorFlipped => "DisposalRotatorFlipped",
            DisposalPiece.Trunk => "DisposalTrunk",
            DisposalPiece.Unit => "DisposalBin",
            DisposalPiece.Outlet => "DisposalOutlet",
            DisposalPiece.Chute => "DeliveryChute",
            _ => null,
        };

        /// <summary><see cref="Name"/> as a thing's own name, such as "Disposal Unit".</summary>
        public static string Title(DisposalPiece piece) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(Name(piece));

        public static string Name(DisposalPiece piece) => piece switch
        {
            DisposalPiece.Pipe => "disposal pipe",
            DisposalPiece.BentPipe => "bent disposal pipe",
            DisposalPiece.Junction or DisposalPiece.JunctionFlipped => "disposal junction",
            DisposalPiece.YJunction => "disposal Y-junction",
            DisposalPiece.Sorting or DisposalPiece.SortingFlipped => "disposal sort junction",
            DisposalPiece.Rotator or DisposalPiece.RotatorFlipped => "disposal rotator",
            DisposalPiece.Trunk => "disposal trunk",
            DisposalPiece.Unit => "disposal unit",
            DisposalPiece.Outlet => "disposal outlet",
            DisposalPiece.Chute => "delivery chute",
            _ => "broken disposal pipe",
        };

        /// <summary>The mirrored junction or rotator; anything else is itself.</summary>
        public static DisposalPiece Flipped(DisposalPiece piece) => piece switch
        {
            DisposalPiece.Junction => DisposalPiece.JunctionFlipped,
            DisposalPiece.JunctionFlipped => DisposalPiece.Junction,
            DisposalPiece.Sorting => DisposalPiece.SortingFlipped,
            DisposalPiece.SortingFlipped => DisposalPiece.Sorting,
            DisposalPiece.Rotator => DisposalPiece.RotatorFlipped,
            DisposalPiece.RotatorFlipped => DisposalPiece.Rotator,
            _ => piece,
        };

        /// <summary>
        /// /tg/ <c>simple_rotation</c>: a quarter turn right, or with <paramref name="flip"/> the mirrored piece; a piece
        /// with no mirror turns right round.
        /// </summary>
        public static (DisposalPiece Piece, Direction Facing) Turned(DisposalPiece piece, Direction facing, bool flip)
        {
            if (!flip)
            {
                return (piece, DisposalPipeRouting.Right(facing));
            }

            DisposalPiece mirrored = Flipped(piece);
            return mirrored != piece ? (mirrored, facing) : (piece, TileHelper.GetOpposite(facing));
        }

        /// <summary>The two ends of a straight or bent pipe facing <paramref name="facing"/>.</summary>
        public static byte Ends(DisposalPiece piece, Direction facing)
        {
            Direction other = piece == DisposalPiece.BentPipe
                ? DisposalPipeRouting.Right(facing)
                : TileHelper.GetOpposite(facing);
            return (byte)(DisposalPipeRouting.Bit(facing) | DisposalPipeRouting.Bit(other));
        }

        /// <summary>What a laid pipe comes off as: its piece and the way that piece faces.</summary>
        public static (DisposalPiece Piece, Direction Facing) Of(DisposalPipeKind kind, byte ends, Direction facing)
        {
            switch (kind)
            {
                case DisposalPipeKind.Junction:
                    return (DisposalPiece.Junction, facing);
                case DisposalPipeKind.JunctionFlipped:
                    return (DisposalPiece.JunctionFlipped, facing);
                case DisposalPipeKind.YJunction:
                    return (DisposalPiece.YJunction, facing);
                case DisposalPipeKind.Sorting:
                    return (DisposalPiece.Sorting, facing);
                case DisposalPipeKind.SortingFlipped:
                    return (DisposalPiece.SortingFlipped, facing);
                case DisposalPipeKind.Rotator:
                    return (DisposalPiece.Rotator, facing);
                case DisposalPipeKind.RotatorFlipped:
                    return (DisposalPiece.RotatorFlipped, facing);
                case DisposalPipeKind.Trunk:
                    return (DisposalPiece.Trunk, facing);
            }

            foreach (Direction direction in DisposalPipeRouting.Cardinals)
            {
                if (DisposalPipeRouting.Has(ends, direction) && DisposalPipeRouting.Has(ends, DisposalPipeRouting.Right(direction)))
                {
                    return (DisposalPiece.BentPipe, direction);
                }
            }

            return (DisposalPiece.Pipe, DisposalPipeRouting.First(ends, facing));
        }
    }
}
