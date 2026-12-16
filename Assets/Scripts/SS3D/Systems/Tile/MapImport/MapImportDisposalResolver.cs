using SS3D.Data.Persistence;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile.MapImport.Dmm;
using System;
using System.Collections.Generic;

namespace SS3D.Systems.Tile.MapImport
{
    /// <summary>Turns a /tg/ disposal pipe into the SS3D piece that is open the same ways.</summary>
    public static class MapImportDisposalResolver
    {
        public const string Pipe = "DisposalPipes";
        public const string Junction = "DisposalJunction";
        public const string JunctionFlipped = "DisposalJunctionFlipped";
        public const string YJunction = "DisposalYJunction";
        public const string Sorting = "DisposalSorting";
        public const string SortingFlipped = "DisposalSortingFlipped";

        /// <summary><paramref name="soName"/> is what the type table chose; a table that chose something else keeps it.</summary>
        public static MapImportPlacement Resolve(string soName, DmmAtom atom)
        {
            MapImportPlacement placement = new() { SoName = soName, Direction = Direction.North };
            if (soName != Pipe || atom?.Path == null)
                return placement;

            string path = atom.Path;
            Direction direction = MapImportDirection.Resolve(atom);
            if (Has(path, "/junction") || Has(path, "/sorting"))
            {
                placement.Direction = direction;
                bool flipped = Has(path, "/flip");
                if (Has(path, "/sorting"))
                    placement.SoName = flipped ? SortingFlipped : Sorting;
                else
                    placement.SoName = Has(path, "/yjunction") ? YJunction : flipped ? JunctionFlipped : Junction;

                // The mail sorters' destinations come from mapping helpers, left for the map editor.
                if (Has(path, "/sorting/wrap"))
                    placement.Setup = PipeSetup("{\"sorts\":1}");

                return placement;
            }

            // A trunk points at the one pipe it serves.
            bool trunk = Has(path, "/trunk");
            byte ends = trunk ? DisposalPipeRouting.Bit(direction) : Ends(direction);
            placement.Direction = trunk ? direction : DisposalPipeRouting.First(ends, Direction.North);
            placement.Setup = PipeSetup("{\"ends\":" + ends + "}");
            return placement;
        }

        /// <summary>A BYOND diagonal is a bend between its two ways; a cardinal is a straight along it.</summary>
        private static byte Ends(Direction direction)
        {
            (Direction first, Direction second) = direction switch
            {
                Direction.NorthEast => (Direction.North, Direction.East),
                Direction.SouthEast => (Direction.South, Direction.East),
                Direction.SouthWest => (Direction.South, Direction.West),
                Direction.NorthWest => (Direction.North, Direction.West),
                _ => (direction, TileHelper.GetOpposite(direction)),
            };
            return (byte)(DisposalPipeRouting.Bit(first) | DisposalPipeRouting.Bit(second));
        }

        private static IReadOnlyList<SavedSetupEntry> PipeSetup(string json) =>
            new[] { new SavedSetupEntry("disposal.pipe", json) };

        private static bool Has(string path, string part) => path.Contains(part, StringComparison.Ordinal);
    }
}
