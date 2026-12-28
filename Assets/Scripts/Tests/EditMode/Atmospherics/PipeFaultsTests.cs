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
    /// <summary>Pipes over their rating strain, burst and vent (atmospherics.md §8), on a real room with a line under it.</summary>
    public sealed class PipeFaultsTests
    {
        private const int RoomSize = 6;
        private const int Row = 3;
        private const float Tick = AtmosConstants.TickInterval;
        private const float Kelvin = AtmosConstants.StandardTemperature;

        private readonly List<GameObject> _instantiated = new();
        private TileMapTestUtilities.MapContext _context;
        private AtmosSimulation _turf;
        private AtmosPipeSimulation _pipes;
        private GasPipeNetworkRegistry _registry;
        private AtmosPipeObserver _observer;
        private int _mapId;
        private float _roll;

        [SetUp]
        public void SetUp()
        {
            _roll = 0f;
            _context = TileMapTestUtilities.CreateContext(_instantiated);
            _turf = AtmosTestFixtures.CreateSealedRoomSimulation(_context, RoomSize, out _mapId);
        }

        [TearDown]
        public void TearDown()
        {
            _turf?.Dispose();
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void AtTheRating_ItBurstsIn20Seconds_AndHigherIsFaster()
        {
            Assert.That(SecondsToBurst(PipeStress.RatingKpa * 1.001f), Is.EqualTo(20f).Within(0.5f));
            Assert.That(SecondsToBurst(PipeStress.RatingKpa * 2f), Is.EqualTo(10f).Within(0.5f));
            Assert.That(SecondsToBurst(PipeStress.RatingKpa * 50f), Is.EqualTo(5f).Within(0.5f), "at most four times as fast");
            Assert.That(PipeStress.StrainAfter(1f, PipeStress.RatingKpa, 40f), Is.Zero, "and 40 seconds to recover");
        }

        // A pump stops at 4,500 kPa, and a heater at its highest setting brings such a line to about 8,800.
        [TestCase(AtmosPortConstants.MaxTargetPressureKpa)]
        [TestCase(8800f)]
        public void OrdinaryMachines_NeverStrainALine(float kpa)
        {
            PipeFaults faults = BuildLine(4);
            Fill(Line(), kpa);
            Run(faults, 60f);
            Assert.That(faults.Entries, Is.Empty);
        }

        [Test]
        public void LineOverTheRating_StrainsOnePipe_WhichBursts()
        {
            PipeFaults faults = BuildLine(4);
            Fill(Line(), 12000f);

            Run(faults, 10f);
            Assert.That(faults.Entries.Count, Is.EqualTo(1));
            Assert.IsTrue(faults.Entries[0].Over);
            Assert.IsFalse(faults.Entries[0].Ruptured);

            Run(faults, 6f);
            Assert.That(faults.Entries.Count, Is.EqualTo(1));
            Assert.IsTrue(faults.Entries[0].Ruptured);
            Assert.That(faults.PendingBursts.Count, Is.EqualTo(1));
        }

        [Test]
        public void CollectIntact_ListsPipesThatCanTear_OnTheTilesAsked()
        {
            PipeFaults faults = BuildLine(4, deviceAt: 2);
            var pipes = new List<GasPipeSegmentKey>();
            faults.CollectIntact(_ => true, pipes);
            CollectionAssert.AreEquivalent(new[] { 1, 3, 4 }, pipes.Select(pipe => pipe.Coord.Grid.x), "a device can't tear");

            Assert.IsTrue(faults.Rupture(pipes.First(pipe => pipe.Coord.Grid.x == 3)));
            pipes.Clear();
            faults.CollectIntact(tile => tile.Grid.x > 1, pipes);
            CollectionAssert.AreEquivalent(new[] { 4 }, pipes.Select(pipe => pipe.Coord.Grid.x));
        }

        [Test]
        public void PressureGone_TheStrainDrains_AndIsForgotten()
        {
            PipeFaults faults = BuildLine(4);
            Fill(Line(), 12000f);
            Run(faults, 10f);
            float strain = faults.Entries[0].Strain;

            Fill(Line(), 1000f);
            Run(faults, 4f);
            Assert.IsFalse(faults.Entries[0].Over);
            Assert.That(faults.Entries[0].Strain, Is.EqualTo(strain - 0.1f).Within(0.02f));

            Run(faults, 40f);
            Assert.That(faults.Entries, Is.Empty);
        }

        [Test]
        public void Strain_SurvivesAnEditElsewhereOnTheLine()
        {
            PipeFaults faults = BuildLine(4);
            Fill(Line(), 12000f);
            Run(faults, 10f);
            GasPipeSegmentKey key = faults.Entries[0].Key;
            float strain = faults.Entries[0].Strain;
            GasPipeNetworkRecord before = Line();

            _context.Map.ClearTileObject(World(4), TileLayer.PipeMiddle, Direction.North);
            _observer.FlushPendingRebuilds();
            Assert.That(Line(), Is.Not.SameAs(before), "the edit replaced the line's record");
            Fill(Line(), 12000f);
            Run(faults, Tick);

            Assert.That(faults.Entries.Count, Is.EqualTo(1));
            Assert.That(faults.Entries[0].Key, Is.EqualTo(key));
            Assert.That(faults.Entries[0].Strain, Is.GreaterThan(strain));
        }

        [Test]
        public void RemovedPipe_TakesItsDamageWithIt()
        {
            PipeFaults faults = BuildLine(4);
            Assert.IsTrue(faults.Rupture(KeyAt(1)));
            _context.Map.ClearTileObject(World(1), TileLayer.PipeMiddle, Direction.North);
            _observer.FlushPendingRebuilds();
            Run(faults, Tick);
            Assert.That(faults.Entries, Is.Empty);
        }

        [Test]
        public void HeatExchangePipes_GiveWayTenTimesAsOften()
        {
            // One heat-exchange pipe, the junction it needs, and two plain ones.
            BuildLine(4, heatExchangeAt: 1, junctionAt: 2);
            int exchange = 0;
            const int rolls = 120;
            for (int i = 0; i < rolls; i++)
            {
                _roll = (i + 0.5f) / rolls;
                if (PickOnce().Grid.x == 1)
                    exchange++;
            }

            Assert.That(exchange, Is.EqualTo(100), "weight 10 of 10 + 1 + 1");
        }

        [Test]
        public void Devices_AndPipesWithoutAirAroundThem_NeverBurst()
        {
            // A line that runs through the wall at x = 0, with a device (no RupturablePipe) at x = 1.
            BuildLine(4, first: 0, deviceAt: 1);
            var picked = new HashSet<int>();
            for (int i = 0; i < 40; i++)
            {
                _roll = (i + 0.5f) / 40f;
                picked.Add(PickOnce().Grid.x);
            }

            Assert.That(picked, Is.EquivalentTo(new[] { 2, 3 }));
        }

        [Test]
        public void Rupture_EmptiesTheLineIntoTheRoom_AndConservesGasAndHeat()
        {
            PipeFaults faults = BuildLine(4);
            // The volume of a 40-pipe line, about what a station's loop has.
            Line().Volume = 20f;
            Fill(Line(), 12000f);
            float gasBefore = TotalMoles();
            var tile = new TileCoord(_mapId, 2, Row);

            Assert.IsTrue(faults.Rupture(KeyAt(2)));
            float seconds = 0f;
            while (seconds < 120f && Line().GetPressure(AtmosConstants.DefaultGasCount) - _turf.GetCellPressure(tile) > 1200f)
            {
                _turf.Tick(Tick);
                faults.Tick(Tick);
                seconds += Tick;
            }

            Debug.Log($"[pipe rupture] {Line().Volume} m³ line closed 90% of the gap in {seconds:F1} s");
            Assert.That(seconds, Is.InRange(10f, 30f));
            Assert.That(TotalMoles(), Is.EqualTo(gasBefore).Within(gasBefore * 0.001f));

            for (float t = 0f; t < 60f; t += Tick)
            {
                _turf.Tick(Tick);
                faults.Tick(Tick);
            }

            float room = _turf.GetCellPressure(new TileCoord(_mapId, 2, Row));
            Assert.That(Line().GetPressure(AtmosConstants.DefaultGasCount), Is.EqualTo(room).Within(room * 0.1f + 10f));
        }

        [Test]
        public void EmptyLine_TakesRoomAir()
        {
            PipeFaults faults = BuildLine(4);
            ForEachCell(coord => _turf.HoldCell(coord, Nitrogen(100f), Kelvin));
            Fill(Line(), 0f);
            float before = TotalMoles();
            Assert.IsTrue(faults.Rupture(KeyAt(2)));
            Run(faults, 20f);

            Assert.That(Line().GetTotalMoles(AtmosConstants.DefaultGasCount), Is.GreaterThan(1f));
            Assert.That(TotalMoles(), Is.EqualTo(before).Within(before * 0.001f));
            Assert.That(faults.Entries[0].FlowMolesPerSecond, Is.Zero, "no jet while air goes in");
        }

        [Test]
        public void Repaired_ItHoldsPressureAgain()
        {
            PipeFaults faults = BuildLine(4);
            Assert.IsTrue(faults.Rupture(KeyAt(2)));
            Assert.IsFalse(faults.Repair(new TileCoord(_mapId, 1, Row), TileLayer.PipeMiddle), "another pipe");
            Assert.IsTrue(faults.Repair(new TileCoord(_mapId, 2, Row), TileLayer.PipeMiddle));

            Fill(Line(), 5000f);
            float before = Line().GetTotalMoles(AtmosConstants.DefaultGasCount);
            Run(faults, 10f);
            Assert.That(Line().GetTotalMoles(AtmosConstants.DefaultGasCount), Is.EqualTo(before).Within(0.01f));
        }

        // The event director's gas leak (event-director.md §5): a limited charge, with the line's own gas untouched meanwhile.
        [Test]
        public void ACharge_PoursOutOverItsTime_BeforeTheLine_AndWeldingStopsIt()
        {
            PipeFaults faults = BuildLine(4);
            Fill(Line(), 2000f);
            float held = Line().GetTotalMoles(AtmosConstants.DefaultGasCount);
            GasPipeSegmentKey pipe = Line().Segments.First();
            Assert.IsTrue(faults.RuptureWithCharge(pipe, AtmosConstants.Plasma, 100f, 20f));

            Run(faults, 10f);
            Assert.That(_turf.GetMoles(pipe.Coord, AtmosConstants.Plasma), Is.EqualTo(50f).Within(1f));
            Assert.That(Line().GetTotalMoles(AtmosConstants.DefaultGasCount), Is.EqualTo(held).Within(0.01f));
            Assert.That(faults.Entries.Single().Gas, Is.EqualTo((byte)AtmosConstants.Plasma.Value), "the jet has its colour");

            Assert.IsTrue(faults.Repair(pipe.Coord, pipe.Layer));
            Assert.IsFalse(faults.IsRuptured(pipe));
            Run(faults, 10f);
            Assert.That(_turf.GetMoles(pipe.Coord, AtmosConstants.Plasma), Is.EqualTo(50f).Within(1f));

            Assert.IsTrue(faults.RuptureWithCharge(pipe, AtmosConstants.Plasma, 100f, 20f));
            Run(faults, 30f);
            Assert.That(_turf.GetMoles(pipe.Coord, AtmosConstants.Plasma), Is.EqualTo(150f).Within(1f), "no more than the charge");
            Assert.That(Line().GetTotalMoles(AtmosConstants.DefaultGasCount), Is.LessThan(held), "then the line empties as from any tear");
        }

        private static float SecondsToBurst(float kpa)
        {
            float strain = 0f;
            float seconds = 0f;
            while (strain < 1f && seconds < 100f)
            {
                strain = PipeStress.StrainAfter(strain, kpa, Tick);
                seconds += Tick;
            }

            return seconds;
        }

        private TileCoord PickOnce()
        {
            var faults = new PipeFaults(_pipes, _context.Map, () => _roll);
            Fill(Line(), 12000f);
            faults.Tick(Tick);
            return faults.Entries.Single().Key.Coord;
        }

        private static void Run(PipeFaults faults, float seconds)
        {
            for (float t = 0f; t < seconds - 0.5f * Tick; t += Tick)
                faults.Tick(Tick);
        }

        private PipeFaults BuildLine(int length, int first = 1, int heatExchangeAt = -1, int junctionAt = -1, int deviceAt = -1)
        {
            var placed = new List<PlacedTileObject>();
            for (int x = first; x < first + length; x++)
                placed.Add(Pipe(x, x == heatExchangeAt, x == junctionAt, x == deviceAt));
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
            return new PipeFaults(_pipes, _context.Map, () => _roll);
        }

        private PlacedTileObject Pipe(int x, bool heatExchange, bool junction, bool device)
        {
            var go = new GameObject($"Pipe_{x}");
            _instantiated.Add(go);
            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();
            if (heatExchange)
                go.AddComponent<HeatExchangePipe>();
            if (junction)
                go.AddComponent<HeatExchangeJunction>();
            if (!device && !junction)
                go.AddComponent<RupturablePipe>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.layer = TileLayer.PipeMiddle;
            Set(placed, "_tileObjectSo", so);
            Set(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            Set(placed, "_worldOrigin", new Vector2Int(x, Row));
            Set(placed, "_mapId", _mapId);
            Set(placed, "_dir", junction ? Direction.West : Direction.North);
            placed.transform.position = World(x);
            _context.Map.GetOrCreateTileLocation(TileLayer.PipeMiddle, World(x)).AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(_context.Map.transform);
            return placed;
        }

        private static Vector3 World(int x) => new(x, 0f, Row);

        private GasPipeSegmentKey KeyAt(int x) =>
            _registry.NetworkRecords.SelectMany(line => line.Segments).Single(key => key.Coord.Grid.x == x);

        private GasPipeNetworkRecord Line() => _registry.NetworkRecords.Single();

        private static void Fill(GasPipeNetworkRecord line, float kpa)
        {
            System.Array.Clear(line.Moles, 0, line.Moles.Length);
            line.Temperature = Kelvin;
            line.Moles[AtmosConstants.Nitrogen.Value] = 1f;
            float perMole = line.GetPressure(AtmosConstants.DefaultGasCount);
            line.Moles[AtmosConstants.Nitrogen.Value] = kpa / perMole;
        }

        private static float[] Nitrogen(float moles)
        {
            float[] gases = new float[AtmosConstants.DefaultGasCount];
            gases[AtmosConstants.Nitrogen.Value] = moles;
            return gases;
        }

        private void ForEachCell(System.Action<TileCoord> visit)
        {
            for (int x = 1; x <= RoomSize; x++)
            {
                for (int z = 1; z <= RoomSize; z++)
                    visit(new TileCoord(_mapId, x, z));
            }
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
