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
        private AtmosScorch _scorch;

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
            _scorch = new AtmosScorch();
            var observer = new AtmosTileObserver(_simulation, _scorch);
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
        public void AShutDoorAtADock_KeepsTheAirApart_UntilItOpens()
        {
            BuildBothRooms();
            Open(_station);
            Open(_shuttle);
            StubDoor door = PlaceDoor(_shuttle.Map, new Vector3(4f, 0f, 2f));
            _maps.Seams.Join(Seam());
            Tick(1);

            // A shut door's own cell holds gas, and it is the cell on the dock.
            TileCoord doorway = Seam().A.Tile;
            TileCoord outside = Seam().B.Tile;
            _simulation.DebugAddMoles(doorway, AtmosConstants.Plasma, 90f);
            Assert.AreEqual(90f, _simulation.GetMoles(doorway, AtmosConstants.Plasma), 0.01f);
            Tick(60);
            Assert.AreEqual(0f, _simulation.GetMoles(outside, AtmosConstants.Plasma), "through a shut door");
            Assert.AreEqual(0f, AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Plasma));

            door.IsOpen = true;
            _shuttle.Map.NotifyTileStateChanged(new Vector3(4f, 0f, 2f));
            Tick(60);
            Assert.Greater(AtmosTestFixtures.SumGas(_simulation, 0, RoomSize, AtmosConstants.Plasma), 1f, "none through the open door");
        }

        [Test]
        public void ARemovedMapsCells_AreSpace()
        {
            BuildBothRooms();
            Assert.Greater(_simulation.GetMoles(Middle(ShuttleId), AtmosConstants.Oxygen), 0f);

            _scorch.Set(Middle(ShuttleId), 0.5f);
            _scorch.Set(Middle(TileMapRegistry.StationId), 0.5f);
            _maps.Remove(ShuttleId);

            Assert.AreEqual(0f, _simulation.GetMoles(Middle(ShuttleId), AtmosConstants.Oxygen), "a map that takes the id next would inherit this air");
            Assert.AreEqual(0f, _scorch.LevelAt(Middle(ShuttleId)), "or this char");
            Assert.Greater(_simulation.GetMoles(Middle(TileMapRegistry.StationId), AtmosConstants.Oxygen), 0f);
            Assert.Greater(_scorch.LevelAt(Middle(TileMapRegistry.StationId)), 0f);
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
        public void AClientsAtlas_HasAShuttlesAir_BesideTheStations()
        {
            BuildBothRooms();
            using var atlas = new AtmosClientAtlas(_maps.Chart);
            atlas.ApplyChunkPatch(Patch(TileMapRegistry.StationId, new Vector3(0f, 0f, 2f)));
            atlas.ApplyChunkPatch(Patch(ShuttleId, new Vector3(4f, 0f, 0f)));

            AssertNear(new Vector3(0f, 0f, 2f), WindIn(atlas, TileMapRegistry.StationId), 0.1f);
            AssertNear(new Vector3(4f, 0f, 0f), WindIn(atlas, ShuttleId), 0.1f);

            // A delta that carries no cell leaves them as they were.
            AtmosChunkPatch nothing = Patch(ShuttleId, Vector3.zero);
            nothing.Changed = new ulong[AtmosChunkPatch.ChangedWords];
            atlas.ApplyChunkPatch(nothing);
            AssertNear(new Vector3(4f, 0f, 0f), WindIn(atlas, ShuttleId), 0.1f);

            // The station grows, so the shuttle's place on the chart moves; its air goes along, and once it is gone it has none.
            Assert.IsFalse(atlas.TryFollowChart());
            TileMapTestUtilities.BuildWalledRoom(_station, 40, 0, RoomSize);
            Assert.IsTrue(atlas.TryFollowChart());
            AssertNear(new Vector3(4f, 0f, 0f), WindIn(atlas, ShuttleId), 0.1f);
            Vector3 was = _maps.Chart.Place(ShuttleId, new Vector3(5f, 0f, 5f));
            _maps.Remove(ShuttleId);
            Assert.IsTrue(atlas.TryFollowChart());
            Assert.IsFalse(TryWindAt(atlas, was, out _));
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
        public void ARemovedMapsPipes_GoWithIt()
        {
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount);
            _maps.Add(_shuttle.Map);
            GasPipeSegmentKey onStation = PlacePipe(_station.Map);
            GasPipeSegmentKey onShuttle = PlacePipe(_shuttle.Map);
            registry.AddAll(_station.Map);
            registry.AddAll(_shuttle.Map);
            _maps.AddObserver(new AtmosPipeObserver(_station.Map, registry));
            Assert.IsTrue(registry.TryGetNetworkForSegment(onShuttle, out _, out _));

            _maps.Remove(ShuttleId);

            Assert.IsFalse(registry.TryGetNetworkForSegment(onShuttle, out _, out _));
            Assert.IsTrue(registry.TryGetNetworkForSegment(onStation, out _, out _));
            Assert.AreEqual(1, registry.NetworkCount);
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

        private Vector3 WindIn(AtmosClientAtlas atlas, int mapId)
        {
            Assert.IsTrue(TryWindAt(atlas, _maps.Chart.Place(mapId, new Vector3(5f, 0f, 5f)), out Vector3 wind));
            return wind;
        }

        private static bool TryWindAt(AtmosClientAtlas atlas, Vector3 onChart, out Vector3 wind)
        {
            AtmosRenderContext.Snapshot air = atlas.BuildSnapshot(GasVisualProfileBuilder.CoreDefaults);
            return AtmosAtlasWind.TrySampleAt(air.FlowData, air.MaskData, air.AtlasBounds, onChart, out wind);
        }

        private static AtmosChunkPatch Patch(int mapId, Vector3 wind)
        {
            AtmosChunkPatch patch = new()
            {
                MapId = mapId,
                ChunkKey = Vector2Int.zero,
                Pressure = new float[AtmosChunkPatch.CellCount],
                Temperature = new float[AtmosChunkPatch.CellCount],
                Composition = new Color32[AtmosChunkPatch.CellCount],
                Flow = new float[AtmosChunkPatch.CellCount * 2],
                FireIntensity = new float[AtmosChunkPatch.CellCount],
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

        private StubDoor PlaceDoor(TileMap map, Vector3 position)
        {
            var prefab = new GameObject("DoorPrefab", typeof(PlacedTileObject), typeof(StubDoor));
            _objects.Add(prefab);
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestDoor", prefab, "grid-test-door");
            so.genericType = TileObjectGenericType.Door;
            Assert.IsTrue(map.PlaceTileObject(so, position, Direction.North, true, false, true, out GameObject placed));
            return placed.GetComponent<StubDoor>();
        }

        private sealed class StubDoor : MonoBehaviour, IDynamicTileOccupant
        {
            public bool IsOpen { get; set; }
        }
    }
}
