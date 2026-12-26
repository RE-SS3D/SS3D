using System.Collections.Generic;
using EditorTests;
using NUnit.Framework;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>A shuttle near its dock is drawn into the exact fit, clamped and joined, unless something is built in the way.</summary>
    public sealed class GridDockingTests
    {
        private const int ShuttleId = 4;
        private const float TickSeconds = 1f / 30f;

        /// <summary>Both rooms are five wide; the shuttle's hatch is in its east wall, and so is the station's dock.</summary>
        private static readonly TileEdge Hatch = new(new TileCoord(ShuttleId, 4, 2), Direction.East);
        private static readonly TileEdge Dock = new(new TileCoord(TileMapRegistry.StationId, 4, 2), Direction.East);

        private readonly List<GameObject> _objects = new();
        private TileMapRegistry _maps;
        private TileMapTestUtilities.MapContext _station;
        private GridDocking _docking;
        private GridFrame _place;

        [SetUp]
        public void SetUp()
        {
            Transform root = new GameObject("ShuttleRoot").transform;
            _objects.Add(root.gameObject);
            _maps = new TileMapRegistry();
            TileMap station = TileMap.Create("station");
            TileMap shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(root));
            _objects.Add(station.gameObject);
            _objects.Add(shuttle.gameObject);
            var query = new TileQueryService(station, _maps);
            _station = new TileMapTestUtilities.MapContext(station, query, new ConstructionService(station, query));
            _maps.Add(station);
            _maps.Add(shuttle);
            TileMapTestUtilities.BuildWalledRoom(_station, 0, 0, 3);
            TileMapTestUtilities.BuildWalledRoom(new TileMapTestUtilities.MapContext(shuttle, query, new ConstructionService(shuttle, query)), 0, 0, 3);
            _docking = new GridDocking(_maps, ShuttleId);
            _place = DockFit.Pose(Hatch, Dock);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject obj in _objects)
                Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        [Test]
        public void ThePlace_PutsTheHatchBeforeTheDock_AtEveryTurn(
            [Values(Direction.North, Direction.East, Direction.South, Direction.West)] Direction hatchOut,
            [Values(Direction.North, Direction.East, Direction.South, Direction.West)] Direction dockOut)
        {
            var hatch = new TileEdge(new TileCoord(ShuttleId, 7, -3), hatchOut);
            var dock = new TileEdge(new TileCoord(TileMapRegistry.StationId, -12, 5), dockOut);
            GridFrame pose = DockFit.Pose(hatch, dock);

            AssertNear(World(dock.Beyond), pose.PointToWorld(World(hatch.Tile)));
            AssertNear(World(dock.Tile), pose.PointToWorld(World(hatch.Beyond)));
        }

        [Test]
        public void NearItsDock_ItIsDrawnInClampedAndJoined()
        {
            GridFrame from = Beside(new Vector3(1f, 0f, 0.8f), 12f, new Vector3(-0.8f, 0f, 0f));
            Assert.AreEqual(DockRefusal.None, _docking.TryStart(from, Hatch, Dock));
            Assert.AreEqual(DockRefusal.NotFree, _docking.TryStart(from, Hatch, Dock));

            float seconds = 0f;
            GridFrame before = from;
            while (_docking.Phase != DockPhase.Docked && seconds < 30f)
            {
                GridFrame now = _docking.Step(TickSeconds);
                Assert.Less(Vector3.Distance(before.Position, now.Position), 2f * TickSeconds, "it jumped");
                Assert.Less(Vector3.Distance(_place.Position, now.Position), Vector3.Distance(_place.Position, before.Position) + 0.01f, "it overshot");
                if (_docking.Phase == DockPhase.DrawnIn)
                    Assert.IsEmpty(_maps.Seams.All);
                before = now;
                seconds += TickSeconds;
            }

            Assert.AreEqual(DockPhase.Docked, _docking.Phase);
            Assert.AreEqual(GridDocking.SecondsToDock(from, _place), seconds, 0.15f);
            Assert.AreEqual(_place.Position, before.Position);
            Assert.AreEqual(_place.Yaw, before.Yaw);
            Assert.IsTrue(_maps.Seams.TryCross(Hatch.Tile, Hatch.Outward, out TileCoord across));
            Assert.AreEqual(Dock.Tile, across);

            _docking.Release();
            Assert.IsEmpty(_maps.Seams.All);
            Assert.AreEqual(DockPhase.Free, _docking.Phase);
        }

        [Test]
        public void ASeam_ShutsOffTheSpaceBehindIt_FromBothSides()
        {
            _maps.Seams.Join(new TileSeam(Hatch, Dock));

            Assert.IsTrue(_maps.Seams.Cuts(Dock.Tile, Direction.East));
            Assert.IsTrue(_maps.Seams.Cuts(Dock.Beyond, Direction.West));
            Assert.IsFalse(_maps.Seams.Cuts(Dock.Tile, Direction.North));

            _maps.Remove(ShuttleId);
            Assert.IsFalse(_maps.Seams.Cuts(Dock.Tile, Direction.East), "a shuttle that is gone is still joined");
        }

        [Test]
        public void TooFarOrTurnedTooFar_IsRefused()
        {
            Assert.AreEqual(DockRefusal.OutOfReach, _docking.TryStart(Beside(new Vector3(DockFit.ReachMetres + 0.1f, 0f, 0f), 0f), Hatch, Dock));
            Assert.AreEqual(DockRefusal.OutOfReach, _docking.TryStart(Beside(Vector3.zero, DockFit.ReachDegrees + 1f), Hatch, Dock));
            var noFloor = new TileEdge(new TileCoord(ShuttleId, 9, 2), Direction.East);
            Assert.AreEqual(DockRefusal.NoPort, _docking.TryStart(_place, noFloor, Dock));
        }

        [Test]
        public void SomethingBuiltInItsPlace_IsInTheWay()
        {
            TileMapTestUtilities.PlacePlenum(_station, new Vector3(7f, 0f, 2f));
            var blockers = new List<TileCoord>();
            Assert.IsTrue(_maps.TryGet(ShuttleId, out TileMap shuttle));
            DockFit.FindBlockers(_maps, shuttle, _place, blockers);

            CollectionAssert.AreEqual(new[] { new TileCoord(TileMapRegistry.StationId, 7, 2) }, blockers);
            Assert.AreEqual(DockRefusal.Blocked, _docking.TryStart(_place, Hatch, Dock));
        }

        [Test]
        public void SomethingBuiltThereWhileItClamps_LetsItGo()
        {
            Assert.AreEqual(DockRefusal.None, _docking.TryStart(_place, Hatch, Dock));
            for (int i = 0; i < 300 && _docking.Phase != DockPhase.Clamping; i++)
                _docking.Step(TickSeconds);
            Assert.AreEqual(DockPhase.Clamping, _docking.Phase);

            TileMapTestUtilities.PlacePlenum(_station, new Vector3(7f, 0f, 2f));
            _docking.Step(TickSeconds);

            Assert.AreEqual(DockPhase.Free, _docking.Phase);
            Assert.IsEmpty(_maps.Seams.All);
        }

        private static Vector3 World(TileCoord tile) => new(tile.Grid.x, 0f, tile.Grid.y);

        private static void AssertNear(Vector3 expected, Vector3 actual) =>
            Assert.Less(Vector3.Distance(expected, actual), 0.001f, $"expected {expected}, got {actual}");

        private GridFrame Beside(Vector3 offset, float turn, Vector3 velocity = default) =>
            new(_place.Position + offset, _place.Yaw + turn, velocity);
    }
}
