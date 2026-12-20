using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// What a wrench reads off a real line in a sealed room, and what taking a pipe out of the middle does to the gas: two
    /// sealed lines, nothing lost, and one line again once it is back (pipe-wrenching plan).
    /// </summary>
    public sealed class PipeWrenchPressureTests
    {
        private const int RoomSize = 6;
        private const int Row = 3;

        private readonly List<GameObject> _instantiated = new();
        private TileMapTestUtilities.MapContext _context;
        private AtmosSimulation _turf;
        private AtmosPipeSimulation _pipes;
        private GasPipeNetworkRegistry _registry;
        private AtmosPipeObserver _observer;
        private readonly Dictionary<int, PlacedTileObject> _placed = new();
        private int _mapId;

        [SetUp]
        public void SetUp()
        {
            _context = TileMapTestUtilities.CreateContext(_instantiated);
            _turf = AtmosTestFixtures.CreateSealedRoomSimulation(_context, RoomSize, out _mapId);
            BuildLine(1, 5);
        }

        [TearDown]
        public void TearDown()
        {
            _turf?.Dispose();
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
            _placed.Clear();
        }

        [Test]
        public void TheWrenchReads_TheLineAndTheRoom()
        {
            Fill(_registry.NetworkRecords.Single(), 600f);
            Assert.IsTrue(PipeWrenchPressure.TryRead(_pipes, _placed[3], out float line, out float room));
            Assert.That(line, Is.EqualTo(600f).Within(0.5f));
            Assert.That(room, Is.EqualTo(_turf.GetCellPressure(new TileCoord(_mapId, 3, Row))).Within(0.01f));
            Assert.That(room, Is.GreaterThan(50f), "the sealed room has air");
            Assert.That(PipeWrenchRules.Outcome(line, room, torn: false), Is.EqualTo(PipeWrenchOutcome.Thrown));
        }

        [Test]
        public void TakingOneOut_LeavesTwoSealedLines_AndKeepsTheGas()
        {
            Fill(_registry.NetworkRecords.Single(), 600f);
            float before = TotalMoles();

            _context.Map.ClearTileObject(World(3), TileLayer.PipeMiddle, Direction.North);
            _observer.FlushPendingRebuilds();
            _pipes.Tick(AtmosConstants.TickInterval);

            Assert.That(_registry.NetworkCount, Is.EqualTo(2), "the cut ends seal: two lines");
            foreach (GasPipeNetworkRecord line in _registry.NetworkRecords)
                Assert.That(line.GetPressure(AtmosConstants.DefaultGasCount), Is.EqualTo(600f).Within(1f), "neither line leaks");
            Assert.That(TotalMoles(), Is.EqualTo(before).Within(before * 1e-4f), "the removed pipe's share went into the room");
        }

        [Test]
        public void PuttingItBack_JoinsThemAgain()
        {
            Fill(_registry.NetworkRecords.Single(), 600f);
            _context.Map.ClearTileObject(World(3), TileLayer.PipeMiddle, Direction.North);
            _observer.FlushPendingRebuilds();
            _pipes.Tick(AtmosConstants.TickInterval);
            float before = TotalMoles();

            PlacedTileObject back = Pipe(3);
            _context.Map.AdjacencyEngine.QueueCascadeFrom(back);
            _context.Map.AdjacencyEngine.ProcessQueue();
            _registry.RebuildAround(_context.Map, new TileCoord(_mapId, 3, Row));

            Assert.That(_registry.NetworkCount, Is.EqualTo(1));
            Assert.That(TotalMoles(), Is.EqualTo(before).Within(before * 1e-4f));
        }

        private void BuildLine(int first, int length)
        {
            var placed = new List<PlacedTileObject>();
            for (int x = first; x < first + length; x++)
                placed.Add(Pipe(x));
            foreach (PlacedTileObject pipe in placed)
                _context.Map.AdjacencyEngine.QueueCascadeFrom(pipe);
            _context.Map.AdjacencyEngine.ProcessQueue();

            ReagentRegistry reagents = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(
                "Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(_turf);
            _registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, AtmosGasTable.SpecificHeats(reagents));
            _registry.RebuildAll(_context.Map);
            Assert.AreEqual(1, _registry.NetworkCount, "one line");
            _observer = new AtmosPipeObserver(_context.Map, _registry);
            _context.Map.RegisterMutationObserver(_observer);
            _pipes = new AtmosPipeSimulation(_registry, cells, AtmosConstants.DefaultGasCount, _observer);
        }

        private PlacedTileObject Pipe(int x)
        {
            var go = new GameObject($"Pipe_{x}");
            _instantiated.Add(go);
            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();
            go.AddComponent<RupturablePipe>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.layer = TileLayer.PipeMiddle;
            Set(placed, "_tileObjectSo", so);
            Set(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            Set(placed, "_worldOrigin", new Vector2Int(x, Row));
            Set(placed, "_mapId", _mapId);
            Set(placed, "_dir", Direction.North);
            placed.transform.position = World(x);
            _context.Map.GetOrCreateTileLocation(TileLayer.PipeMiddle, World(x)).AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(_context.Map.transform);
            _placed[x] = placed;
            return placed;
        }

        private static Vector3 World(int x) => new(x, 0f, Row);

        private static void Fill(GasPipeNetworkRecord line, float kpa)
        {
            System.Array.Clear(line.Moles, 0, line.Moles.Length);
            line.Temperature = AtmosConstants.StandardTemperature;
            line.Moles[AtmosConstants.Nitrogen.Value] = 1f;
            float perMole = line.GetPressure(AtmosConstants.DefaultGasCount);
            line.Moles[AtmosConstants.Nitrogen.Value] = kpa / perMole;
        }

        private float TotalMoles() => _turf.GetTotalMoles() + _pipes.GetTotalMolesAcrossNetworks();

        private static void Set(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}
