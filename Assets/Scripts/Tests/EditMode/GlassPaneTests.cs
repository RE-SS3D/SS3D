using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The glass pane (<see cref="GlassPaneRules"/>, owner 2026-12-24): up to four on one open tile, each closing only its
    /// own side, cut to the panes it meets at the corners, never on a wall's tile.
    /// </summary>
    public sealed class GlassPaneTests
    {
        private const byte North = 1;
        private const byte East = 2;
        private const byte South = 4;
        private const byte West = 8;

        private static readonly Vector3 Cell = new(30, 0, 30);

        private readonly List<GameObject> _instantiated = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _instantiated.Count - 1; i >= 0; i--)
            {
                if (_instantiated[i] != null)
                    Object.DestroyImmediate(_instantiated[i]);
            }

            _instantiated.Clear();
        }

        [TestCase(North, Direction.North, GlassPanePiece.Alone)]
        [TestCase(North | South, Direction.North, GlassPanePiece.Alone)]
        [TestCase(North | East, Direction.North, GlassPanePiece.CornerRight)]
        [TestCase(North | East, Direction.East, GlassPanePiece.CornerLeft)]
        [TestCase(North | West, Direction.North, GlassPanePiece.CornerLeft)]
        [TestCase(North | West, Direction.West, GlassPanePiece.CornerRight)]
        [TestCase(North | East | South, Direction.East, GlassPanePiece.CornerBoth)]
        [TestCase(North | East | South | West, Direction.West, GlassPanePiece.CornerBoth)]
        public void PieceFor_FollowsTheNeighbouringSides(int sides, Direction side, GlassPanePiece expected)
        {
            Assert.AreEqual(expected, GlassPaneRules.PieceFor((byte)sides, side));
        }

        [Test]
        public void FourPanes_ShareATile_AndEachClosesItsOwnSide()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            byte closed = 0;
            foreach (Direction side in GlassPaneRules.Sides)
            {
                Place(context, side);
                closed |= GlassPaneRules.Edge(side);

                TileOccupancy occupancy = OccupancyAt(context, Cell);
                Assert.AreEqual(closed, occupancy.BlockedEdges, $"after {side}");
                Assert.AreEqual(closed, occupancy.PaneEdges, $"after {side}");
                Assert.IsFalse(occupancy.IsBarrier, "the tile itself stays open");
                Assert.IsFalse(occupancy.BlocksVision);
            }
        }

        [Test]
        public void ClearingOnePane_LeavesTheOthers()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            foreach (Direction side in GlassPaneRules.Sides)
                Place(context, side);

            Assert.IsTrue(context.Construction.TryClearTile(Cell, TileLayer.GlassPane, Direction.East).Success);

            Assert.AreEqual(North | South | West, OccupancyAt(context, Cell).PaneEdges);
        }

        [Test]
        public void Pane_OnAWallsTile_IsRefused()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            TileMapTestUtilities.PlaceAirtightWall(context, Cell);

            PreviewResult preview = context.Construction.TryPreviewTile(Pane(), Cell, Direction.North, replaceExisting: true);

            CollectionAssert.Contains(preview.Failures, BuildFailReason.NoPaneInWalls);
        }

        [Test]
        public void Delete_WithThePanePicked_TakesOnlyTheSideAimedAt()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            Place(context, Direction.North);
            Place(context, Direction.West);
            context.Map.TryGetTileLocations(Cell, out ITileLocation[] locations);
            List<MapEditorDeleteTarget> targets = new();

            MapEditorDeleteTargeting.Resolve(MapEditorDeleteScope.WallTurf, Direction.West, locations, targets, GlassPaneRules.AssetName);

            Assert.AreEqual(1, targets.Count);
            Assert.AreEqual(Direction.West, targets[0].Direction);

            MapEditorDeleteTargeting.Resolve(MapEditorDeleteScope.WallTurf, Direction.West, locations, targets);
            Assert.AreEqual(2, targets.Count, "with nothing picked, every pane on the tile goes");
        }

        [Test]
        public void Path_GoesRoundAPane_AndNotThroughIt()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            for (int x = 0; x < 3; x++)
            {
                for (int z = 0; z < 2; z++)
                    TileMapTestUtilities.PlacePlenum(context, Cell + new Vector3(x, 0, z));
            }

            Place(context, Direction.East);
            Vector2Int start = new(30, 30);
            Vector2Int goal = new(31, 30);
            List<Vector2Int> path = new();
            TileNavGrid grid = new(context.Map, context.Query, NavMode.Walker);

            NavResult result = new GridPathfinder().FindPath(grid, start, goal, path);

            Assert.AreEqual(NavResult.Found, result);
            CollectionAssert.AreEqual(new Vector2Int[] { new(30, 31), new(31, 31), new(31, 30) }, path);
        }

        [Test]
        public void ALocalStep_DoesNotCrossAPane_FromEitherSide()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            for (int x = 0; x < 2; x++)
            {
                for (int z = 0; z < 2; z++)
                    TileMapTestUtilities.PlacePlenum(context, Cell + new Vector3(x, 0, z));
            }

            Vector2Int here = new(30, 30);
            Vector2Int beyond = new(31, 30);
            LiveArea area = new(new TileNavGrid(context.Map, context.Query, NavMode.Walker));
            Assert.IsTrue(NpcLocalStep.CanStep(area, here, beyond), "open floor");

            Place(context, Direction.East);
            Assert.IsFalse(NpcLocalStep.CanStep(area, here, beyond));
            Assert.IsFalse(NpcLocalStep.CanStep(area, beyond, here), "nor from the far side");
            Assert.IsFalse(NpcLocalStep.CanStep(area, here, new Vector2Int(31, 31)), "nor round its end in one step");
            Assert.IsTrue(NpcLocalStep.CanStep(area, here, new Vector2Int(30, 31)), "its other sides are open");
        }

        [Test]
        public void Reach_StopsAtAPane_FromEitherSide()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            Place(context, Direction.East);
            Vector2Int here = new(30, 30);
            Vector2Int beyond = new(31, 30);
            Vector2Int corner = new(31, 31);

            Assert.IsFalse(Reaches(here, beyond));
            Assert.IsFalse(Reaches(beyond, here), "nor from the far side");
            Assert.IsTrue(Reaches(here, new Vector2Int(30, 31)), "its other sides are open");
            Assert.IsTrue(Reaches(here, corner), "one way round the corner is open");

            Place(context, Direction.North);
            Assert.IsFalse(Reaches(here, corner), "both ways are closed");
            Assert.IsFalse(Reaches(corner, here));

            bool Reaches(Vector2Int from, Vector2Int to) => TileCrossing.IsOpen(from, to, _ => false,
                (cell, beside) => TileCrossing.IsSealed(context.Query, context.Map.MapId, cell, beside));
        }

        [Test]
        public void Hit_OnABarePipeBesideAPane_TakesWhatItMeets()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            TileObjectSo pipe = TileMapTestUtilities.CreateTileSo(TileLayer.Disposal, "Pipe");
            Assert.IsTrue(context.Map.PlaceTileObject(pipe, Cell, Direction.North, true, false, false, out _));
            Place(context, Direction.East);
            TileCoord coord = context.Query.WorldToTile(Cell, context.Map.MapId);
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.GlassPane, Direction.East, out ITileOccupant pane));
            GameObject glass = ((PlacedTileObject)pane).gameObject;
            glass.SetActive(true);
            BoxCollider box = glass.AddComponent<BoxCollider>();
            box.size = new Vector3(0.1f, 2f, 1f);
            glass.transform.rotation = Quaternion.identity;
            box.center = Cell + new Vector3(0.45f, 1f, 0f) - glass.transform.position;
            Physics.SyncTransforms();

            Assert.AreEqual(TileLayer.GlassPane, LayerHit(Cell + Vector3.up, Vector3.right), "through the glass");
            Assert.AreEqual(TileLayer.Disposal, LayerHit(Cell + Vector3.up, Vector3.down), "at the floor");
            Assert.AreEqual(TileLayer.Disposal, LayerHit(default, Vector3.down), "a swing that met no surface");

            TileLayer LayerHit(Vector3 point, Vector3 along)
            {
                Assert.IsTrue(StructuralHitResolver.TryResolve(context.Query, coord, point, along, out StructuralHitTarget target));
                return target.Placed.Layer;
            }
        }

        [Test]
        public void ADamagedPane_ReportsWhatItHasLeft()
        {
            TileMapTestUtilities.MapContext context = OpenTile();
            Place(context, Direction.East);
            TileCoord coord = context.Query.WorldToTile(Cell, context.Map.MapId);
            StructuralDamageService service = new(context.Query, context.Construction);
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out float whole, out float max));
            Assert.AreEqual(max, whole);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, max * 0.3f, StructuralDamageSource.Console));

            Assert.IsTrue(service.TryGetIntegrity(coord, out StructuralIntegrityStage stage, out float remaining, out _));
            Assert.AreNotEqual(StructuralIntegrityStage.Destroyed, stage);
            Assert.That(remaining, Is.GreaterThan(0f).And.LessThan(max));
        }

        private TileMapTestUtilities.MapContext OpenTile()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            return context;
        }

        private static void Place(TileMapTestUtilities.MapContext context, Direction side)
        {
            PlaceResult result = context.Construction.TryPlaceTile(Pane(), Cell, side, replaceExisting: false);
            Assert.IsTrue(result.Success, $"Expected the {side} pane to be placed.");
        }

        /// <summary>The tile map as a creature's local step reads it in the game.</summary>
        private sealed class LiveArea : INpcArea
        {
            private readonly TileNavGrid _grid;

            public LiveArea(TileNavGrid grid) => _grid = grid;

            public bool CanStand(Vector2Int cell) => _grid.IsPassableNow(cell);

            public bool IsDoor(Vector2Int cell) => false;

            public bool IsSealed(Vector2Int cell, Vector2Int beside) => _grid.IsSealedNow(cell, beside);
        }

        private static TileObjectSo Pane()
        {
            TileObjectSo pane = TileMapTestUtilities.CreateTileSo(TileLayer.GlassPane, GlassPaneRules.AssetName);
            pane.genericType = TileObjectGenericType.None;
            return pane;
        }

        private static TileOccupancy OccupancyAt(TileMapTestUtilities.MapContext context, Vector3 cell)
        {
            Assert.IsTrue(context.Query.TryGetOccupancy(TileCoord.At(cell, TileMapRegistry.StationId), out TileOccupancy occupancy));
            return occupancy;
        }
    }
}
