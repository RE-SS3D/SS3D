using EditorTests;
using NUnit.Framework;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using SS3D.Systems.Tile.SpawnPoints;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Saved tile groups: the quarter turn every part of one goes through, saving and placing one, the wall two rooms
    /// share, and what empty tiles do to what they land on. Moving a selection lands the same way.
    /// </summary>
    public sealed class TileGroupTests
    {
        private readonly List<GameObject> _instantiated = new();
        private readonly Dictionary<string, GenericObjectSo> _assets = new();
        private TileMapTestUtilities.MapContext _map;
        private MapEditorCommandService _service;
        private SpawnPointRegistry _spawns;

        [SetUp]
        public void SetUp()
        {
            _map = TileMapTestUtilities.CreateContext(_instantiated);
            _spawns = new SpawnPointRegistry();
            _service = new MapEditorCommandService();
            _service.Bind(_map.Map, loader: null, _map.Construction, spawnPoints: _spawns, gasMarkers: new GasMarkerRegistry());
            _service.Context.AssetResolver = name => _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;

            Asset("Plenum", TileLayer.Plenum, TileObjectGenericType.Floor);
            Asset("Floor", TileLayer.Turf, TileObjectGenericType.Floor);
            Asset("Wall", TileLayer.Turf, TileObjectGenericType.Wall);
            Asset("Door", TileLayer.Turf, TileObjectGenericType.Door);
            Asset("Mount", TileLayer.WallMountHigh, TileObjectGenericType.None);
            Asset("Bed", TileLayer.FurnitureBase, TileObjectGenericType.None).height = 2;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _instantiated.Count - 1; i >= 0; i--)
            {
                if (_instantiated[i] != null)
                    Object.DestroyImmediate(_instantiated[i]);
            }

            _instantiated.Clear();
            _assets.Clear();
        }

        [Test]
        public void ATurn_GoesClockwiseAroundTheGrabbedCell()
        {
            GridTurn turn = new(new Vector2Int(2, 2), new Vector2Int(10, 10), 1);

            Assert.AreEqual(new Vector2Int(10, 10), turn.Cell(new Vector2Int(2, 2)));
            Assert.AreEqual(new Vector2Int(11, 10), turn.Cell(new Vector2Int(2, 3)), "north of it is now east of it");
            Assert.AreEqual(Direction.East, turn.Facing(Direction.North));
            Assert.AreEqual(Direction.North, turn.Facing(Direction.West));
            Assert.That(Vector3.Distance(new Vector3(10.25f, 0.5f, 10f), turn.Position(new Vector3(2f, 0.5f, 2.25f))), Is.LessThan(1e-4f));
        }

        [Test]
        public void FourTurns_ChangeNothing()
        {
            Assert.IsTrue(new GridTurn(Vector2Int.zero, Vector2Int.zero, 4).IsIdentity);

            GridTurn quarter = new(Vector2Int.zero, Vector2Int.zero, 1);
            ushort paint = FloorPaint.Set(FloorPaint.Set(0, 0, 1), 3, 2);
            ushort turned = paint;
            Vector2Int cell = new(3, -5);
            for (int i = 0; i < 4; i++)
            {
                turned = quarter.Paint(turned);
                cell = quarter.Cell(cell);
            }

            Assert.AreEqual(paint, turned);
            Assert.AreEqual(new Vector2Int(3, -5), cell);
        }

        [Test]
        public void AFootprint_TurnsOntoTheCellsItsObjectCoversOnceTurned()
        {
            TileObjectSo bed = (TileObjectSo)_assets["Bed"];
            for (int quarters = 0; quarters < 4; quarters++)
            {
                GridTurn turn = new(Vector2Int.zero, Vector2Int.zero, quarters);
                CollectionAssert.AreEquivalent(
                    bed.GetGridOffsetList(Direction.North).Select(turn.Cell),
                    bed.GetGridOffsetList(turn.Facing(Direction.North)));
            }
        }

        [Test]
        public void WallPanels_TurnWithTheWall_AndASharedWallKeepsBothSides()
        {
            uint north = WallPanelSides.With(0, 0b0001, WallPanelKind.Wood);
            uint west = WallPanelSides.With(0, 0b1000, WallPanelKind.Metal);

            Assert.AreEqual(WallPanelKind.Wood, WallPanelSides.KindOn(WallPanelSides.Turn(north, 1), 1));
            Assert.AreEqual(WallPanelKind.Metal, WallPanelSides.KindOn(WallPanelSides.Turn(west, 1), 0));
            Assert.AreEqual(north, WallPanelSides.Turn(north, 0));
            Assert.AreEqual(north | west, WallPanelSides.Merge(north, west));
        }

        [Test]
        public void ASavedGroup_IsBuiltTurned_AndUndoTakesItOff()
        {
            Place("Plenum", 0, 0);
            Place("Floor", 0, 0);
            Place("Plenum", 0, 1);
            Place("Wall", 0, 1);
            Place("Mount", 0, 1, Direction.South);
            Assert.IsTrue(_spawns.TryPlace(SpawnPointRecord.ForJob("Assistant", Vector3.zero, Direction.North)));
            TileGroup group = Capture(Cells(0, 0, 1, 2));
            Assert.AreEqual(new Vector2Int(1, 2), group.size);

            // The pivot of a 1 × 2 group is its north cell; a clockwise turn takes the south cell to its west.
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Room", group, new Vector3(20f, 0f, 20f), 1, false)));
            Assert.AreEqual("Wall", NameAt(TileLayer.Turf, 20, 20));
            Assert.AreEqual("Mount", NameAt(TileLayer.WallMountHigh, 20, 20, Direction.West));
            Assert.AreEqual("Floor", NameAt(TileLayer.Turf, 19, 20));
            Assert.IsTrue(_spawns.TryGetAt(new Vector3(19f, 0f, 20f), out SpawnPointRecord spawn));
            Assert.AreEqual(Direction.East, spawn.Direction);
            Assert.AreEqual("Wall", NameAt(TileLayer.Turf, 0, 1), "the room it was saved from stays");

            Assert.IsTrue(_service.Undo());
            Assert.IsNull(NameAt(TileLayer.Plenum, 20, 20));
            Assert.IsNull(NameAt(TileLayer.Turf, 19, 20));
            Assert.IsFalse(_spawns.HasAt(new Vector3(19f, 0f, 20f)));
        }

        [Test]
        public void AWallLandingOnAWall_LeavesOneWall_WithTheOtherRoomsMount()
        {
            Place("Plenum", 0, 0);
            Place("Wall", 0, 0);
            TileGroup group = Capture(Cells(0, 0, 1, 1));
            Place("Plenum", 10, 10);
            Place("Wall", 10, 10);
            Place("Mount", 10, 10, Direction.North);
            PlacedTileObject before = At(TileLayer.Turf, 10, 10);

            _service.Execute(new PlaceTileGroupCommand("Wall", group, new Vector3(10f, 0f, 10f), 1, false));

            Assert.AreSame(before, At(TileLayer.Turf, 10, 10), "the same wall is not built again");
            Assert.AreEqual("Mount", NameAt(TileLayer.WallMountHigh, 10, 10, Direction.North));
        }

        [Test]
        public void ADoorLandingOnAWall_TakesItsPlace_AndUndoBringsTheWallBack()
        {
            Place("Plenum", 0, 0);
            Place("Door", 0, 0);
            TileGroup group = Capture(Cells(0, 0, 1, 1));
            Place("Plenum", 10, 10);
            Place("Wall", 10, 10);
            Place("Mount", 10, 10, Direction.North);

            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Door", group, new Vector3(10f, 0f, 10f), 0, false)));
            Assert.AreEqual("Door", NameAt(TileLayer.Turf, 10, 10));

            Assert.IsTrue(_service.Undo());
            Assert.AreEqual("Wall", NameAt(TileLayer.Turf, 10, 10));
            Assert.AreEqual("Mount", NameAt(TileLayer.WallMountHigh, 10, 10, Direction.North));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyTilesOfAGroup_ClearWhatTheyLandOn_UnlessToldToKeepIt(bool keep)
        {
            Place("Plenum", 0, 0);
            TileGroup group = Capture(Cells(0, 0, 2, 1));
            Place("Plenum", 11, 10);
            Place("Floor", 11, 10);

            // The pivot of a 2 × 1 group is its east cell, the empty one.
            Assert.IsTrue(_service.Execute(new PlaceTileGroupCommand("Half", group, new Vector3(11f, 0f, 10f), 0, keep)));
            Assert.AreEqual("Plenum", NameAt(TileLayer.Plenum, 10, 10));
            Assert.AreEqual(keep ? "Floor" : null, NameAt(TileLayer.Turf, 11, 10));

            Assert.IsTrue(_service.Undo());
            Assert.AreEqual("Floor", NameAt(TileLayer.Turf, 11, 10));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EmptyTilesOfAMove_ClearWhatTheyLandOn_UnlessToldToKeepIt(bool keep)
        {
            Place("Plenum", 0, 0);
            Place("Plenum", 1, 5);
            Vector3[] cells = { Vector3.zero, Vector3.right };

            Assert.IsTrue(_service.Execute(new MoveCellsCommand(cells, Vector3.zero, new Vector3(0f, 0f, 5f), 0, keep)));
            Assert.AreEqual("Plenum", NameAt(TileLayer.Plenum, 0, 5));
            Assert.AreEqual(keep ? "Plenum" : null, NameAt(TileLayer.Plenum, 1, 5));
        }

        [Test]
        public void AMoveMayTurnInPlace_AndUndoTurnsItBack()
        {
            Place("Plenum", 0, 0);
            Place("Floor", 0, 0);
            Place("Plenum", 0, 1);
            Vector3[] cells = { Vector3.zero, Vector3.forward };

            Assert.IsTrue(_service.Execute(new MoveCellsCommand(cells, Vector3.zero, Vector3.zero, 1)));
            Assert.AreEqual("Floor", NameAt(TileLayer.Turf, 0, 0));
            Assert.AreEqual("Plenum", NameAt(TileLayer.Plenum, 1, 0));
            Assert.IsNull(NameAt(TileLayer.Plenum, 0, 1));

            Assert.IsTrue(_service.Undo());
            Assert.AreEqual("Plenum", NameAt(TileLayer.Plenum, 0, 1));
            Assert.IsNull(NameAt(TileLayer.Plenum, 1, 0));
        }

        [Test]
        public void AGroupOfOpenSpace_IsNotSaved()
        {
            Assert.IsNull(TileGroupCapture.Capture(_service.Context, Cells(0, 0, 3, 3), "Nothing", out string refusal));
            Assert.IsNotEmpty(refusal);
        }

        [TestCase("Med bay", "Med bay")]
        [TestCase("  ../../Maps/box  ", "Mapsbox")]
        [TestCase("a:b*c", "abc")]
        [TestCase("..", null)]
        [TestCase("", null)]
        public void AName_CannotLeaveTheFolder(string name, string expected) =>
            Assert.AreEqual(expected, TileGroupStore.CleanName(name));

        [Test]
        public void PlacingAGroup_IsAnEditClientsSend_ButNotSandboxPlayers()
        {
            Assert.IsTrue(MapEditorCommandFactory.IsClientKind(MapEditorCommandKind.PlaceTileGroup));
            Assert.IsTrue(MapEditorSandboxRules.IsDenied(new MapEditorCommandDto { Kind = MapEditorCommandKind.PlaceTileGroup }));
        }

        private static List<Vector2Int> Cells(int x, int y, int width, int height)
        {
            List<Vector2Int> cells = new();
            for (int column = 0; column < width; column++)
            {
                for (int row = 0; row < height; row++)
                    cells.Add(new Vector2Int(x + column, y + row));
            }

            return cells;
        }

        private TileGroup Capture(List<Vector2Int> cells)
        {
            TileGroup group = TileGroupCapture.Capture(_service.Context, cells, "Group", out string refusal);
            Assert.IsNotNull(group, refusal);

            // As it comes back from its file.
            return JsonUtility.FromJson<TileGroup>(JsonUtility.ToJson(group));
        }

        private TileObjectSo Asset(string name, TileLayer layer, TileObjectGenericType type)
        {
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(layer, name);
            tile.genericType = type;
            _assets[name] = tile;
            return tile;
        }

        private void Place(string name, int x, int y, Direction direction = Direction.North) =>
            Assert.IsTrue(_map.Construction.TryPlaceTile((TileObjectSo)_assets[name], new Vector3(x, 0f, y), direction,
                replaceExisting: false, skipBuildCheck: true).Success, $"{name} at {x}, {y}");

        private PlacedTileObject At(TileLayer layer, int x, int y, Direction direction = Direction.North) =>
            _map.Map.TryGetTileLocation(layer, new Vector3(x, 0f, y), out ITileLocation location)
            && location.TryGetPlacedObject(out PlacedTileObject placed, direction)
                ? placed
                : null;

        private string NameAt(TileLayer layer, int x, int y, Direction direction = Direction.North)
        {
            PlacedTileObject placed = At(layer, x, y, direction);
            return placed != null ? placed.NameString : null;
        }
    }
}
