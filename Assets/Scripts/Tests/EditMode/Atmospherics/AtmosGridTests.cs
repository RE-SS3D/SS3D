using System.Collections.Generic;
using EditorTests;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// One simulation holds the station's air and every shuttle's. The same coordinates on two maps are two cells, no air
    /// passes between maps, and what points somewhere aboard turns with the deck.
    /// </summary>
    public sealed class AtmosGridTests
    {
        private const int ShuttleId = 4;
        private const int RoomSize = 3;

        private readonly List<GameObject> _objects = new();
        private TileMapRegistry _maps;
        private Transform _root;
        private TileMapTestUtilities.MapContext _station;
        private TileMapTestUtilities.MapContext _shuttle;
        private AtmosSimulation _simulation;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("ShuttleRoot").transform;
            _objects.Add(_root.gameObject);
            _root.SetPositionAndRotation(new Vector3(100.25f, 0f, -40.5f), Quaternion.Euler(0f, 33f, 0f));

            _maps = new TileMapRegistry();
            TileMap station = TileMap.Create("station");
            TileMap shuttle = TileMap.Create("shuttle", ShuttleId, new MapFrame(_root));
            _objects.Add(station.gameObject);
            _objects.Add(shuttle.gameObject);
            var query = new TileQueryService(station, _maps);
            _station = new TileMapTestUtilities.MapContext(station, query, new ConstructionService(station, query));
            _shuttle = new TileMapTestUtilities.MapContext(shuttle, query, new ConstructionService(shuttle, query));

            _maps.Add(station);
            _simulation = new AtmosSimulation(query, station.MapId, AtmosConstants.DefaultGasCount, seams: _maps.Seams);
            var observer = new AtmosTileObserver(_simulation);
            _maps.AddObserver(observer);
            _maps.Seams.Changed += observer.OnSeamChanged;
        }

        [TearDown]
        public void TearDown()
        {
            _simulation.Dispose();
            foreach (GameObject obj in _objects)
            {
                if (obj != null)
                    Object.DestroyImmediate(obj);
            }

            _objects.Clear();
        }

        [Test]
        public void SameCoordinates_AreTwoCells()
        {
            BuildBothRooms();
            _simulation.DebugAddMoles(Middle(ShuttleId), AtmosConstants.Plasma, 50f);
            Tick(5);

            Assert.AreEqual(0f, AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Plasma), "the shuttle's plasma is on the station");
            Assert.AreEqual(50f, AtmosTestFixtures.SumGas(_simulation, ShuttleId, RoomSize, AtmosConstants.Plasma), 0.01f);
        }

        [Test]
        public void ABreachAboard_EmptiesOnlyTheShuttle()
        {
            BuildBothRooms();
            float before = AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Oxygen);
            float aboard = AtmosTestFixtures.SumGas(_simulation, ShuttleId, RoomSize, AtmosConstants.Oxygen);
            BreachShuttle();
            Tick(20);

            Assert.Less(AtmosTestFixtures.SumGas(_simulation, ShuttleId, RoomSize, AtmosConstants.Oxygen), aboard * 0.9f);
            Assert.AreEqual(before, AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Oxygen), 0.01f);
        }

        [Test]
        public void ThroughAnOpenDock_AirPasses_AndNoneIsLost()
        {
            BuildBothRooms();
            Open(_station);
            Open(_shuttle);
            _maps.Seams.Join(Seam());
            Tick(1);
            _simulation.DebugAddMoles(Middle(ShuttleId), AtmosConstants.Plasma, 90f);
            float moles = _simulation.GetTotalMoles();
            float energy = _simulation.GetTotalThermalEnergy();
            Tick(200);

            Assert.Greater(AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Plasma), 25f, "none came through");
            Assert.AreEqual(moles, _simulation.GetTotalMoles(), moles * 0.001f, "the dock leaks");
            Assert.AreEqual(energy, _simulation.GetTotalThermalEnergy(), energy * 0.002f);
        }

        [Test]
        public void ACutDock_OpensBothSidesToSpace()
        {
            BuildBothRooms();
            Open(_station);
            Open(_shuttle);
            _maps.Seams.Join(Seam());
            Tick(5);
            float station = AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Oxygen);
            float aboard = AtmosTestFixtures.SumGas(_simulation, ShuttleId, RoomSize, AtmosConstants.Oxygen);

            _maps.Seams.CutAll(ShuttleId);
            Tick(20);

            Assert.Less(AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Oxygen), station * 0.9f);
            Assert.Less(AtmosTestFixtures.SumGas(_simulation, ShuttleId, RoomSize, AtmosConstants.Oxygen), aboard * 0.9f);
        }

        [Test]
        public void AShutHatch_KeepsTheAirApart()
        {
            BuildBothRooms();
            Open(_station);
            _maps.Seams.Join(Seam());
            Tick(1);
            _simulation.DebugAddMoles(Middle(ShuttleId), AtmosConstants.Plasma, 90f);
            float moles = _simulation.GetTotalMoles();
            Tick(60);

            Assert.AreEqual(0f, AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Plasma));
            Assert.AreEqual(moles, _simulation.GetTotalMoles(), moles * 0.001f);
        }

        [Test]
        public void ARemovedMapsCells_AreSpace()
        {
            BuildBothRooms();
            Assert.Greater(_simulation.GetMoles(Middle(ShuttleId), AtmosConstants.Oxygen), 0f);

            _maps.Remove(ShuttleId);
            _simulation.QueueCellRefresh(Middle(ShuttleId));
            Tick(1);

            Assert.AreEqual(0f, _simulation.GetMoles(Middle(ShuttleId), AtmosConstants.Oxygen), "a map that takes the id next would inherit this air");
        }

        [Test]
        public void WindAboard_BlowsTheWayTheDeckIsTurned()
        {
            BuildBothRooms();
            BreachShuttle();
            Tick(3);

            var beforeTheHole = new Vector3(3f, 0f, 2f);
            Vector3 onDeck = AtmosWind.Sample(_simulation, TileCoord.At(beforeTheHole, ShuttleId));
            Vector3 inWorld = AtmosWind.SampleAt(_simulation, MapPoint.On(_shuttle.Map, _root.TransformPoint(beforeTheHole)));

            Assert.Greater(onDeck.magnitude, AtmosWind.MinSpeed);
            AssertNear(_root.rotation * onDeck, inWorld, 0.001f);
            Assert.AreEqual(Vector3.zero, AtmosWind.SampleAt(_simulation, MapPoint.On(_station.Map, beforeTheHole)), "the station is still");
        }

        [Test]
        public void AClient_KeepsAShuttlesWind_AndReadsItTurned()
        {
            var stored = new AtmosGridWind();
            AtmosChunkPatch aboard = Patch(ShuttleId, new Vector3(4f, 0f, 0f));
            MapPoint at = MapPoint.On(_shuttle.Map, _root.TransformPoint(new Vector3(5.3f, 0f, 5f)));

            Assert.IsFalse(stored.Take(Patch(TileMapRegistry.StationId, Vector3.right)), "the station's goes to the atlas");
            Assert.IsFalse(stored.TrySampleAt(at, out _));
            Assert.IsTrue(stored.Take(aboard));
            Assert.IsTrue(stored.TrySampleAt(at, out Vector3 wind));
            AssertNear(_root.rotation * new Vector3(4f, 0f, 0f), wind, 0.1f);

            // A delta that carries no cell leaves them as they were.
            AtmosChunkPatch nothing = Patch(ShuttleId, Vector3.zero);
            nothing.Changed = new ulong[AtmosChunkPatch.ChangedWords];
            Assert.IsTrue(stored.Take(nothing));
            Assert.IsTrue(stored.TrySampleAt(at, out Vector3 after));
            AssertNear(wind, after, 0.001f);
        }

        [Test]
        public void AMapsPipes_ComeAndGoBesideTheStations()
        {
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount);
            GasPipeSegmentKey onStation = PlacePipe(_station.Map);
            registry.AddAll(_station.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(onStation, out _, out GasPipeNetworkRecord stationNetwork));
            stationNetwork.Moles[0] = 7f;

            GasPipeSegmentKey onShuttle = PlacePipe(_shuttle.Map);
            registry.AddAll(_shuttle.Map);
            Assert.AreEqual(2, registry.NetworkRecords.Count);
            Assert.IsTrue(registry.TryGetNetworkForSegment(onShuttle, out _, out GasPipeNetworkRecord shuttleNetwork));
            Assert.AreNotSame(stationNetwork, shuttleNetwork);

            // No tile subsystem here, so the shuttle's map is one that is gone.
            registry.RebuildAround(_station.Map, new[] { onShuttle.Coord });
            Assert.AreEqual(1, registry.NetworkRecords.Count);
            Assert.IsTrue(registry.TryGetNetworkForSegment(onStation, out _, out stationNetwork));
            Assert.AreEqual(7f, stationNetwork.Moles[0]);
        }

        [Test]
        public void APipesName_KeepsItsMap()
        {
            var aboard = new TileCoord(ShuttleId, -3, 5);
            var station = new TileCoord(TileMapRegistry.StationId, -3, 5);

            Assert.AreEqual((aboard, TileLayer.PipeMiddle), PipeFaultSync.FromKey(PipeFaultSync.KeyOf(aboard, TileLayer.PipeMiddle)));
            Assert.AreEqual(new Vector3Int(-3, 5, (int)TileLayer.PipeMiddle), PipeFaultSync.KeyOf(station, TileLayer.PipeMiddle));
        }

        private static TileCoord Middle(int mapId) => AtmosTestFixtures.InteriorCoord(mapId, RoomSize);

        private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance) =>
            Assert.Less(Vector3.Distance(expected, actual), tolerance, $"expected {expected}, got {actual}");

        private static AtmosChunkPatch Patch(int mapId, Vector3 wind)
        {
            AtmosChunkPatch patch = new()
            {
                MapId = mapId,
                ChunkKey = Vector2Int.zero,
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                Mask = new byte[AtmosChunkPatch.CellCount],
            };

            for (int i = 0; i < AtmosChunkPatch.CellCount; i++)
            {
                AtmosCellVisualEncoding.PackFlow(AtmosCellVisualEncoding.EncodeFlow(wind), patch.Flow, i);
                patch.Mask[i] = AtmosCellVisualEncoding.MaskSimulated;
            }

            return patch;
        }

        // The shuttle comes after the observer registered, as in a round.
        private void BuildBothRooms()
        {
            TileMapTestUtilities.BuildWalledRoom(_station, 0, 0, RoomSize);
            _maps.Add(_shuttle.Map);
            TileMapTestUtilities.BuildWalledRoom(_shuttle, 0, 0, RoomSize);
        }

        private void BreachShuttle() => Open(_shuttle);

        /// <summary>Takes the middle of a room's east wall out, where its dock is.</summary>
        private static void Open(TileMapTestUtilities.MapContext room) =>
            room.Map.ClearTileObject(new Vector3(4f, 0f, 2f), TileLayer.Turf, Direction.North);

        private static TileSeam Seam() => new(new TileEdge(new TileCoord(ShuttleId, 4, 2), Direction.East),
            new TileEdge(new TileCoord(TileMapRegistry.StationId, 4, 2), Direction.East));

        private void Tick(int ticks)
        {
            for (int i = 0; i < ticks; i++)
                _simulation.Tick(AtmosConstants.TickInterval);
        }

        private GasPipeSegmentKey PlacePipe(TileMap map)
        {
            var prefab = new GameObject("PipePrefab", typeof(PlacedTileObject), typeof(PipeAdjacencyConnector));
            _objects.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.PipeMiddle, "TestPipe", prefab, "grid-test-pipe");
            so.genericType = TileObjectGenericType.Pipe;
            Assert.IsTrue(map.PlaceTileObject(so, new Vector3(3f, 0f, 5f), Direction.North, true, false, true, out GameObject placed));
            return GasPipeSegmentKey.From(placed.GetComponent<PlacedTileObject>());
        }
    }
}
