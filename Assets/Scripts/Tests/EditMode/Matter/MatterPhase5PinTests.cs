using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Phase 5's pins (2026-12_matter-model.md, `pins`), taken on the code before the ledger: the heat-scale sweep (Decision 62
    /// must hold every kelvin and mole), the moles and joules a pump, a scrubber, a vent and a canister valve move between pipes,
    /// canister and turf, a litre's drying time in a sealed 5 × 5 room, and how fast water boils off a floor.
    /// </summary>
    public sealed class MatterPhase5PinTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const string CanisterFolder = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/";

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;
        private float[] _heats;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
            _registry.Initialize();
            _heats = AtmosGasTable.SpecificHeats(_registry);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject made in _objects)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _objects.Clear();
        }

        // A plasma fire in a sealed 5 x 5 room, recorded at 2 s and 10 s.
        [Test]
        public void HeatSweep_AFire()
        {
            const int size = 5;
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = SealedRoom(context, size, size, out int map);
            AtmosTestFixtures.IgnitePlasmaFire(sim, AtmosTestFixtures.InteriorCoord(map, size), plasmaMoles: 10f, oxygenMoles: 40f);

            var sweep = new MatterSweep("fire");
            Run(sim, 2f);
            sweep.Cells("2s", sim, map, size + 2, size + 2);
            Run(sim, 8f);
            sweep.Cells("10s", sim, map, size + 2, size + 2);
            sweep.Check();
        }

        // Conduction across an 8 x 8 room: a hot corner, a cold corner and a CO2-heavy middle, recorded at 5 s and 30 s.
        [Test]
        public void HeatSweep_Conduction()
        {
            const int size = 8;
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = SealedRoom(context, size, size, out int map);
            sim.SetTemperature(new TileCoord(map, 1, 1), 600f);
            sim.SetTemperature(new TileCoord(map, 8, 8), 150f);
            sim.DebugAddMoles(new TileCoord(map, 4, 5), AtmosConstants.CarbonDioxide, 30f);
            sim.SetTemperature(new TileCoord(map, 4, 5), 330f);

            var sweep = new MatterSweep("conduction");
            Run(sim, 5f);
            sweep.Cells("5s", sim, map, size + 2, size + 2);
            Run(sim, 25f);
            sweep.Cells("30s", sim, map, size + 2, size + 2);
            sweep.Check();
        }

        // A hot pipe network pumped down into a room through a vent while a scrubber takes CO2 back, recorded at 10 s.
        [Test]
        public void HeatSweep_PipePumpDown()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = SealedRoom(context, 6, 6, out int map);
            PlacedTileObject vent = Pipe(context, new Vector2Int(2, 2), TileLayer.PipeMiddle);
            PlacedTileObject scrub = Pipe(context, new Vector2Int(5, 5), TileLayer.PipeLeft);
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, _heats);
            registry.RebuildAll(context.Map);
            Assert.That(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(vent), out GasPipeNetworkId ventId, out GasPipeNetworkRecord ventLine), Is.True);
            Assert.That(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(scrub), out GasPipeNetworkId scrubId, out _), Is.True);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(sim);
            var pipes = new AtmosPipeSimulation(registry, cells, AtmosConstants.DefaultGasCount, new AtmosPipeObserver(context.Map, registry));
            ventLine.Moles[AtmosConstants.Nitrogen.Value] = 200f;
            ventLine.Moles[AtmosConstants.CarbonDioxide.Value] = 60f;
            ventLine.Temperature = 450f;
            sim.SetTemperature(new TileCoord(map, 2, 2), 450f);

            var sweep = new MatterSweep("pipes");
            for (float passed = 0f; passed < 10f; passed += AtmosConstants.TickInterval)
            {
                Vent(pipes, ventId, ventLine, new TileCoord(map, 2, 2), 8f);
                pipes.TryTransferMoles(scrubId, AtmosConstants.CarbonDioxide, 1.5f, new TileCoord(map, 5, 5), PipeTransferDirection.ToNetwork, out _);
                sim.Tick(AtmosConstants.TickInterval);
            }

            sweep.Cells("10s", sim, map, 8, 8);
            sweep.Line("vent", ventLine);
            Assert.That(registry.TryGetNetwork(scrubId, out GasPipeNetworkRecord scrubLine), Is.True);
            sweep.Line("scrub", scrubLine);
            sweep.Check();
        }

        // A 6 x 6 room with a hot plasma pocket, one wall gone to space, recorded at 1 s and 6 s.
        [Test]
        public void HeatSweep_Breach()
        {
            const int size = 6;
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = SealedRoom(context, size, size, out int map);
            sim.DebugAddMoles(new TileCoord(map, 2, 3), AtmosConstants.Plasma, 20f);
            sim.SetTemperature(new TileCoord(map, 2, 3), 340f);
            sim.SetTemperature(new TileCoord(map, 5, 5), 250f);
            context.Construction.TryClearTile(new Vector3(size + 1, 0, size / 2), TileLayer.Turf, Direction.North);
            sim.QueueCellRefresh(new TileCoord(map, size + 1, size / 2));

            var sweep = new MatterSweep("breach");
            Run(sim, 1f);
            sweep.Cells("1s", sim, map, size + 2, size + 2);
            Run(sim, 5f);
            sweep.Cells("6s", sim, map, size + 2, size + 2);
            sweep.Check();
        }

        // Moles across turf, two pipe lines and a canister through a pressure pump, a scrubber, a vent and a canister valve: they
        // hold. Joules drift (a line takes its tiles' mean temperature each tick); the totals are pinned, and since Decision 73
        // the drift balances against the structure account.
        [Test]
        public void PipesCanisterAndTurf_ConserveMoles_AndPinTheirJoules()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = SealedRoom(context, 8, 8, out int map);
            PlacedTileObject scrubPipe = Pipe(context, new Vector2Int(2, 2), TileLayer.PipeLeft);
            PlacedTileObject ventPipe = Pipe(context, new Vector2Int(7, 7), TileLayer.PipeMiddle);
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, _heats);
            registry.RebuildAll(context.Map);
            Assert.That(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(scrubPipe), out GasPipeNetworkId scrubId, out GasPipeNetworkRecord scrubLine), Is.True);
            Assert.That(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(ventPipe), out GasPipeNetworkId ventId, out GasPipeNetworkRecord ventLine), Is.True);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(sim);
            var pipes = new AtmosPipeSimulation(registry, cells, AtmosConstants.DefaultGasCount, new AtmosPipeObserver(context.Map, registry));
            GasCanister canister = Canister(context, "CanisterPlasma", new Vector2Int(4, 4));
            canister.ServerSetReleasePressure(140f);
            canister.ServerSetValveOpen(true);
            var scrubCell = new TileCoord(map, 2, 2);
            var ventCell = new TileCoord(map, 7, 7);
            sim.DebugAddMoles(scrubCell, AtmosConstants.CarbonDioxide, 40f);

            float moles = Moles(sim, pipes, canister);
            float joules = Joules(sim, registry, canister);
            for (float passed = 0f; passed < 20f; passed += AtmosConstants.TickInterval)
            {
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                pipes.TryTransferMoles(scrubId, AtmosConstants.CarbonDioxide, 2f, scrubCell, PipeTransferDirection.ToNetwork, out _);
                pipes.TryTransferMoles(scrubId, AtmosConstants.Plasma, 1f, scrubCell, PipeTransferDirection.ToNetwork, out _);
                float pumped = AtmosPumpController.ComputePressureMoles(scrubLine.GetPressure(AtmosConstants.DefaultGasCount), ventLine,
                    300, 100f, 450f, AtmosConstants.TickInterval, out _, out _);
                registry.MoveGas(scrubLine, ventLine, pumped);
                Vent(pipes, ventId, ventLine, ventCell, 1.5f);
                sim.Tick(AtmosConstants.TickInterval);
                pipes.Tick(AtmosConstants.TickInterval);
            }

            MatterPin.Near("ledger.moles", Moles(sim, pipes, canister), moles, 0.05f);
            MatterPin.NearAll(0.05f,
                // Decision 62 moved both by its factor: 42,991,852 and 42,991,876 before.
                ("ledger.joules.before", joules, 42991852f * 1.2673513f),
                ("ledger.joules.after", Joules(sim, registry, canister), 42991876f * 1.2673513f),
                ("ledger.canister.moles", canister.Contents.TotalMoles, 2618.8645f));
            // Decision 73: the drift is the heat the lines took from their tiles' structure, booked to its account.
            MatterPin.Within("ledger.structure.balance", (float)((double)Joules(sim, registry, canister)
                + cells.Ledger.AccountJoules(MatterAccount.Structure) - joules), 0f, 64f);
            MatterPin.Within("ledger.scrub.moles", scrubLine.GetTotalMoles(AtmosConstants.DefaultGasCount), 0f, 0.01f);
            MatterPin.Within("ledger.vent.moles", ventLine.GetTotalMoles(AtmosConstants.DefaultGasCount), 0f, 0.01f);
        }

        // A litre in a sealed 5 x 5 room dries in the one-tile pin's 147 s, and a second litre after it too (Decision 80).
        [Test]
        public void ALitreInASealedRoom_DriesInItsPinnedTime_AndASecondToo()
        {
            var kinds = new FloorLiquidKinds(_registry.Definitions);
            var terrain = new FakeFloorTerrain();
            var catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            using var tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), kinds.Traits, catalog.FilmLitres, catalog.Flow, catalog.WindFrom, catalog.WindPull);
            terrain.Floor(0, 0, 4, 4);
            terrain.WallRing(-1, -1, 5, 5);
            Assert.That(kinds.TryGetKind("water", out byte water), Is.True);
            var middle = new TileCoord(0, 2, 2);

            Assert.That(tiles.Pour(middle, Vector2.zero, 0f, new FloorLiquidMix(water, 1f)), Is.True);
            MatterPin.Within("dry.room.first", DrySeconds(tiles), 147f, 1f);
            Assert.That(tiles.Pour(middle, Vector2.zero, 0f, new FloorLiquidMix(water, 1f)), Is.True);
            MatterPin.Within("dry.room.second", DrySeconds(tiles), 147f, 1f);
        }

        // Seconds a floor's water takes to boil off in air at a fixed temperature (FloorLiquidHeatTests' boil, at 0.2 s). Moved
        // by phase-changes (Decision 69): boiling takes its latent heat, and the air's heat reaches the liquid slower than #1786's
        // rate, so 6.2, 4.8 and 10 s became the times below (owner question in the effort doc).
        [TestCase(2f, 400f, 33f)]
        [TestCase(1f, 380f, 88f)]
        [TestCase(10f, 600f, 14.8f)]
        public void WaterOnAHotFloor_BoilsOffAsItDoesToday(float litres, float kelvin, float seconds)
        {
            var kinds = new FloorLiquidKinds(_registry.Definitions);
            var terrain = new FakeFloorTerrain();
            using var tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), kinds.Traits, 1.2f, 0.12f);
            terrain.Floor(0, 0, 0, 0);
            terrain.WallRing(-1, -1, 1, 1);
            Assert.That(kinds.TryGetKind("water", out byte water), Is.True);
            var points = new FloorLiquidPoints[kinds.Traits.Count];
            for (int kind = 0; kind < points.Length; kind++)
            {
                points[kind] = FloorLiquidPoints.Water;
            }

            var heat = new FloorLiquidHeat(tiles, kinds.Traits, points, new HotAir(kelvin));
            var tile = new TileCoord(0, 0, 0);
            Assert.That(tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(water, litres)), Is.True);

            float passed = 0f;
            while (passed < 120f && tiles.LitresAt(tile) > 0f)
            {
                heat.Feel(0.2f);
                passed += 0.2f;
            }

            MatterPin.Within($"boil.{litres}L.{kelvin}K", passed, seconds, 0.21f);
        }

        private AtmosSimulation SealedRoom(TileMapTestUtilities.MapContext context, int width, int depth, out int map)
        {
            TileMapTestUtilities.BuildWalledRoom(context, 0, 0, width, depth);
            map = context.Map.MapId;
            var sim = new AtmosSimulation(context.Query, map, AtmosConstants.DefaultGasCount, _heats, AtmosGasTable.MolarMasses(_registry),
                AtmosGasReactions.From(new RecipeTable(_registry, _registry.Recipes), _registry));
            for (int chunkX = 0; chunkX * AtmosConstants.ChunkSize < width + 2; chunkX++)
            {
                for (int chunkZ = 0; chunkZ * AtmosConstants.ChunkSize < depth + 2; chunkZ++)
                {
                    sim.CreateChunk(new TileChunkRef
                    {
                        MapId = map,
                        ChunkKey = new Vector2Int(chunkX, chunkZ),
                        Origin = new Vector3(chunkX * AtmosConstants.ChunkSize, 0f, chunkZ * AtmosConstants.ChunkSize),
                    });
                }
            }

            for (int x = 0; x < width + 2; x++)
            {
                for (int z = 0; z < depth + 2; z++)
                {
                    sim.UpdateCell(new TileCoord(map, x, z));
                }
            }

            return sim;
        }

        private static void Run(AtmosSimulation sim, float seconds)
        {
            int ticks = Mathf.RoundToInt(seconds / AtmosConstants.TickInterval);
            for (int tick = 0; tick < ticks; tick++)
            {
                sim.Tick(AtmosConstants.TickInterval);
            }
        }

        // A vent's release: up to this many moles of the line's mix onto its tile, each gas by its share.
        private static void Vent(AtmosPipeSimulation pipes, GasPipeNetworkId id, GasPipeNetworkRecord line, TileCoord cell, float budget)
        {
            float total = line.GetTotalMoles(AtmosConstants.DefaultGasCount);
            if (total <= 0f)
            {
                return;
            }

            budget = Mathf.Min(budget, total);
            for (int gas = 0; gas < AtmosConstants.DefaultGasCount; gas++)
            {
                float share = line.Moles[gas];
                if (share > 0f)
                {
                    pipes.TryTransferMoles(id, new GasId((ushort)gas), budget * share / total, cell, PipeTransferDirection.ToTurf, out _);
                }
            }
        }

        private static float Moles(AtmosSimulation sim, AtmosPipeSimulation pipes, GasCanister canister) =>
            sim.GetTotalMoles() + pipes.GetTotalMolesAcrossNetworks() + canister.Contents.TotalMoles;

        private float Joules(AtmosSimulation sim, GasPipeNetworkRegistry registry, GasCanister canister)
        {
            float joules = sim.GetTotalThermalEnergy();
            foreach (GasPipeNetworkRecord line in registry.NetworkRecords)
            {
                joules += line.GetHeatCapacity(_heats, AtmosConstants.DefaultGasCount) * line.Temperature;
            }

            CanisterContents contents = canister.Contents;
            for (int gas = 0; gas < contents.Moles.Length; gas++)
            {
                joules += contents.Moles[gas] * _heats[gas] * contents.Temperature;
            }

            return joules;
        }

        private static float DrySeconds(FloorLiquidTiles tiles)
        {
            float passed = 0f;
            while (passed < 2000f && tiles.Count > 0)
            {
                tiles.Age(1f);
                passed++;
            }

            return passed;
        }

        private PlacedTileObject Pipe(TileMapTestUtilities.MapContext context, Vector2Int at, TileLayer layer)
        {
            var go = new GameObject($"Pipe_{at}_{layer}");
            _objects.Add(go);
            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.specificType = TileObjectSpecificType.None;
            so.layer = layer;
            SetField(placed, "_tileObjectSo", so);
            SetField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetField(placed, "_worldOrigin", at);
            SetField(placed, "_mapId", 0);
            var position = new Vector3(at.x, 0f, at.y);
            placed.transform.position = position;
            context.Map.GetOrCreateTileLocation(layer, position).AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(context.Map.transform);
            return placed;
        }

        private GasCanister Canister(TileMapTestUtilities.MapContext context, string prefabName, Vector2Int at)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CanisterFolder + prefabName + ".prefab");
            Assert.That(prefab, Is.Not.Null, prefabName);
            GameObject go = Object.Instantiate(prefab, new Vector3(at.x, 0f, at.y), Quaternion.identity);
            _objects.Add(go);
            PlacedTileObject placed = go.GetComponent<PlacedTileObject>();
            SetField(placed, "_mapId", context.Map.MapId);
            SetField(placed, "_worldOrigin", at);
            var canister = go.GetComponent<GasCanister>();
            canister.ServerInitialize();
            return canister;
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(target, value);
        }

        private sealed class HotAir : IFloorLiquidAir
        {
            private readonly float _kelvin;

            public HotAir(float kelvin) => _kelvin = kelvin;

            public float TemperatureAt(TileCoord tile) => _kelvin;

            public float OxygenAt(TileCoord tile) => 20f;

            public float PressureAt(TileCoord tile) => 101.325f;

            public Vector2 WindAt(TileCoord tile) => Vector2.zero;

            public void Burnt(TileCoord tile, float litres)
            {
            }
        }
    }

    /// <summary>
    /// Every cell's kelvin and moles in a sweep, against a recorded file beside the tests (<c>Matter/Pins</c>). A missing file is
    /// written and the test fails once, so a recording is always committed on purpose.
    /// </summary>
    internal sealed class MatterSweep
    {
        // The sweep was recorded on the core four, before water vapour (Decision 74); the fifth slot stays empty in it.
        private const int PinnedGases = 4;

        // Relative tolerance on every value, with a floor in its own unit (kelvin or moles) for values near zero.
        private const float Relative = 5e-4f;
        private const float Floor = 1e-3f;

        private readonly string _name;
        private readonly List<(string Key, float Value)> _values = new();

        public MatterSweep(string name) => _name = name;

        private static string Folder => Path.Combine(Application.dataPath, "Scripts/Tests/EditMode/Matter/Pins");

        public void Cells(string when, AtmosSimulation sim, int map, int width, int depth)
        {
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < depth; z++)
                {
                    var coord = new TileCoord(map, x, z);
                    if (!sim.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info))
                    {
                        continue;
                    }

                    _values.Add(($"{when}.{x},{z}.K", info.Temperature));
                    for (int gas = 0; gas < PinnedGases; gas++)
                    {
                        _values.Add(($"{when}.{x},{z}.g{gas}", sim.GetMoles(coord, new GasId((ushort)gas))));
                    }
                }
            }
        }

        /// <summary>One value of a recording that isn't a room's cells (phase 6's burn, fuel-fire and recipe grids).</summary>
        public void Value(string key, float value) => _values.Add((key, value));

        public void Line(string name, GasPipeNetworkRecord line)
        {
            _values.Add(($"{name}.K", line.Temperature));
            for (int gas = 0; gas < PinnedGases; gas++)
            {
                _values.Add(($"{name}.g{gas}", line.Moles[gas]));
            }
        }

        public void Check()
        {
            string path = Path.Combine(Folder, $"heat_sweep_{_name}.txt");
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Folder);
                var text = new StringBuilder();
                foreach ((string key, float value) in _values)
                {
                    text.Append(key).Append(' ').AppendLine(value.ToString("R", CultureInfo.InvariantCulture));
                }

                File.WriteAllText(path, text.ToString());
                Assert.Fail($"Recorded {_values.Count} values to {path}: commit it and run again.");
            }

            var recorded = new Dictionary<string, float>();
            foreach (string line in File.ReadAllLines(path))
            {
                int space = line.IndexOf(' ');
                if (space > 0)
                {
                    recorded[line.Substring(0, space)] = float.Parse(line.Substring(space + 1), CultureInfo.InvariantCulture);
                }
            }

            Assert.That(_values.Count, Is.EqualTo(recorded.Count), $"{_name}: the sweep's cells changed");
            int wrong = 0;
            var report = new StringBuilder();
            foreach ((string key, float value) in _values)
            {
                Assert.That(recorded.TryGetValue(key, out float expected), Is.True, $"{_name}: {key} not recorded");
                if (Mathf.Abs(value - expected) > Mathf.Max(Floor, Mathf.Abs(expected) * Relative))
                {
                    wrong++;
                    if (wrong <= 12)
                    {
                        report.AppendLine($"{key}: {value:R}, recorded {expected:R}");
                    }
                }
            }

            TestContext.WriteLine($"[matter-pin] sweep.{_name}: {_values.Count} values, {wrong} moved");
            Assert.That(wrong, Is.Zero, $"{_name}: {wrong} of {_values.Count} values moved\n{report}");
        }
    }
}
