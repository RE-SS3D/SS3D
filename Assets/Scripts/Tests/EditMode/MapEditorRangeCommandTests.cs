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
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The select tool's move (<see cref="MoveCellsCommand"/>): what it carries (decals and paint, spawn points, gas
    /// markers, rooms), that one undo puts every cell back exactly as it was, and what a client may ask the server for.
    /// </summary>
    public sealed class MapEditorRangeCommandTests
    {
        private static readonly Vector3 From = new(5f, 0f, 5f);
        private static readonly Vector3 To = new(6f, 0f, 5f);

        private readonly List<GameObject> _instantiated = new();
        private readonly Dictionary<string, GenericObjectSo> _assets = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _instantiated.Count - 1; i >= 0; i--)
            {
                if (_instantiated[i] != null)
                    UnityEngine.Object.DestroyImmediate(_instantiated[i]);
            }

            _instantiated.Clear();
            _assets.Clear();
        }

        [Test]
        public void MoveCells_Undo_LeavesNoCopyOfDecalsOrPaintAtTheDestination()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            Assert.IsTrue(map.Map.TrySetFloorDecal(From, 3));
            Assert.IsTrue(map.Map.TrySetFloorPaint(From, 5));
            MapEditorCommandService service = CreateService(map, out _, out _);

            Assert.IsTrue(service.Execute(Move()));
            AssertDecor(map, To, 3, 5);
            AssertDecor(map, From, 0, 0);

            Assert.IsTrue(service.Undo());
            AssertDecor(map, From, 3, 5);
            AssertDecor(map, To, 0, 0);

            Assert.IsTrue(service.Redo());
            AssertDecor(map, To, 3, 5);
            AssertDecor(map, From, 0, 0);
        }

        [Test]
        public void MoveCells_Undo_GivesALandingCellItsOwnDecorBack()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            TileMapTestUtilities.PlacePlenum(map, To);
            Assert.IsTrue(map.Map.TrySetFloorDecal(From, 3));
            Assert.IsTrue(map.Map.TrySetFloorDecal(To, 9));
            Assert.IsTrue(map.Map.TrySetFloorPaint(To, 4));
            MapEditorCommandService service = CreateService(map, out _, out _);

            Assert.IsTrue(service.Execute(Move()));
            AssertDecor(map, To, 3, 0);

            Assert.IsTrue(service.Undo());
            AssertDecor(map, From, 3, 0);
            AssertDecor(map, To, 9, 4);
        }

        [Test]
        public void MoveCells_CarriesSpawnPointsAndGasMarkers_AndUndoPutsBothCellsBack()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            MapEditorCommandService service = CreateService(map, out SpawnPointRegistry spawns, out GasMarkerRegistry gas);
            Assert.IsTrue(spawns.TryPlace(SpawnPointRecord.ForJob("Assistant", From, Direction.North)));
            Assert.IsTrue(spawns.TryPlace(SpawnPointRecord.ForJob("Janitor", To, Direction.North)));
            Assert.IsTrue(gas.TryPlace(Marker(From, GasMarkerKind.Source)));

            Assert.IsTrue(service.Execute(Move()));
            Assert.AreEqual(1, spawns.Count, "the one that stood on the landing cell is replaced");
            Assert.IsTrue(spawns.TryGetAt(To, out SpawnPointRecord landed));
            Assert.AreEqual("Assistant", landed.JobName);
            Assert.IsFalse(spawns.HasAt(From));
            Assert.IsTrue(gas.HasAt(To));
            Assert.IsFalse(gas.HasAt(From));

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(spawns.TryGetAt(From, out SpawnPointRecord home));
            Assert.AreEqual("Assistant", home.JobName);
            Assert.IsTrue(spawns.TryGetAt(To, out SpawnPointRecord replaced));
            Assert.AreEqual("Janitor", replaced.JobName);
            Assert.IsTrue(gas.HasAt(From));
            Assert.IsFalse(gas.HasAt(To));
        }

        [Test]
        public void MoveCells_OfAnEmptyCellOntoAMarker_IsAnUndoStepThatBringsTheMarkerBack()
        {
            // Nothing stands on the moved cell, so nothing lands: the only change is the marker it wipes at the destination.
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            MapEditorCommandService service = CreateService(map, out SpawnPointRegistry spawns, out GasMarkerRegistry gas);
            Assert.IsTrue(spawns.TryPlace(SpawnPointRecord.ForJob("Janitor", To, Direction.North)));
            Assert.IsTrue(gas.TryPlace(Marker(To, GasMarkerKind.Source)));

            Assert.IsTrue(service.Execute(Move()), "wiping a marker is an edit, so it is one undo step");
            Assert.IsFalse(spawns.HasAt(To));
            Assert.IsFalse(gas.HasAt(To));

            Assert.IsTrue(service.Undo());
            Assert.IsTrue(spawns.HasAt(To));
            Assert.IsTrue(gas.HasAt(To));
        }

        [Test]
        public void MoveCells_ForASandboxBuilder_LeavesTheSpawnPointsWhereTheyAre()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            MapEditorCommandService service = CreateService(map, out SpawnPointRegistry spawns, out _);
            Assert.IsTrue(spawns.TryPlace(SpawnPointRecord.ForJob("Assistant", From, Direction.North)));
            Assert.IsTrue(spawns.TryPlace(SpawnPointRecord.ForJob("Janitor", To, Direction.North)));
            MoveCellsCommand move = Move();
            move.MovesSpawnPoints = false;

            Assert.IsTrue(service.Execute(move));
            Assert.AreEqual(2, spawns.Count);
            Assert.AreEqual("Assistant", spawns.TryGetAt(From, out SpawnPointRecord home) ? home.JobName : null);
            Assert.AreEqual("Janitor", spawns.TryGetAt(To, out SpawnPointRecord kept) ? kept.JobName : null);

            Assert.IsTrue(service.Undo());
            Assert.AreEqual(2, spawns.Count);
        }

        [Test]
        public void MoveCells_CarriesTheRoomsOfAnAuthoredMap_AndUndoTakesThemBack()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            MapEditorCommandService service = CreateService(map, out _, out _);
            FakeRooms rooms = new() { IsAuthored = true };
            rooms.Rooms[new Vector2Int(5, 5)] = 7;
            service.Context.Rooms = rooms;

            Assert.IsTrue(service.Execute(Move()));
            Assert.AreEqual(1, rooms.Assigns);
            Assert.AreEqual(7, rooms.Last[new Vector2Int(6, 5)], "the room lands with the cell");
            Assert.AreEqual(0, rooms.Last[new Vector2Int(5, 5)], "and leaves nothing behind");

            Assert.IsTrue(service.Undo());
            Assert.AreEqual(1, rooms.Undone);
        }

        [Test]
        public void MoveCells_LeavesRoomsAloneWhereTheyFollowTheWalls()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(map, From);
            MapEditorCommandService service = CreateService(map, out _, out _);
            FakeRooms rooms = new() { IsAuthored = false };
            service.Context.Rooms = rooms;

            Assert.IsTrue(service.Execute(Move()));
            Assert.AreEqual(0, rooms.Assigns);
        }

        [Test]
        public void ClientKinds_AreOnlyTheEditsAClientSends()
        {
            foreach (MapEditorCommandKind kind in Enum.GetValues(typeof(MapEditorCommandKind)))
            {
                bool madeHere = kind is MapEditorCommandKind.MoveItem or MapEditorCommandKind.Compound
                    or MapEditorCommandKind.SetObjectSetup;
                Assert.AreEqual(!madeHere, MapEditorCommandFactory.IsClientKind(kind), kind.ToString());
            }

            Assert.IsFalse(MapEditorCommandFactory.IsClientKind((MapEditorCommandKind)99), "an undefined number");
            Assert.IsFalse(MapEditorCommandFactory.IsClientKind((MapEditorCommandKind)(-1)));
        }

        [Test]
        public void FromDto_RefusesAKindNoClientSends_RatherThanPlacingATileFromIt()
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            MapEditorCommandService service = CreateService(map, out _, out _);

            Assert.Throws<ArgumentOutOfRangeException>(() => MapEditorCommandFactory.FromDto(
                new MapEditorCommandDto { Kind = (MapEditorCommandKind)99, Yaw = float.NaN }, service.Context));
            Assert.Throws<ArgumentOutOfRangeException>(() => MapEditorCommandFactory.FromDto(
                new MapEditorCommandDto { Kind = MapEditorCommandKind.MoveItem }, service.Context));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(90f)]
        public void APlaceOfATileThatMayNotTurn_IsBuiltSquare_WhoeverSentIt(float sent)
        {
            TileMapTestUtilities.MapContext map = TileMapTestUtilities.CreateContext(_instantiated);
            MapEditorCommandService service = CreateService(map, out _, out _);
            TileObjectSo wall = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "SquareWall");
            _assets[wall.NameString] = wall;

            IMapEditorCommand command = MapEditorCommandFactory.FromDto(new MapEditorCommandDto
            {
                Kind = MapEditorCommandKind.PlaceTile,
                AssetName = wall.NameString,
                Position = From,
                Yaw = sent,
            }, service.Context);

            Assert.AreEqual(0f, command.ToDto().Yaw);
        }

        [TestCase(float.NaN, 0f)]
        [TestCase(float.NegativeInfinity, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(30.04f, 30f)]
        [TestCase(90f, 45f)]
        [TestCase(200f, -45f)]
        [TestCase(-120f, -45f)]
        [TestCase(725f, 5f)]
        public void ClampYaw_IsFiniteAndWithinTheTurnTheEditorAllows(float given, float expected)
        {
            Assert.AreEqual(expected, MapEditorPlacementRules.ClampYaw(given), 0.001f);
        }

        private static MoveCellsCommand Move() => new(new[] { From }, From, To);

        private static GasMarkerRecord Marker(Vector3 position, GasMarkerKind kind)
        {
            GasMarkerRecord record = GasMarkerRecord.Default(kind);
            record.Position = position;
            return record;
        }

        private static void AssertDecor(TileMapTestUtilities.MapContext map, Vector3 cell, ushort decal, ushort paint)
        {
            Assert.IsTrue(map.Map.TryGetFloorDecalId(cell, out ushort foundDecal), $"decal at {cell}");
            Assert.IsTrue(map.Map.TryGetFloorPaint(cell, out ushort foundPaint), $"paint at {cell}");
            Assert.AreEqual(decal, foundDecal, $"decal at {cell}");
            Assert.AreEqual(paint, foundPaint, $"paint at {cell}");
        }

        private MapEditorCommandService CreateService(
            TileMapTestUtilities.MapContext map, out SpawnPointRegistry spawns, out GasMarkerRegistry gas)
        {
            spawns = new SpawnPointRegistry();
            gas = new GasMarkerRegistry();
            MapEditorCommandService service = new();
            service.Bind(map.Map, loader: null, map.Construction, spawnPoints: spawns, gasMarkers: gas);
            service.Context.AssetResolver = name => _assets.TryGetValue(name, out GenericObjectSo asset) ? asset : null;
            return service;
        }

        private sealed class FakeRooms : IMapEditorRooms
        {
            public bool IsAuthored { get; set; }
            public Dictionary<Vector2Int, ushort> Rooms { get; } = new();
            public IReadOnlyDictionary<Vector2Int, ushort> Last { get; private set; }
            public int Assigns { get; private set; }
            public int Undone { get; private set; }

            public ushort RoomAt(Vector2Int cell) => Rooms.TryGetValue(cell, out ushort room) ? room : (ushort)0;

            public IRoomMembershipChange Assign(IReadOnlyDictionary<Vector2Int, ushort> rooms)
            {
                Assigns++;
                Last = rooms;
                return new Change(this);
            }

            public bool TryDescribe(ushort room, out TileGroupRoom described)
            {
                described = default;
                return false;
            }

            public IRoomMembershipChange Bring(IReadOnlyList<TileGroupRoom> rooms, IReadOnlyDictionary<Vector2Int, ushort> cells) => null;

            private sealed class Change : IRoomMembershipChange
            {
                private readonly FakeRooms _owner;

                public Change(FakeRooms owner) => _owner = owner;

                public void Undo() => _owner.Undone++;

                public void Redo() => _owner.Undone--;
            }
        }
    }
}
