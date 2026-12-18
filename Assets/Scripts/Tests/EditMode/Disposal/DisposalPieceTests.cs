using NUnit.Framework;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System;

namespace EditorTests.Disposal
{
    /// <summary>The facts of each loose piece: what it is saved and sent as, and what a slice and a re-weld make of it.</summary>
    public class DisposalPieceTests
    {
        /// <summary>The numbers are the construct prefab's looks and what goes over the network and into saves.</summary>
        [Test]
        public void ThePiecesKeepTheirNumbers()
        {
            (DisposalPiece Piece, int Number)[] pinned =
            {
                (DisposalPiece.Pipe, 0), (DisposalPiece.BentPipe, 1), (DisposalPiece.Junction, 2),
                (DisposalPiece.JunctionFlipped, 3), (DisposalPiece.YJunction, 4), (DisposalPiece.Sorting, 5),
                (DisposalPiece.SortingFlipped, 6), (DisposalPiece.Unit, 7), (DisposalPiece.Outlet, 8),
                (DisposalPiece.Chute, 9), (DisposalPiece.Broken, 10), (DisposalPiece.Rotator, 11),
                (DisposalPiece.RotatorFlipped, 12), (DisposalPiece.Trunk, 13),
            };

            foreach ((DisposalPiece piece, int number) in pinned)
            {
                Assert.AreEqual(number, (int)piece, piece + " moved: append new pieces, never reorder");
            }

            Assert.AreEqual(pinned.Length, Enum.GetValues(typeof(DisposalPiece)).Length, "A piece with no number pinned here");
            Assert.AreEqual(pinned.Length, DisposalPieces.Count, "Count follows the last piece");
        }

        [Test]
        public void ASlicedPipeComesBackAsItself_WhicheverWayItIsLaidDown()
        {
            foreach (DisposalPiece piece in new[] { DisposalPiece.Pipe, DisposalPiece.BentPipe })
            {
                foreach (Direction facing in DisposalPipeRouting.Cardinals)
                {
                    byte ends = DisposalPieces.Ends(piece, facing);
                    (DisposalPiece sliced, Direction slicedFacing) = DisposalPieces.Of(DisposalPipeKind.Segment, ends, facing);

                    Assert.AreEqual(piece, sliced, piece + " facing " + facing);
                    Assert.AreEqual(ends, DisposalPieces.Ends(sliced, slicedFacing), "Welded again it joins the same two sides");
                }
            }
        }

        [Test]
        public void EveryPieceTurnsRoundInFourQuarters_AndFlipsBack()
        {
            for (int i = 0; i < DisposalPieces.Count; i++)
            {
                DisposalPiece piece = (DisposalPiece)i;
                foreach (Direction facing in DisposalPipeRouting.Cardinals)
                {
                    DisposalPiece turned = piece;
                    Direction turnedFacing = facing;
                    for (int quarter = 0; quarter < 4; quarter++)
                    {
                        (turned, turnedFacing) = DisposalPieces.Turned(turned, turnedFacing, flip: false);
                    }

                    Assert.AreEqual((piece, facing), (turned, turnedFacing), piece + " after four quarter turns");

                    (DisposalPiece once, Direction onceFacing) = DisposalPieces.Turned(piece, facing, flip: true);
                    (DisposalPiece twice, Direction twiceFacing) = DisposalPieces.Turned(once, onceFacing, flip: true);
                    Assert.AreEqual((piece, facing), (twice, twiceFacing), piece + " flipped twice");
                }
            }
        }

        [Test]
        public void AFlipSwapsAMirroredPiece_AndTurnsOneWithNoMirrorRoundInstead()
        {
            Assert.AreEqual((DisposalPiece.JunctionFlipped, Direction.East),
                DisposalPieces.Turned(DisposalPiece.Junction, Direction.East, flip: true));
            Assert.AreEqual((DisposalPiece.Pipe, Direction.West),
                DisposalPieces.Turned(DisposalPiece.Pipe, Direction.East, flip: true));
            Assert.AreEqual((DisposalPiece.Pipe, Direction.South),
                DisposalPieces.Turned(DisposalPiece.Pipe, Direction.East, flip: false));
        }
    }
}
