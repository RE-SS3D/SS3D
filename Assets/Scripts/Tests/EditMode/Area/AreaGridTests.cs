using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A shuttle has rooms of its own: the same coordinates as a station room are another room, they flood from the APCs
    /// aboard also when the station is painted, and the station's save knows nothing of them.
    /// </summary>
    public sealed class AreaGridTests
    {
        private const int ShuttleId = 4;
        private const int RoomSize = 3;

        private readonly List<GameObject> _objects = new();
        private readonly List<IAreaApcOrigin> _apcs = new();
        private TileMapRegistry _maps;
        private TileMapTestUtilities.MapContext _station;
        private TileMapTestUtilities.MapContext _shuttle;
        private AreaRegistry _registry;
        private AreaFloodFillService _flood;
        private AreaPaintingService _painting;
        private TestApc _stationApc;
        private TestApc _shuttleApc;

        [SetUp]
        public void SetUp()
        {
            Transform root = new GameObject("ShuttleRoot").transform;
            root.SetPositionAndRotation(new Vector3(100.25f, 0f, -40.5f), Quaternion.Euler(0f, 33f, 0f));
            TileMap station = TileMap.Create("station");
            TileMap shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(root));
            _objects.AddRange(new[] { root.gameObject, station.gameObject, shuttle.gameObject });

            _maps = new TileMapRegistry();
            _maps.Add(station);
            _maps.Add(shuttle);
            var query = new TileQueryService(station, _maps);
            _station = new TileMapTestUtilities.MapContext(station, query, new ConstructionService(station, query));
            _shuttle = new TileMapTestUtilities.MapContext(shuttle, query, new ConstructionService(shuttle, query));
            TileMapTestUtilities.BuildWalledRoom(_station, 0, 0, RoomSize);
            TileMapTestUtilities.BuildWalledRoom(_shuttle, 0, 0, RoomSize);

            _apcs.Clear();
            _registry = new AreaRegistry();
            _flood = new AreaFloodFillService(station, query, _maps);
            _painting = new AreaPaintingService(station, query, _registry, _apcs);
            _apcs.Add(_shuttleApc = new TestApc(new TileCoord(ShuttleId, 2, 2)));
            _apcs.Add(_stationApc = new TestApc(new TileCoord(TileMapRegistry.StationId, 2, 2)));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject instance in _objects)
            {
                if (instance != null)
                    Object.DestroyImmediate(instance);
            }

            _objects.Clear();
        }

        [Test]
        public void TheSameTilesOnTwoMaps_AreTwoRooms()
        {
            Flood();

            Assert.AreEqual(RoomOf(_stationApc), AreaAt(_station, 1, 1));
            Assert.AreEqual(RoomOf(_shuttleApc), AreaAt(_shuttle, 1, 1));
            Assert.AreNotEqual(RoomOf(_stationApc), RoomOf(_shuttleApc));
        }

        [Test]
        public void ANewApcAboard_LeavesTheStationsRoomAlone()
        {
            _apcs.Remove(_shuttleApc);
            Flood();
            ushort station = AreaAt(_station, 1, 1);

            _flood.FloodRoom(_shuttleApc, Start(_shuttleApc), stationPainted: false);

            Assert.AreEqual(station, AreaAt(_station, 1, 1));
            Assert.AreEqual(RoomOf(_shuttleApc), AreaAt(_shuttle, 1, 1));
        }

        [Test]
        public void APaintedStation_KeepsItsRooms_WhileAShuttlesAreFlooded()
        {
            Paint(new Vector2Int(1, 1));
            Flood();

            Assert.AreEqual(9, AreaAt(_station, 1, 1));
            Assert.AreEqual(AreaId.None, AreaAt(_station, 3, 3), "the station's APC flooded a painted station");
            Assert.AreEqual(RoomOf(_shuttleApc), AreaAt(_shuttle, 3, 3));
        }

        [Test]
        public void LinkingPaintedRooms_LeavesAShuttlesApcOnItsRoom()
        {
            Flood();
            ushort aboard = RoomOf(_shuttleApc);
            Paint(new Vector2Int(2, 2));
            _painting.RefreshApcLinks();

            Assert.AreEqual(aboard, RoomOf(_shuttleApc));
            Assert.AreEqual(9, RoomOf(_stationApc));
            Assert.IsFalse(_painting.IsInPaintedRoom(_shuttleApc));
        }

        [Test]
        public void TheStationsSave_HasNoShuttleRooms()
        {
            Flood();
            Assert.AreEqual(new[] { RoomOf(_stationApc) }, _painting.CaptureRecords().Select(record => record.id).ToArray());
        }

        [Test]
        public void AShuttlesRoom_CannotBePaintedOntoTheStation()
        {
            Flood();
            Assert.IsFalse(_painting.TryPaint(RoomOf(_shuttleApc), new[] { new Vector2Int(1, 1) }, out _, out _));
        }

        [Test]
        public void AClientsFloors_KeepEachMapsRooms()
        {
            Flood();
            AreaSentState.ReadFloors(_maps.All, _registry.GetAllAreas(), out var tints, out var chunks);
            var cache = new AreaFloorVisualCache();
            cache.ReplaceAll(tints, chunks);

            Assert.IsTrue(cache.TryGetAreaId(new TileCoord(ShuttleId, 1, 1), out ushort aboard));
            Assert.AreEqual(RoomOf(_shuttleApc), aboard);
            Assert.IsTrue(cache.TryGetAreaIdForWorldGrid(new Vector2Int(1, 1), out ushort station));
            Assert.AreEqual(RoomOf(_stationApc), station);
            Assert.AreEqual(1, cache.EnumerateChunks().Count(), "the station's stripes would draw the shuttle's rooms");
        }

        private void Flood() => _flood.FloodRooms(_apcs, _registry, _painting.HasAuthoredAreas, Start);

        private void Paint(Vector2Int tile)
        {
            _registry.Register(new AreaRecord { Id = new AreaId(9), DisplayName = "Bar" });
            Assert.IsTrue(_painting.TryPaint(9, new[] { tile }, out _, out string error), error);
        }

        private AreaId Start(IAreaApcOrigin apc)
        {
            AreaId id = _registry.AllocateId();
            _registry.Register(new AreaRecord { Id = id, DisplayName = _painting.NextRoomName(), Apc = apc });
            return id;
        }

        private ushort RoomOf(IAreaApcOrigin apc) => _registry.TryGetApcArea(apc, out AreaId id) ? id.Value : AreaId.None;

        private static ushort AreaAt(TileMapTestUtilities.MapContext context, int x, int z)
        {
            context.Map.TryGetAreaId(new TileCoord(context.Map.MapId, x, z), out ushort id);
            return id;
        }

        private sealed class TestApc : IAreaApcOrigin
        {
            public TestApc(TileCoord origin) => OriginTile = origin;

            public TileCoord OriginTile { get; }

            public Direction FacingDirection => Direction.North;

            public string DisplayName => "Test APC";

            public void SetMultipleApcsInArea(bool value) { }
        }
    }
}
