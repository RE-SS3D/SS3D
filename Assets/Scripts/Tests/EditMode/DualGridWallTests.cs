using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.DualGrid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The dual-grid wall's quarter choice (the same table Tools/split_wall_quarters.py lays its preview maps out with)
    /// and the rule that keeps it to maps tagged experimental_walls, and the panel shells drawn over the quarters.
    /// </summary>
    public sealed class DualGridWallTests
    {
        private const byte None = 0;

        private static byte Bits(params Direction[] directions)
        {
            int bits = 0;
            foreach (Direction direction in directions)
                bits |= 1 << (int)direction;

            return (byte)bits;
        }

        [Test]
        public void Picker_NoSideNeighbours_GivesOuterCorners()
        {
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
                Assert.AreEqual(DualGridQuarter.Outer, DualGridQuarterPicker.Pick(None, None, corner));
        }

        [Test]
        public void StraightRun_EastWest_IsEdgesTurnedPerCorner()
        {
            byte run = Bits(Direction.East, Direction.West);

            // North-east reads east as its east; south-east reads east as its north (turned 90° clockwise).
            Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.Pick(run, None, 0));
            Assert.AreEqual(DualGridQuarter.EdgeN, DualGridQuarterPicker.Pick(run, None, 1));
            Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.Pick(run, None, 2));
            Assert.AreEqual(DualGridQuarter.EdgeN, DualGridQuarterPicker.Pick(run, None, 3));
        }

        [Test]
        public void RunEndingEast_DrawsEndPiecesOnItsOpenSide()
        {
            byte endsEast = Bits(Direction.West);

            Assert.AreEqual(DualGridQuarter.EndE, DualGridQuarterPicker.Pick(endsEast, None, 0));
            Assert.AreEqual(DualGridQuarter.EndN, DualGridQuarterPicker.Pick(endsEast, None, 1));
            Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.Pick(endsEast, None, 2));
            Assert.AreEqual(DualGridQuarter.EdgeN, DualGridQuarterPicker.Pick(endsEast, None, 3));
        }

        [Test]
        public void CornerTile_HasAnOuterAndAnInnerQuarter()
        {
            byte corner = Bits(Direction.North, Direction.East);

            Assert.AreEqual(DualGridQuarter.Inner, DualGridQuarterPicker.Pick(corner, None, 0));
            Assert.AreEqual(DualGridQuarter.Outer, DualGridQuarterPicker.Pick(corner, None, 2));
        }

        [Test]
        public void FilledDiagonal_IsAFlatTop()
        {
            byte block = Bits(Direction.North, Direction.NorthEast, Direction.East);

            Assert.AreEqual(DualGridQuarter.Fill, DualGridQuarterPicker.Pick(block, None, 0));
        }

        [Test]
        public void OtherKindNeighbour_GivesAPostOnThatSide()
        {
            byte run = Bits(Direction.East, Direction.West);
            byte steelEast = Bits(Direction.East);

            Assert.AreEqual(DualGridQuarter.PostE, DualGridQuarterPicker.Pick(run, steelEast, 0));
            Assert.AreEqual(DualGridQuarter.PostN, DualGridQuarterPicker.Pick(run, steelEast, 1));
            Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.Pick(run, steelEast, 2));
        }

        [Test]
        public void OtherKindOnAnInnerCorner_PicksThePostVariant()
        {
            byte corner = Bits(Direction.North, Direction.East);

            Assert.AreEqual(DualGridQuarter.InnerPostE, DualGridQuarterPicker.Pick(corner, Bits(Direction.East), 0));
            Assert.AreEqual(DualGridQuarter.InnerPostN, DualGridQuarterPicker.Pick(corner, Bits(Direction.North), 0));
            Assert.AreEqual(DualGridQuarter.InnerPostNE, DualGridQuarterPicker.Pick(corner, Bits(Direction.North, Direction.East), 0));
        }

        [Test]
        public void DoorBeside_KeepsTheRunAndCapsTheSideFacingIt()
        {
            byte intoDoor = Bits(Direction.West, Direction.East);
            byte doorEast = Bits(Direction.East);

            // The door counts as a wall of another kind: the run goes on (glass stops at a post), and the corners
            // facing it get the cap on top.
            Assert.AreEqual(DualGridQuarter.PostE, DualGridQuarterPicker.Pick(intoDoor, doorEast, 0));
            Assert.IsTrue(DualGridQuarterPicker.CapsEast(doorEast, 0));
            Assert.AreEqual(DualGridQuarter.PostN, DualGridQuarterPicker.Pick(intoDoor, doorEast, 1));
            Assert.IsTrue(DualGridQuarterPicker.CapsNorth(doorEast, 1));
            Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.Pick(intoDoor, doorEast, 2));
            Assert.IsFalse(DualGridQuarterPicker.CapsEast(doorEast, 2) || DualGridQuarterPicker.CapsNorth(doorEast, 2));
        }

        [Test]
        public void CornerBesideADoor_KeepsItsLAndCapsTheArmIntoTheDoor()
        {
            // An L whose west arm meets a (double) airlock and whose other arm runs south.
            byte corner = Bits(Direction.West, Direction.South);
            byte doorWest = Bits(Direction.West);

            Assert.AreEqual(DualGridQuarter.Outer, DualGridQuarterPicker.Pick(corner, doorWest, 0));
            Assert.AreEqual(DualGridQuarter.InnerPostE, DualGridQuarterPicker.Pick(corner, doorWest, 2));
            Assert.IsTrue(DualGridQuarterPicker.CapsEast(doorWest, 2));
            Assert.AreEqual(DualGridQuarter.PostN, DualGridQuarterPicker.Pick(corner, doorWest, 3));
            Assert.IsTrue(DualGridQuarterPicker.CapsNorth(doorWest, 3));
        }

        [Test]
        public void CapBits_PackBesideTheQuarters()
        {
            uint shape = DualGridQuarterPicker.WithCaps(DualGridQuarterPicker.Pack(DualGridQuarter.EdgeE, DualGridQuarter.EdgeN,
                DualGridQuarter.EdgeE, DualGridQuarter.EdgeN), 1, false, true);

            Assert.AreEqual(DualGridQuarter.EdgeN, DualGridQuarterPicker.At(shape, 1));
            Assert.IsTrue(DualGridQuarterPicker.HasCapNorth(shape, 1));
            Assert.IsFalse(DualGridQuarterPicker.HasCapEast(shape, 1));
            Assert.IsFalse(DualGridQuarterPicker.HasCapNorth(shape, 0));
        }

        [Test]
        public void PackedShape_ReadsBackEachCorner()
        {
            uint shape = DualGridQuarterPicker.Pack(DualGridQuarter.Fill, DualGridQuarter.EndN, DualGridQuarter.Outer, DualGridQuarter.InnerPostNE);

            Assert.AreEqual(DualGridQuarter.Fill, DualGridQuarterPicker.At(shape, 0));
            Assert.AreEqual(DualGridQuarter.EndN, DualGridQuarterPicker.At(shape, 1));
            Assert.AreEqual(DualGridQuarter.Outer, DualGridQuarterPicker.At(shape, 2));
            Assert.AreEqual(DualGridQuarter.InnerPostNE, DualGridQuarterPicker.At(shape, 3));
        }

        [Test]
        public void KitWithoutEnds_ClosesARunWithItsStraightPieceAndACap()
        {
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            Mesh piece = new();
            try
            {
                foreach (DualGridQuarter quarter in new DualGridQuarter[]
                         {
                             DualGridQuarter.Outer, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.Inner,
                             DualGridQuarter.Fill, DualGridQuarter.CapE, DualGridQuarter.CapN,
                         })
                    kit.EditorSet(quarter, piece, null);

                // A run coming from the west that stops here.
                uint shape = DualGridWallMeshes.ShapeOf(kit, Bits(Direction.West), None, None);

                Assert.AreEqual(DualGridQuarter.EdgeE, DualGridQuarterPicker.At(shape, 0));
                Assert.IsTrue(DualGridQuarterPicker.HasCapEast(shape, 0));
                Assert.AreEqual(DualGridQuarter.EdgeN, DualGridQuarterPicker.At(shape, 1));
                Assert.IsTrue(DualGridQuarterPicker.HasCapNorth(shape, 1));
                Assert.IsFalse(DualGridQuarterPicker.HasCapEast(shape, 2) || DualGridQuarterPicker.HasCapNorth(shape, 2));
                Assert.IsFalse(DualGridQuarterPicker.HasCapEast(shape, 3) || DualGridQuarterPicker.HasCapNorth(shape, 3));
            }
            finally
            {
                Object.DestroyImmediate(kit);
                Object.DestroyImmediate(piece);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LoneWall_IsAStraightWallClosedAtBothEnds(bool eastWest)
        {
            DualGridWallKit steel = ScriptableObject.CreateInstance<DualGridWallKit>();
            DualGridWallKit glass = ScriptableObject.CreateInstance<DualGridWallKit>();
            Mesh piece = new();
            try
            {
                foreach (DualGridQuarter quarter in new DualGridQuarter[]
                         { DualGridQuarter.Outer, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.CapE, DualGridQuarter.CapN })
                {
                    steel.EditorSet(quarter, piece, null);
                    glass.EditorSet(quarter, piece, null);
                }

                glass.EditorSet(DualGridQuarter.EndE, piece, null);
                glass.EditorSet(DualGridQuarter.EndN, piece, null);

                // Only a diagonal neighbour: still lone.
                byte diagonal = Bits(Direction.NorthEast);
                uint steelShape = DualGridWallMeshes.ShapeOf(steel, diagonal, None, None, eastWest);
                uint glassShape = DualGridWallMeshes.ShapeOf(glass, diagonal, None, None, eastWest);
                for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
                {
                    bool endsEast = (corner % 2 == 0) == eastWest;
                    Assert.AreEqual(endsEast ? DualGridQuarter.EndE : DualGridQuarter.EndN, DualGridQuarterPicker.At(glassShape, corner));
                    Assert.AreEqual(endsEast ? DualGridQuarter.EdgeE : DualGridQuarter.EdgeN, DualGridQuarterPicker.At(steelShape, corner));
                    Assert.AreEqual(endsEast, DualGridQuarterPicker.HasCapEast(steelShape, corner));
                    Assert.AreEqual(!endsEast, DualGridQuarterPicker.HasCapNorth(steelShape, corner));
                }
            }
            finally
            {
                Object.DestroyImmediate(steel);
                Object.DestroyImmediate(glass);
                Object.DestroyImmediate(piece);
            }
        }

        [Test]
        public void PanelKey_ReadsBackEachHalf()
        {
            ushort key = DualGridPanelKey.With(0, 0, DualGridPanelStyle.Steel, DualGridPanelStyle.None);
            key = DualGridPanelKey.With(key, 3, DualGridPanelStyle.Wood, DualGridPanelStyle.Steel);

            Assert.AreEqual(DualGridPanelStyle.Steel, DualGridPanelKey.North(key, 0));
            Assert.AreEqual(DualGridPanelStyle.None, DualGridPanelKey.East(key, 0));
            Assert.AreEqual(DualGridPanelStyle.None, DualGridPanelKey.North(key, 1));
            Assert.AreEqual(DualGridPanelStyle.Wood, DualGridPanelKey.North(key, 3));
            Assert.AreEqual(DualGridPanelStyle.Steel, DualGridPanelKey.East(key, 3));
        }

        [Test]
        public void KitPanels_FallBackToThePlainerQuarter()
        {
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            Mesh face = new(), innerNorth = new(), innerEast = new();
            try
            {
                kit.EditorSetPanel(DualGridPanelStyle.Steel, DualGridQuarter.EdgeE, face, null);
                kit.EditorSetPanel(DualGridPanelStyle.Steel, DualGridQuarter.Inner, innerNorth, innerEast);

                Assert.AreSame(face, kit.PanelOf(DualGridPanelStyle.Steel, DualGridQuarter.PostE).North);
                Assert.AreSame(face, kit.PanelOf(DualGridPanelStyle.Steel, DualGridQuarter.EndE).North);
                Assert.AreSame(innerEast, kit.PanelOf(DualGridPanelStyle.Steel, DualGridQuarter.InnerPostNE).East);
                Assert.IsNull(kit.PanelOf(DualGridPanelStyle.Steel, DualGridQuarter.Outer).North);
                Assert.IsNull(kit.PanelOf(DualGridPanelStyle.Wood, DualGridQuarter.EdgeE).North);
                Assert.IsNull(kit.PanelOf(DualGridPanelStyle.None, DualGridQuarter.EdgeE).North);
            }
            finally
            {
                Object.DestroyImmediate(kit);
                Object.DestroyImmediate(face);
                Object.DestroyImmediate(innerNorth);
                Object.DestroyImmediate(innerEast);
            }
        }

        [Test]
        public void Panels_DrawOnlyTheHalvesTheKeyNames()
        {
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            Mesh north = Triangle(), east = Triangle();
            Mesh built = null;
            try
            {
                kit.EditorSetPanel(DualGridPanelStyle.Steel, DualGridQuarter.Outer, north, east);
                uint lone = DualGridQuarterPicker.Pack(DualGridQuarter.Outer, DualGridQuarter.Outer, DualGridQuarter.Outer, DualGridQuarter.Outer);

                Assert.IsNull(DualGridWallMeshes.Panels(kit, lone, 0));

                ushort key = DualGridPanelKey.With(0, 0, DualGridPanelStyle.Steel, DualGridPanelStyle.None);
                key = DualGridPanelKey.With(key, 2, DualGridPanelStyle.Steel, DualGridPanelStyle.Steel);
                built = DualGridWallMeshes.BuildPanels(kit, lone, key);

                Assert.AreEqual(9, built.vertexCount);
            }
            finally
            {
                Object.DestroyImmediate(kit);
                Object.DestroyImmediate(north);
                Object.DestroyImmediate(east);
                if (built != null)
                    Object.DestroyImmediate(built);
            }
        }

        private static Mesh Triangle() => new()
        {
            vertices = new Vector3[] { Vector3.zero, Vector3.right, Vector3.up },
            triangles = new int[] { 0, 1, 2 },
        };

        [TestCase("DualGridSteelWall", true, true)]
        [TestCase("DualGridSteelWall", false, false)]
        [TestCase("SteelWall", true, false)]
        [TestCase("SteelWindowReinforced", true, false)]
        [TestCase("SteelWall", false, true)]
        [TestCase("SteelGirder", true, true)]
        [TestCase("AirlockCivilian", true, true)]
        public void WallSets_StayOnTheirOwnMaps(string asset, bool experimentalMap, bool allowed)
        {
            Assert.AreEqual(allowed, ExperimentalWallRules.AllowedOn(asset, experimentalMap));
        }
    }
}
