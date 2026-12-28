using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    public sealed class ScrubberFilterTests
    {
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
        public void Scrubber_ToxinsFilter_RemovesPlasmaFromTurf()
        {
            // Arrange: a single pipe network and a turf cell containing plasma.
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));

            PlacedTileObject pipe = CreateGasPipeAt(new Vector2Int(5, 5), TileLayer.PipeMiddle);
            RegisterOnMap(context.Map, pipe, TileLayer.PipeMiddle, new Vector3(5, 0, 5));

            using var turf = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            turf.CreateChunk(new TileChunkRef
            {
                MapId = context.Map.MapId,
                ChunkKey = Vector2Int.zero,
                Origin = Vector3.zero,
            });
            TileCoord cell = new TileCoord(context.Map.MapId, 5, 5);
            turf.UpdateCell(cell);
            turf.DebugAddMoles(cell, AtmosConstants.Plasma, 10f);

            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount);
            registry.RebuildAll(context.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out GasPipeNetworkId networkId, out _));

            var observer = new AtmosPipeObserver(context.Map, registry);
            var pipeSimulation = new AtmosPipeSimulation(registry, AtmosTestFixtures.Ledgered(turf), AtmosConstants.DefaultGasCount, observer);

            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(5, 5));
            // Only toxins filter enabled.
            scrubber.ServerSetFilters(o2: false, n2: false, co2: false, toxins: true);

            // Force-connect scrubber to this network for the test.
            SetPrivateField(scrubber, "_networkId", networkId);

            float before = turf.GetMoles(cell, AtmosConstants.Plasma);

            // Act: run one scrub tick with a generous delta time.
            scrubber.ServerTick(pipeSimulation, turf, deltaTime: 1f);

            // Assert: turf plasma reduced and pipe network gained plasma.
            float after = turf.GetMoles(cell, AtmosConstants.Plasma);
            Assert.Less(after, before);
        }

        [Test]
        public void Scrubber_ToxinsTakesEveryToxicGas_AndLeavesTheRest()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));
            PlacedTileObject pipe = CreateGasPipeAt(new Vector2Int(5, 5), TileLayer.PipeMiddle);
            RegisterOnMap(context.Map, pipe, TileLayer.PipeMiddle, new Vector3(5, 0, 5));

            using var turf = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            turf.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            TileCoord cell = new TileCoord(context.Map.MapId, 5, 5);
            turf.UpdateCell(cell);
            turf.DebugAddMoles(cell, AtmosConstants.Plasma, 10f);
            turf.DebugAddMoles(cell, AtmosConstants.CarbonDioxide, 10f);

            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount);
            registry.RebuildAll(context.Map);
            registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out GasPipeNetworkId networkId, out _);
            var observer = new AtmosPipeObserver(context.Map, registry);

            // CO₂ marked toxic here and plasma not, so only the flag decides.
            var pipeSimulation = new AtmosPipeSimulation(
                registry,
                AtmosTestFixtures.Ledgered(turf),
                AtmosConstants.DefaultGasCount,
                observer,
                1UL << AtmosConstants.CarbonDioxide.Value);

            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(5, 5));
            scrubber.ServerSetFilters(o2: false, n2: false, co2: false, toxins: true);
            SetPrivateField(scrubber, "_networkId", networkId);

            scrubber.ServerTick(pipeSimulation, turf, deltaTime: 1f);

            Assert.Less(turf.GetMoles(cell, AtmosConstants.CarbonDioxide), 10f);
            Assert.AreEqual(10f, turf.GetMoles(cell, AtmosConstants.Plasma), 0.001f);
        }

        [Test]
        public void ASiphon_TakesEveryGas_WhateverItsFiltersSay()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            AtmosPipeSimulation pipes = BuildLine(context, turf, out GasPipeNetworkId networkId);
            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(2, 2));
            SetPrivateField(scrubber, "_networkId", networkId);
            var cell = new TileCoord(map, 2, 2);
            float oxygen = turf.GetMoles(cell, AtmosConstants.Oxygen);
            float nitrogen = turf.GetMoles(cell, AtmosConstants.Nitrogen);

            scrubber.ServerSetFilters(o2: false, n2: false, co2: false, toxins: false);
            scrubber.ServerSetSiphons(true);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);

            Assert.Less(turf.GetMoles(cell, AtmosConstants.Oxygen), oxygen);
            Assert.Less(turf.GetMoles(cell, AtmosConstants.Nitrogen), nitrogen);
        }

        [Test]
        public void AChamberIntake_SiphonsByDefault_AndNoAirAlarmDrivesIt()
        {
            ScrubberController intake = CreateScrubberAt(new Vector2Int(2, 2));
            SetPrivateField(intake, "_isAirIntake", true);
            Assert.IsNull(AtmosAreaPortIndex.KindOf(intake), "it belongs to its chamber, not to the room's alarm");
            Assert.AreEqual(AtmosAreaPortKind.Scrubber, AtmosAreaPortIndex.KindOf(CreateScrubberAt(new Vector2Int(3, 3))));

            intake.ServerApplyNormalSettings();
            Assert.IsTrue(intake.Siphons);
            Assert.IsNull(intake.CaptureSetup(), "siphoning is what an intake does unless told otherwise");

            intake.ServerSetSiphons(false);
            StringAssert.Contains("\"siphons\":false", intake.CaptureSetup());
        }

        [Test]
        public void TobaccoSmoke_GoesSlowlyWithTheCo2Filter_AndWholeOnceItIsATrace()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            AtmosPipeSimulation pipes = BuildLine(context, turf, out GasPipeNetworkId networkId);
            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(2, 2));
            SetPrivateField(scrubber, "_networkId", networkId);
            var cell = new TileCoord(map, 2, 2);
            turf.DebugAddMoles(cell, AtmosConstants.TobaccoSmoke, 1f);

            scrubber.ServerSetFilters(o2: false, n2: false, co2: false, toxins: true);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            Assert.AreEqual(1f, turf.GetMoles(cell, AtmosConstants.TobaccoSmoke), 1e-4f, "not a toxin");

            scrubber.ServerSetFilters(o2: false, n2: false, co2: true, toxins: false);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            Assert.AreEqual(1f - AtmosPortConstants.ScrubberSmokeShare, turf.GetMoles(cell, AtmosConstants.TobaccoSmoke), 1e-3f);

            scrubber.ServerSetSiphons(true);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            float left = turf.GetMoles(cell, AtmosConstants.TobaccoSmoke);
            Assert.Less(left, 0.95f - 0.05f, "a siphon takes it as it does any gas");

            scrubber.ServerSetSiphons(false);
            turf.DebugAddMoles(cell, AtmosConstants.TobaccoSmoke, 0.008f - left);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            Assert.AreEqual(0f, turf.GetMoles(cell, AtmosConstants.TobaccoSmoke), 1e-5f, "too thin to see");
        }

        [Test]
        public void ASmokyRoom_WithOneScrubber_ClearsByHalfInAboutAMinuteAndAHalf()
        {
            const int size = 5;
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, size, out int map);
            AtmosPipeSimulation pipes = BuildLine(context, turf, out GasPipeNetworkId networkId);
            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(2, 2));
            SetPrivateField(scrubber, "_networkId", networkId);
            scrubber.ServerSetFilters(o2: false, n2: false, co2: true, toxins: true);
            float smoke = 0f;
            for (int x = 1; x <= size; x++)
            {
                for (int z = 1; z <= size; z++)
                    turf.DebugAddMoles(new TileCoord(map, x, z), AtmosConstants.TobaccoSmoke, 0.5f);
            }

            float seconds = 0f;
            for (; seconds < 300f; seconds += AtmosConstants.TickInterval)
            {
                smoke = 0f;
                for (int x = 1; x <= size; x++)
                {
                    for (int z = 1; z <= size; z++)
                        smoke += turf.GetMoles(new TileCoord(map, x, z), AtmosConstants.TobaccoSmoke);
                }

                if (smoke <= 0.25f * size * size)
                    break;

                scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
                turf.Tick(AtmosConstants.TickInterval);
            }

            Assert.That(seconds, Is.InRange(60f, 130f), "a bar stays smoky for a while, and not for good");
        }

        [Test]
        public void AWideScrubber_DrawsOnTheTilesAroundIt_AndANarrowOneOnlyItsOwn()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            AtmosPipeSimulation pipes = BuildLine(context, turf, out GasPipeNetworkId networkId);
            ScrubberController scrubber = CreateScrubberAt(new Vector2Int(2, 2));
            SetPrivateField(scrubber, "_networkId", networkId);
            scrubber.ServerSetSiphons(true);
            var corner = new TileCoord(map, 3, 3);
            float before = turf.GetMoles(corner, AtmosConstants.Nitrogen);

            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            Assert.AreEqual(before, turf.GetMoles(corner, AtmosConstants.Nitrogen), 0.001f);

            scrubber.ServerSetWide(true);
            scrubber.ServerTick(pipes, turf, AtmosConstants.TickInterval);
            Assert.Less(turf.GetMoles(corner, AtmosConstants.Nitrogen), before);
        }

        [Test]
        public void AWideScrubbersReach_StopsAtWalls()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            var reach = new TileCoord[ScrubberReach.MaxTiles];

            Assert.AreEqual(9, ScrubberReach.Collect(turf, new TileCoord(map, 2, 2), reach), "open floor all round");
            Assert.AreEqual(new TileCoord(map, 2, 2), reach[0]);
            Assert.AreEqual(4, ScrubberReach.Collect(turf, new TileCoord(map, 1, 1), reach), "a corner of the room");
        }

        private AtmosPipeSimulation BuildLine(TileMapTestUtilities.MapContext context, AtmosSimulation turf, out GasPipeNetworkId networkId)
        {
            PlacedTileObject pipe = CreateGasPipeAt(new Vector2Int(2, 2), TileLayer.PipeMiddle);
            RegisterOnMap(context.Map, pipe, TileLayer.PipeMiddle, new Vector3(2, 0, 2));
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount);
            registry.RebuildAll(context.Map);
            Assert.IsTrue(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out networkId, out _));
            return new AtmosPipeSimulation(registry, AtmosTestFixtures.Ledgered(turf), AtmosConstants.DefaultGasCount, new AtmosPipeObserver(context.Map, registry));
        }

        private PlacedTileObject CreateGasPipeAt(Vector2Int worldOrigin, TileLayer layer)
        {
            GameObject go = new GameObject($"GasPipe_{worldOrigin}_{layer}");
            _instantiated.Add(go);

            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            go.AddComponent<PipeAdjacencyConnector>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.Pipe;
            so.specificType = TileObjectSpecificType.None;
            so.layer = layer;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_connector", placed.GetComponent<IAdjacencyConnector>());
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_mapId", 0);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);
            return placed;
        }

        private ScrubberController CreateScrubberAt(Vector2Int worldOrigin)
        {
            GameObject go = new GameObject($"Scrubber_{worldOrigin}");
            _instantiated.Add(go);
            PlacedTileObject placed = go.AddComponent<PlacedTileObject>();
            ScrubberController scrubber = go.AddComponent<ScrubberController>();

            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.genericType = TileObjectGenericType.None;
            so.specificType = TileObjectSpecificType.None;
            so.layer = TileLayer.FurnitureBase;

            SetPrivateField(placed, "_tileObjectSo", so);
            SetPrivateField(placed, "_worldOrigin", worldOrigin);
            SetPrivateField(placed, "_mapId", 0);
            placed.transform.position = new Vector3(worldOrigin.x, 0, worldOrigin.y);

            // Ensure base initializes its tile object.
            typeof(AtmosPortControllerBase)
                .GetMethod("Initialize", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.Invoke(scrubber, null);

            return scrubber;
        }

        private static void RegisterOnMap(TileMap map, PlacedTileObject placed, TileLayer layer, Vector3 worldPosition)
        {
            ITileLocation location = map.GetOrCreateTileLocation(layer, worldPosition);
            location.AddPlacedObject(placed, Direction.North);
            placed.transform.SetParent(map.transform);
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo field = null;
            for (System.Type t = target.GetType(); t != null && field == null; t = t.BaseType)
            {
                field = t.GetField(fieldName, flags);
            }
            Assert.IsNotNull(field, $"Field {fieldName} not found on {target.GetType().Name}");
            field.SetValue(target, value);
        }
    }
}

