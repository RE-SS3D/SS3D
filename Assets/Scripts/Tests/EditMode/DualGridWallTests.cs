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

                foreach (DualGridQuarter quarter in new DualGridQuarter[]
                         {
                             DualGridQuarter.EndE, DualGridQuarter.EndN, DualGridQuarter.PostE, DualGridQuarter.PostN,
                             DualGridQuarter.StopE, DualGridQuarter.StopN,
                         })
                    glass.EditorSet(quarter, piece, null);

                // Only a diagonal neighbour: still lone.
                byte diagonal = Bits(Direction.NorthEast);
                uint steelShape = DualGridWallMeshes.ShapeOf(steel, diagonal, None, None, eastWest);
                uint glassShape = DualGridWallMeshes.ShapeOf(glass, diagonal, None, None, eastWest);
                for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
                {
                    // Both kits close an end with Wall End: glass on its post (no glass behind to pad), steel on its
                    // straight piece.
                    bool endsEast = (corner % 2 == 0) == eastWest;
                    Assert.AreEqual(endsEast ? DualGridQuarter.PostE : DualGridQuarter.PostN, DualGridQuarterPicker.At(glassShape, corner));
                    Assert.AreEqual(endsEast ? DualGridQuarter.EdgeE : DualGridQuarter.EdgeN, DualGridQuarterPicker.At(steelShape, corner));
                    foreach (uint shape in new[] { steelShape, glassShape })
                    {
                        Assert.AreEqual(endsEast, DualGridQuarterPicker.HasCapEast(shape, corner));
                        Assert.AreEqual(!endsEast, DualGridQuarterPicker.HasCapNorth(shape, corner));
                    }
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
        public void GlassRunEnds_ArePadded_GlassMeetingSteelStopsAtAPost()
        {
            DualGridWallKit glass = GlassKit(out Mesh piece);
            try
            {
                // A glass run going east into steel: posts, and no cap between walls (owner, 2026-12-03).
                byte run = Bits(Direction.West, Direction.East);
                uint intoSteel = DualGridWallMeshes.ShapeOf(glass, run, Bits(Direction.East), None);
                AssertQuarters(intoSteel, DualGridQuarter.PostE, DualGridQuarter.PostN, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN);
                AssertCaps(intoSteel);

                // A run that just stops: the end's half tile is solid under Wall End, the glass stops at the middle.
                uint freeEnd = DualGridWallMeshes.ShapeOf(glass, Bits(Direction.West), None, None);
                AssertQuarters(freeEnd, DualGridQuarter.EndE, DualGridQuarter.EndN, DualGridQuarter.StopE, DualGridQuarter.StopN);
                AssertCaps(freeEnd, (0, true), (1, false));

                // The same at an airlock.
                uint intoDoor = DualGridWallMeshes.ShapeOf(glass, run, None, Bits(Direction.East));
                AssertQuarters(intoDoor, DualGridQuarter.EndE, DualGridQuarter.EndN, DualGridQuarter.StopE, DualGridQuarter.StopN);
                AssertCaps(intoDoor, (0, true), (1, false));

                // A glass tile between steel and a free end has no glass to pad: posts at both ends, capped at the free one.
                uint steelBehind = DualGridWallMeshes.ShapeOf(glass, Bits(Direction.West), Bits(Direction.West), None);
                AssertQuarters(steelBehind, DualGridQuarter.PostE, DualGridQuarter.PostN, DualGridQuarter.PostE, DualGridQuarter.PostN);
                AssertCaps(steelBehind, (0, true), (1, false));
            }
            finally
            {
                Object.DestroyImmediate(glass);
                Object.DestroyImmediate(piece);
            }
        }

        [Test]
        public void GlassAtAnAirlock_JoiningSteelAcrossTheRun_IsNotPadded()
        {
            // Airlock west, glass east, steel north: a T, so the tile keeps its corner and post pieces under the cap
            // instead of padding its south half (owner, 2026-12-04: the padded half broke the T).
            DualGridWallKit glass = GlassKit(out Mesh piece);
            try
            {
                uint shape = DualGridWallMeshes.ShapeOf(glass, Bits(Direction.West, Direction.East, Direction.North),
                    Bits(Direction.North), Bits(Direction.West));
                AssertQuarters(shape, DualGridQuarter.InnerPostN, DualGridQuarter.EdgeN, DualGridQuarter.PostE, DualGridQuarter.InnerPostNE);
                AssertCaps(shape, (2, true), (3, false));
            }
            finally
            {
                Object.DestroyImmediate(glass);
                Object.DestroyImmediate(piece);
            }
        }

        [Test]
        public void GlassPanel_OtherWallsCapThemselvesAgainstIt_ThePanelDoesNot()
        {
            DualGridWallKit framedGlass = GlassKit(out Mesh piece);
            DualGridWallKit steel = ScriptableObject.CreateInstance<DualGridWallKit>();
            DualGridWallKit panel = ScriptableObject.CreateInstance<DualGridWallKit>();
            try
            {
                foreach (DualGridQuarter quarter in new DualGridQuarter[]
                         {
                             DualGridQuarter.Outer, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.Inner,
                             DualGridQuarter.Fill, DualGridQuarter.CapE, DualGridQuarter.CapN,
                         })
                {
                    steel.EditorSet(quarter, piece, null);
                    panel.EditorSet(quarter, piece, null);
                }

                panel.EditorSetClear(true);

                // Steel's and framed glass's open ends would show through the panel (owner, 2026-12-03: framed glass's
                // post left its end open); the panel is the glass.
                Assert.IsTrue(DualGridWallKit.CapsAgainst(steel, panel));
                Assert.IsTrue(DualGridWallKit.CapsAgainst(framedGlass, panel));
                Assert.IsFalse(DualGridWallKit.CapsAgainst(panel, steel));
                Assert.IsFalse(DualGridWallKit.CapsAgainst(steel, framedGlass));
                Assert.IsFalse(DualGridWallKit.CapsAgainst(panel, panel));

                // A steel run going east into a panel: it keeps its straight pieces and caps the east side.
                uint intoPanel = DualGridWallMeshes.ShapeOf(steel, Bits(Direction.West, Direction.East),
                    Bits(Direction.East), Bits(Direction.East));
                AssertQuarters(intoPanel, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN);
                AssertCaps(intoPanel, (0, true), (1, false));

                // Framed glass going east into a panel ends as at an airlock: solid steel under the cap, the glass
                // stopping at the tile's middle.
                uint glassIntoPanel = DualGridWallMeshes.ShapeOf(framedGlass, Bits(Direction.West, Direction.East),
                    Bits(Direction.East), Bits(Direction.East));
                AssertQuarters(glassIntoPanel, DualGridQuarter.EndE, DualGridQuarter.EndN, DualGridQuarter.StopE, DualGridQuarter.StopN);
                AssertCaps(glassIntoPanel, (0, true), (1, false));
            }
            finally
            {
                Object.DestroyImmediate(framedGlass);
                Object.DestroyImmediate(steel);
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(piece);
            }
        }

        [Test]
        public void TileFrame_IsThePieceWhoseArmsTurnOntoTheJoinedSides()
        {
            (Direction[] Sides, DualGridTilePiece Piece, int Turns)[] cases =
            {
                (new[] { Direction.West, Direction.East }, DualGridTilePiece.Straight, 0),
                (new[] { Direction.North, Direction.South }, DualGridTilePiece.Straight, 1),
                (new[] { Direction.North, Direction.East }, DualGridTilePiece.Corner, 0),
                (new[] { Direction.East, Direction.South }, DualGridTilePiece.Corner, 1),
                (new[] { Direction.South, Direction.West }, DualGridTilePiece.Corner, 2),
                (new[] { Direction.West, Direction.North }, DualGridTilePiece.Corner, 3),
                // A corner of a filled block: its diagonal is a wall too.
                (new[] { Direction.North, Direction.East, Direction.NorthEast }, DualGridTilePiece.Corner, 0),
                (new[] { Direction.West, Direction.North, Direction.East }, DualGridTilePiece.Junction, 0),
                (new[] { Direction.North, Direction.East, Direction.South }, DualGridTilePiece.Junction, 1),
                (new[] { Direction.East, Direction.South, Direction.West }, DualGridTilePiece.Junction, 2),
                (new[] { Direction.South, Direction.West, Direction.North }, DualGridTilePiece.Junction, 3),
                (new[] { Direction.North, Direction.East, Direction.South, Direction.West }, DualGridTilePiece.Cross, 0),
                // A run's end draws the straight piece along its run.
                (new[] { Direction.West }, DualGridTilePiece.Straight, 0),
                (new[] { Direction.South }, DualGridTilePiece.Straight, 1),
            };

            foreach ((Direction[] sides, DualGridTilePiece piece, int expectedTurns) in cases)
            {
                string name = string.Join("+", sides);
                uint shape = DualGridWallMeshes.ShapeOf(null, Bits(sides), None, None);
                Assert.AreEqual(piece, DualGridWallMeshes.TileFrameOf(shape, out int turns), name);
                Assert.AreEqual(expectedTurns, turns, name);
            }
        }

        [TestCase(true, 0)]
        [TestCase(false, 1)]
        public void TileFrame_LoneWall_IsTheStraightPieceAlongItsFacing(bool eastWest, int expectedTurns)
        {
            uint shape = DualGridWallMeshes.ShapeOf(null, None, None, None, eastWest);

            Assert.AreEqual(DualGridTilePiece.Straight, DualGridWallMeshes.TileFrameOf(shape, out int turns));
            Assert.AreEqual(expectedTurns, turns);
        }

        [Test]
        public void KitWithTileFrames_DrawsOneTurnedPieceAsItsFrame_AndItsQuartersAsTheGlass()
        {
            DualGridWallKit kit = ScriptableObject.CreateInstance<DualGridWallKit>();
            Mesh glass = Triangle(new Vector3(0.1f, 0f, 0.1f));
            Mesh straight = Triangle(new Vector3(0.4f, 0f, 0f));
            Mesh corner = Triangle(new Vector3(0.3f, 0f, 0.3f));
            Mesh endFrame = null;
            Mesh endPane = null;
            Mesh cornerFrame = null;
            Mesh framed = null;
            try
            {
                foreach (DualGridQuarter quarter in new[]
                         {
                             DualGridQuarter.Outer, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.Inner,
                             DualGridQuarter.Fill, DualGridQuarter.CapE, DualGridQuarter.CapN,
                         })
                    kit.EditorSet(quarter, null, glass);

                kit.EditorSetTileFrame(DualGridTilePiece.Straight, straight);
                kit.EditorSetTileFrame(DualGridTilePiece.Corner, corner);
                Assert.IsTrue(kit.HasTileFrames);

                // A run coming from the south ends here: its glass still caps the open end, though no quarter has a frame.
                uint end = DualGridWallMeshes.ShapeOf(kit, Bits(Direction.South), None, None);
                AssertCaps(end, (0, false), (3, true));

                // The frame is the straight piece alone, turned a quarter clockwise: its east point now faces south.
                endFrame = DualGridWallMeshes.Build(kit, end, false);
                Assert.AreEqual(straight.vertexCount, endFrame.vertexCount);
                Assert.That(Vector3.Distance(new Vector3(0f, 0f, -0.4f), endFrame.vertices[0]), Is.LessThan(1e-5f));

                // The glass is the four quarters and the two caps.
                endPane = DualGridWallMeshes.Build(kit, end, true);
                Assert.AreEqual(6 * glass.vertexCount, endPane.vertexCount);

                // Quarters with frames draw them over the whole-tile piece, as the shuttle window does over its floor.
                foreach (DualGridQuarter quarter in new[] { DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.CapE, DualGridQuarter.CapN })
                    kit.EditorSet(quarter, glass, glass);

                framed = DualGridWallMeshes.Build(kit, end, false);
                Assert.AreEqual(straight.vertexCount + endPane.vertexCount, framed.vertexCount);
                foreach (DualGridQuarter quarter in new[] { DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.CapE, DualGridQuarter.CapN })
                    kit.EditorSet(quarter, null, glass);

                // An L joining south and west: the corner piece turned half a turn.
                cornerFrame = DualGridWallMeshes.Build(kit, DualGridWallMeshes.ShapeOf(kit, Bits(Direction.South, Direction.West), None, None), false);
                Assert.That(Vector3.Distance(new Vector3(-0.3f, 0f, -0.3f), cornerFrame.vertices[0]), Is.LessThan(1e-5f));
            }
            finally
            {
                Object.DestroyImmediate(kit);
                foreach (Mesh mesh in new[] { glass, straight, corner, endFrame, endPane, cornerFrame, framed })
                {
                    if (mesh != null)
                        Object.DestroyImmediate(mesh);
                }
            }
        }

        // Guards: a shuttle window ends at a door in an end piece of its own, and keeps its own flat end elsewhere (owner, 2026-12-24)
        [Test]
        public void ShuttleWindow_TakesItsDoorEndAtDoorsOnly()
        {
            DualGridWallKit window = LoadKit("DualGridShuttleWindow");
            Assert.IsTrue(window.HasDoorCaps);

            byte run = Bits(Direction.West, Direction.East);
            uint atDoor = DualGridWallMeshes.ShapeOf(window, run, None, Bits(Direction.East));
            uint freeEnd = DualGridWallMeshes.ShapeOf(window, Bits(Direction.West), None, None);
            Assert.IsTrue(DualGridQuarterPicker.IsDoorCapEast(atDoor, 0));
            Assert.IsTrue(DualGridQuarterPicker.IsDoorCapNorth(atDoor, 1));
            Assert.IsFalse(DualGridQuarterPicker.IsDoorCapEast(freeEnd, 0));
            Assert.IsTrue(DualGridQuarterPicker.HasCapEast(freeEnd, 0));
        }

        // Guards: only the shuttle's own walls and windows are hull, so station walls never join it (owner, 2026-12-24)
        [TestCase("DualGridShuttleWall", true)]
        [TestCase("DualGridShuttleWindow", true)]
        [TestCase("DualGridShuttleWindowGrille", true)]
        [TestCase("DualGridSteelWall", false)]
        [TestCase("DualGridGlassPanelWindow", false)]
        [TestCase("SteelGirder", false)]
        public void Hull_IsTheShuttlesWallsAndWindows(string wall, bool hull) => Assert.AreEqual(hull, ShuttleHullRules.IsHull(wall));

        // Guards: a hull run is straight on its space side and keeps the usual face inside (owner, 2026-12-24)
        [Test]
        public void Outside_IsTheSideFacingSpace()
        {
            byte run = Bits(Direction.East, Direction.West);
            byte northSide = Bits(Direction.NorthWest, Direction.North, Direction.NorthEast);
            Assert.AreEqual(0b1001, DualGridOutside.Corners(run, northSide, false), "north-east and north-west corners");
            Assert.AreEqual(0, DualGridOutside.Corners(run, None, false));

            // A hull corner joining south and west: outside round its north-east, inside where it wraps the room.
            byte corner = Bits(Direction.South, Direction.West);
            byte around = (byte)~Bits(Direction.South, Direction.West, Direction.SouthWest);
            Assert.AreEqual(0b1011, DualGridOutside.Corners(corner, around, false));
        }

        private static DualGridWallKit LoadKit(string kind) =>
            UnityEditor.AssetDatabase.LoadAssetAtPath<DualGridWallKit>($"Assets/Content/Data/TileMap/DualGridWallKits/{kind}Kit.asset");

        /// <summary>A one-triangle mesh whose first point is <paramref name="corner"/>.</summary>
        private static Mesh Triangle(Vector3 corner) =>
            new()
            {
                vertices = new[] { corner, corner + Vector3.up, corner + (Vector3.forward * 0.01f) },
                triangles = new[] { 0, 1, 2 },
            };

        /// <summary>A kit with every piece the glass kit has.</summary>
        private static DualGridWallKit GlassKit(out Mesh piece)
        {
            DualGridWallKit glass = ScriptableObject.CreateInstance<DualGridWallKit>();
            piece = new Mesh();
            foreach (DualGridQuarter quarter in new DualGridQuarter[]
                     {
                         DualGridQuarter.Outer, DualGridQuarter.EdgeE, DualGridQuarter.EdgeN, DualGridQuarter.Inner,
                         DualGridQuarter.Fill, DualGridQuarter.CapE, DualGridQuarter.CapN, DualGridQuarter.EndE,
                         DualGridQuarter.EndN, DualGridQuarter.PostE, DualGridQuarter.PostN, DualGridQuarter.StopE,
                         DualGridQuarter.StopN, DualGridQuarter.InnerPostE, DualGridQuarter.InnerPostN, DualGridQuarter.InnerPostNE,
                     })
                glass.EditorSet(quarter, piece, null);

            return glass;
        }

        private static void AssertQuarters(uint shape, params DualGridQuarter[] corners)
        {
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
                Assert.AreEqual(corners[corner], DualGridQuarterPicker.At(shape, corner), $"corner {corner}");
        }

        /// <summary>Asserts the caps <paramref name="shape"/> has: (corner, east or north), and none else.</summary>
        private static void AssertCaps(uint shape, params (int Corner, bool East)[] caps)
        {
            for (int corner = 0; corner < DualGridQuarterPicker.Corners; corner++)
            {
                Assert.AreEqual(System.Array.IndexOf(caps, (corner, true)) >= 0, DualGridQuarterPicker.HasCapEast(shape, corner), $"corner {corner} east cap");
                Assert.AreEqual(System.Array.IndexOf(caps, (corner, false)) >= 0, DualGridQuarterPicker.HasCapNorth(shape, corner), $"corner {corner} north cap");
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
                Assert.AreSame(face, kit.PanelOf(DualGridPanelStyle.Steel, DualGridQuarter.StopE).North);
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

        // Guards: girders are as tall as the walls they join, drawn and solid, though their meshes are the taller classic ones
        [TestCase("SteelGirder")]
        [TestCase("SteelGirderPlated")]
        [TestCase("SteelGirderUnbolted")]
        public void Girders_AreWallHeight(string prefab)
        {
            const float wallHeight = 2f;
            GameObject girder = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Content/WorldObjects/Structures/Walls/{prefab}.prefab"));
            try
            {
                foreach (MeshRenderer shape in girder.GetComponentsInChildren<MeshRenderer>())
                    Assert.That(shape.bounds.max.y, Is.EqualTo(wallHeight).Within(0.06f), shape.name);

                BoxCollider box = girder.GetComponent<BoxCollider>();
                Assert.That(box.center.y + (box.size.y * 0.5f), Is.EqualTo(wallHeight).Within(0.06f), "collider");
                Assert.IsFalse(girder.TryGetComponent(out ClassicWallHeight _), "the classic walls setting would squash it again");
            }
            finally
            {
                Object.DestroyImmediate(girder);
            }
        }

        // Guards: a tagged map builds the dual-grid counterpart of a classic wall, and nothing else changes
        [TestCase("SteelWall", true, "DualGridSteelWall")]
        [TestCase("SteelWindow", true, "DualGridSteelWindow")]
        [TestCase("SteelWallReinforced", true, "DualGridSteelWallReinforced")]
        [TestCase("SteelWindowReinforced", true, "DualGridSteelWindowReinforced")]
        [TestCase("SteelWall", false, "SteelWall")]
        [TestCase("SteelGirderPlated", true, "SteelGirderPlated")]
        [TestCase(null, true, null)]
        public void ForMap_SwapsClassicWallsOnTaggedMaps(string asset, bool experimentalMap, string expected)
        {
            Assert.AreEqual(expected, ExperimentalWallRules.ForMap(asset, experimentalMap));
        }

        // Guards: each dual-grid wall answers to the classic wall it replaces; the glass panel has none
        [TestCase("DualGridSteelWall", "SteelWall")]
        [TestCase("DualGridSteelWindow", "SteelWindow")]
        [TestCase("DualGridSteelWallReinforced", "SteelWallReinforced")]
        [TestCase("DualGridSteelWindowReinforced", "SteelWindowReinforced")]
        [TestCase(GlassPanelRules.GlassPanel, GlassPanelRules.GlassPanel)]
        [TestCase("SteelWall", "SteelWall")]
        public void ClassicFor_UndoesForMap(string asset, string expected)
        {
            Assert.AreEqual(expected, ExperimentalWallRules.ClassicFor(asset));
        }
    }
}
