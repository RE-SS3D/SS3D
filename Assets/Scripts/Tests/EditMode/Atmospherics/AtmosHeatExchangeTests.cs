using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// Insulated pipes, heat-exchange pipes, thermomachines and canisters on connector ports
    /// (atmospherics.md §6).
    /// </summary>
    public class AtmosHeatExchangeTests
    {
        private static readonly float[] SpecificHeats = { 2f, 20f, 3f, 10f };

        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void SegmentHeatFlow_FlowsFromHotToCold_AndIgnoresSmallDifferences()
        {
            Assert.Less(AtmosPipeHeatExchange.SegmentHeatFlow(600f, 1000f, 300f, 1000f, 0.5f), 0f);
            Assert.Greater(AtmosPipeHeatExchange.SegmentHeatFlow(200f, 1000f, 300f, 1000f, 0.5f), 0f);
            Assert.AreEqual(0f, AtmosPipeHeatExchange.SegmentHeatFlow(300f, 1000f, 310f, 1000f, 0.5f));

            // /tg/: 0.1 × ΔT × C₁C₂/(C₁+C₂) per half-second tick.
            Assert.AreEqual(-0.1f * 300f * 500f, AtmosPipeHeatExchange.SegmentHeatFlow(600f, 1000f, 300f, 1000f, 0.5f), 0.01f);
            Assert.AreEqual(
                AtmosPipeHeatExchange.SegmentHeatFlow(600f, 1000f, 300f, 1000f, 0.5f) * 0.4f,
                AtmosPipeHeatExchange.SegmentHeatFlow(600f, 1000f, 300f, 1000f, 0.2f),
                0.01f);
        }

        [Test]
        public void PlainPipe_KeepsItsOwnTemperature_InAColderRoom()
        {
            Rig rig = BuildRoomWithPipe(heatExchange: false, roomGas: true);
            rig.Network.Temperature = 500f;

            for (int i = 0; i < 50; i++)
                rig.Pipes.Tick(AtmosConstants.TickInterval);

            Assert.AreEqual(500f, rig.Network.Temperature, 0.001f);
            rig.Turf.Dispose();
        }

        [Test]
        public void HeatExchangePipe_InARoom_CoolsThePipe_WarmsTheRoom_AndKeepsTheEnergy()
        {
            Rig rig = BuildRoomWithPipe(heatExchange: true, roomGas: true);
            rig.Network.Temperature = 500f;
            float pipeCapacity = rig.Network.GetHeatCapacity(SpecificHeats, AtmosConstants.DefaultGasCount);
            Assert.IsTrue(rig.Turf.TryGetCellHeat(rig.Cell, out float roomBefore, out float roomCapacity, out bool vacuum));
            Assert.IsFalse(vacuum);
            float energyBefore = pipeCapacity * rig.Network.Temperature + roomCapacity * roomBefore;

            rig.Pipes.Tick(AtmosConstants.TickInterval);

            Assert.Less(rig.Network.Temperature, 500f);
            Assert.IsTrue(rig.Turf.TryGetCellHeat(rig.Cell, out float roomAfter, out _, out _));
            Assert.Greater(roomAfter, roomBefore);
            float energyAfter = pipeCapacity * rig.Network.Temperature + roomCapacity * roomAfter;
            Assert.AreEqual(energyBefore, energyAfter, energyBefore * 1e-4f);
            rig.Turf.Dispose();
        }

        [Test]
        public void HeatExchangePipe_InVacuum_CoolsTowardSpace()
        {
            Rig rig = BuildRoomWithPipe(heatExchange: true, roomGas: false);
            rig.Network.Temperature = 600f;

            for (int i = 0; i < 400; i++)
                rig.Pipes.Tick(AtmosConstants.TickInterval);

            Assert.Less(rig.Network.Temperature, 600f - 100f);
            Assert.GreaterOrEqual(
                rig.Network.Temperature,
                AtmosConstants.SpaceTemperature + AtmosPipeHeatExchange.MinimumTemperatureDifference - 1f);
            rig.Turf.Dispose();
        }

        [Test]
        public void HeatExchangeSegments_AreRebuiltWhenARunSplits()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            PlacedTileObject west = CreatePipe(new Vector2Int(5, 5), heatExchange: true);
            PlacedTileObject middle = CreatePipe(new Vector2Int(6, 5), heatExchange: true);
            PlacedTileObject east = CreatePipe(new Vector2Int(7, 5), heatExchange: true);
            RegisterOnMap(context.Map, west, new Vector3(5, 0, 5));
            RegisterOnMap(context.Map, middle, new Vector3(6, 0, 5));
            RegisterOnMap(context.Map, east, new Vector3(7, 0, 5));
            RecomputeAdjacency(context.Map, west, middle, east);

            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, SpecificHeats);
            registry.RebuildAll(context.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(west), out _, out GasPipeNetworkRecord joined));
            Assert.AreEqual(3, joined.HeatExchangeSegments.Count);

            context.Map.GetOrCreateTileLocation(TileLayer.PipeSurface, new Vector3(6, 0, 5)).ClearAllPlacedObject();
            registry.RebuildAround(context.Map, new TileCoord(context.Map.MapId, 6, 5));

            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(west), out _, out GasPipeNetworkRecord westRun));
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(east), out _, out GasPipeNetworkRecord eastRun));
            Assert.AreNotSame(westRun, eastRun);
            Assert.AreEqual(1, westRun.HeatExchangeSegments.Count);
            Assert.AreEqual(1, eastRun.HeatExchangeSegments.Count);
        }

        [Test]
        public void HeatExchangePipe_MeetsAPlainPipe_OnlyThroughAJunction_HeatExchangeEndInFront()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            PlacedTileObject exchange = CreatePipe(new Vector2Int(5, 5), heatExchange: true);
            PlacedTileObject plain = CreatePipe(new Vector2Int(6, 5), heatExchange: false);
            RegisterOnMap(context.Map, exchange, new Vector3(5, 0, 5));
            RegisterOnMap(context.Map, plain, new Vector3(6, 0, 5));
            RecomputeAdjacency(context.Map, exchange, plain);
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, SpecificHeats);
            registry.RebuildAll(context.Map);
            Assert.AreNotEqual(Network(registry, exchange), Network(registry, plain), "Side by side, the two kinds stay apart");

            // HE (5,5) · junction (6,5) · plain (7,5): joined when the junction's front, its HE end, faces the HE pipe.
            context.Map.GetOrCreateTileLocation(TileLayer.PipeSurface, new Vector3(6, 0, 5)).ClearAllPlacedObject();
            PlacedTileObject junction = CreateJunction(new Vector2Int(6, 5), Direction.West);
            PlacedTileObject beyond = CreatePipe(new Vector2Int(7, 5), heatExchange: false);
            RegisterOnMap(context.Map, junction, new Vector3(6, 0, 5), Direction.West);
            RegisterOnMap(context.Map, beyond, new Vector3(7, 0, 5));
            RecomputeAdjacency(context.Map, exchange, junction, beyond);
            registry.RebuildAll(context.Map);
            Assert.AreEqual(Network(registry, exchange), Network(registry, beyond), "The junction joins the runs");
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(exchange), out _, out GasPipeNetworkRecord run));
            Assert.AreEqual(1, run.HeatExchangeSegments.Count, "The junction itself is insulated");

            context.Map.GetOrCreateTileLocation(TileLayer.PipeSurface, new Vector3(6, 0, 5)).ClearAllPlacedObject();
            PlacedTileObject backwards = CreateJunction(new Vector2Int(6, 5), Direction.East);
            RegisterOnMap(context.Map, backwards, new Vector3(6, 0, 5), Direction.East);
            RecomputeAdjacency(context.Map, exchange, backwards, beyond);
            registry.RebuildAll(context.Map);
            Assert.AreNotEqual(Network(registry, exchange), Network(registry, beyond), "Turned round, it joins neither end");
        }

        [Test]
        public void JunctionGhost_FacesItsHeatExchangeEndAtTheHeatExchangePipe()
        {
            PlacedTileObject exchange = CreatePipe(new Vector2Int(5, 5), heatExchange: true);
            PlacedTileObject plain = CreatePipe(new Vector2Int(7, 5), heatExchange: false);
            var around = new PlacedTileObject[8];

            around[(int)Direction.West] = exchange;
            around[(int)Direction.East] = plain;
            Assert.IsTrue(HeatExchangeJunctionFacing.TryInfer(around, out Direction facing));
            Assert.AreEqual(Direction.West, facing, "HE pipe to the west, plain across: face west");

            around[(int)Direction.East] = null;
            Assert.IsTrue(HeatExchangeJunctionFacing.TryInfer(around, out facing));
            Assert.AreEqual(Direction.West, facing, "The one HE pipe alone");

            around[(int)Direction.West] = null;
            around[(int)Direction.North] = plain;
            Assert.IsTrue(HeatExchangeJunctionFacing.TryInfer(around, out facing));
            Assert.AreEqual(Direction.South, facing, "The one plain pipe alone: its back to it");

            around[(int)Direction.South] = plain;
            Assert.IsFalse(HeatExchangeJunctionFacing.TryInfer(around, out _), "Two plain pipes: the mapper's call");
        }

        [Test]
        public void Thermomachine_PullsItsLineTowardTheTarget_WithinItsRange()
        {
            float temperature = 400f;
            for (int i = 0; i < 500; i++)
                temperature += AtmosThermomachine.HeatFlow(temperature, 2000f, 100f, AtmosConstants.TickInterval) / 2000f;

            Assert.AreEqual(100f, temperature, 0.5f);

            temperature = 300f;
            for (int i = 0; i < 500; i++)
                temperature += AtmosThermomachine.HeatFlow(temperature, 2000f, 2f, AtmosConstants.TickInterval) / 2000f;

            Assert.AreEqual(AtmosThermomachine.MinTargetTemperature, temperature, 0.5f);
            Assert.AreEqual(0f, AtmosThermomachine.HeatFlow(300f, 0f, 100f, AtmosConstants.TickInterval), "an empty line");
        }

        [Test]
        public void CanisterOnAPort_PoolsWithTheLine_ByVolume_KeepingMolesAndHeat()
        {
            Rig rig = BuildRoomWithPipe(heatExchange: false, roomGas: true);
            GasPipeNetworkRecord network = rig.Network;
            network.Temperature = 200f;
            network.Moles[AtmosConstants.Nitrogen.Value] = 0f;
            network.Moles[AtmosConstants.Oxygen.Value] = 10f;

            var canister = new CanisterContents(network.Volume, 300f);
            canister.Moles[AtmosConstants.Nitrogen.Value] = 100f;

            float energyBefore = network.GetHeatCapacity(SpecificHeats, 4) * network.Temperature
                + AtmosPipeThermo.GetHeatCapacity(canister.Moles, SpecificHeats, 4) * canister.Temperature;

            AtmosCanisterPooling.Pool(rig.Pipes, network, canister);
            rig.Turf.Dispose();

            Assert.AreEqual(50f, network.Moles[AtmosConstants.Nitrogen.Value], 0.001f);
            Assert.AreEqual(50f, canister.Moles[AtmosConstants.Nitrogen.Value], 0.001f);
            Assert.AreEqual(5f, canister.Moles[AtmosConstants.Oxygen.Value], 0.001f);
            Assert.AreEqual(network.Temperature, canister.Temperature, 0.001f);
            Assert.AreEqual(network.GetPressure(4), canister.PressureKpa, 0.01f);

            float energyAfter = network.GetHeatCapacity(SpecificHeats, 4) * network.Temperature
                + AtmosPipeThermo.GetHeatCapacity(canister.Moles, SpecificHeats, 4) * canister.Temperature;
            Assert.AreEqual(energyBefore, energyAfter, energyBefore * 1e-4f);
        }

        private Rig BuildRoomWithPipe(bool heatExchange, bool roomGas)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));
            PlacedTileObject pipe = CreatePipe(new Vector2Int(5, 5), heatExchange);
            RegisterOnMap(context.Map, pipe, new Vector3(5, 0, 5));

            var turf = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount, SpecificHeats);
            turf.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            var cell = new TileCoord(context.Map.MapId, 5, 5);
            turf.UpdateCell(cell);
            if (roomGas)
            {
                turf.DebugAddMoles(cell, AtmosConstants.Nitrogen, 80f);
                turf.SetTemperature(cell, AtmosConstants.StandardTemperature);
            }

            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, SpecificHeats);
            registry.RebuildAll(context.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out _, out GasPipeNetworkRecord network));
            network.Moles[AtmosConstants.Nitrogen.Value] = 20f;

            var observer = new AtmosPipeObserver(context.Map, registry);
            var pipes = new AtmosPipeSimulation(registry, AtmosTestFixtures.Ledgered(turf), AtmosConstants.DefaultGasCount, observer);
            return new Rig { Turf = turf, Pipes = pipes, Network = network, Cell = cell };
        }

        private PlacedTileObject CreatePipe(Vector2Int worldOrigin, bool heatExchange)
        {
            var go = new GameObject($"SurfacePipe_{worldOrigin}");
            _instantiated.Add(go);

            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();
            if (heatExchange)
                go.AddComponent<HeatExchangePipe>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.specificType = TileObjectSpecificType.None;
            so.layer = TileLayer.PipeSurface;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_mapId", 0);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private PlacedTileObject CreateJunction(Vector2Int worldOrigin, Direction facing)
        {
            PlacedTileObject placed = CreatePipe(worldOrigin, heatExchange: false);
            placed.gameObject.AddComponent<HeatExchangeJunction>();
            SetPrivateField(placed, "_dir", facing);
            return placed;
        }

        private static GasPipeNetworkId Network(GasPipeNetworkRegistry registry, PlacedTileObject segment)
        {
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(segment), out GasPipeNetworkId id, out _), $"{segment.name} has a network");
            return id;
        }

        private static void RegisterOnMap(TileMap map, PlacedTileObject placed, Vector3 worldPosition, Direction facing = Direction.North)
        {
            ITileLocation location = map.GetOrCreateTileLocation(TileLayer.PipeSurface, worldPosition);
            location.AddPlacedObject(placed, facing);
            placed.transform.SetParent(map.transform);
        }

        private static void RecomputeAdjacency(TileMap map, params PlacedTileObject[] segments)
        {
            foreach (PlacedTileObject segment in segments)
                map.AdjacencyEngine.QueueCascadeFrom(segment);

            map.AdjacencyEngine.ProcessQueue();
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo field = target.GetType().GetField(fieldName, flags);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }

        private struct Rig
        {
            public AtmosSimulation Turf;
            public AtmosPipeSimulation Pipes;
            public GasPipeNetworkRecord Network;
            public TileCoord Cell;
        }
    }
}
