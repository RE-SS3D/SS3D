using System.Collections.Generic;
using System.Reflection;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Health;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The plasma fire in a pipe network, a canister and a tank (2026-12_matter-model.md Decisions 100, 101): each burns by the
    /// cells' recipe, keeps its moles and joules on the books and heats itself, not the room.
    /// </summary>
    public sealed class HolderReactionTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const string TankPath = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/EmergencyOxygenTank.prefab";

        private readonly List<GameObject> _objects = new();
        private readonly GasReactionStage _stage = new();
        private ReagentRegistry _registry;
        private RecipeTable _recipes;
        private TileMapTestUtilities.MapContext _context;
        private AtmosSimulation _sim;
        private AtmosLedgerSite _cells;
        private MatterLedger _ledger;
        private int _map;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _recipes = new RecipeTable(_registry, _registry.Recipes);
            _context = TileMapTestUtilities.CreateContext(_objects);
            _sim = AtmosTestFixtures.CreateSealedRoomSimulation(_context, 5, out _map);
            _cells = AtmosTestFixtures.Ledgered(_sim);
            _ledger = _cells.Ledger;
            MatterAudit.Due = true;
        }

        [TearDown]
        public void TearDown()
        {
            MatterAudit.End();
            MatterAudit.Due = false;
            _sim.Dispose();
            foreach (GameObject made in _objects)
            {
                if (made != null)
                {
                    Object.DestroyImmediate(made);
                }
            }

            _objects.Clear();
        }

        [Test]
        public void ACanistersMix_BurnsWhenHot_AndNotWhenCold()
        {
            var contents = new CanisterContents(2.5f) { Cells = _cells };
            MatterSite canister = MatterSite.Canister(_ledger.Holders(MatterSiteKind.Canister).Register(contents));
            Give(canister, ReagentIds.Plasma, 20f, 293.15f);
            Give(canister, ReagentIds.Oxygen, 60f, 293.15f);

            Assert.That(BurnAndBalance(canister), Is.Zero, "cold");

            Heat(canister, 600f);
            float burned = BurnAndBalance(canister);

            // As a cell does in the same tick: half the plasma a second at 600 K's scale.
            Assert.That(burned, Is.EqualTo(_recipes.Gas[0].Rate.Batches(20f, 600f, MatterTick.Seconds)).Within(0.01f).Percent);
            Assert.That(contents.Temperature, Is.GreaterThan(800f));
        }

        [Test]
        public void APipeLine_Burns_ThenCoolsTowardItsRoom_WithoutSnappingToIt()
        {
            PlacedTileObject pipe = Pipe(_context, new Vector2Int(3, 3), TileLayer.PipeLeft);
            var registry = new GasPipeNetworkRegistry(AtmosConstants.DefaultGasCount, AtmosGasTable.SpecificHeats(_registry));
            registry.RebuildAll(_context.Map);
            Assert.That(registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out GasPipeNetworkId id, out GasPipeNetworkRecord line), Is.True);
            var pipes = new AtmosPipeSimulation(registry, _cells, AtmosConstants.DefaultGasCount, new AtmosPipeObserver(_context.Map, registry));
            pipes.Tick(AtmosConstants.TickInterval);
            MatterSite site = PipeReservoirs.Network(id);
            Give(site, ReagentIds.Plasma, 10f, 500f);
            Give(site, ReagentIds.Oxygen, 30f, 500f);

            Assert.That(BurnAndBalance(site), Is.GreaterThan(0f));
            float hot = line.Temperature;
            Assert.That(hot, Is.GreaterThan(600f), "the burn heats the line");

            double structure = _ledger.AccountJoules(MatterAccount.Structure);
            for (int tick = 0; tick < 5; tick++)
            {
                pipes.Tick(AtmosConstants.TickInterval);
            }

            float room = AtmosConstants.StandardTemperature;
            Assert.That(line.Temperature - room, Is.EqualTo((hot - room) * Mathf.Exp(-0.25f)).Within(0.5f).Percent, "a quarter a second");
            Assert.That(_ledger.AccountJoules(MatterAccount.Structure), Is.GreaterThan(structure), "to the structure");
        }

        [Test]
        public void ATanksMix_BurnsToCarbonDioxide_AndItsPressureRupturesIt()
        {
            GameObject made = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TankPath));
            _objects.Add(made);
            var tank = made.GetComponent<GasTankItemExtension>();
            float oxygen = tank.Contents.OxygenMoles;
            TestReagentRegistry.SetField(tank, "_contents", new GasTankMix { OxygenMoles = oxygen, PlasmaMoles = oxygen * 0.5f, Kelvin = 600f });
            tank.ServerInitialize();
            MatterSite site = MatterSite.Tank(_ledger.Holders(MatterSiteKind.Tank).Register(tank));
            float before = tank.Contents.TotalMoles;

            for (int tick = 0; tick < 10; tick++)
            {
                BurnAndBalance(site);
            }

            float carbonDioxide = tank.Contents.CarbonDioxideMoles;
            Assert.That(carbonDioxide, Is.GreaterThan(0.1f * before), "it burned");
            Assert.That(before - tank.Contents.TotalMoles, Is.EqualTo(2f * carbonDioxide).Within(0.1f).Percent, "three moles in, one out");

            bool isRuptured = false;
            tank.OnServerOverpressureRupture += (_, _) => isRuptured = true;
            tank.ServerTickAt(_cells, new TileCoord(_map, 3, 3), AtmosConstants.TickInterval);
            Assert.That(isRuptured, Is.True, $"past 40 atm at {tank.Contents.Temperature:F0} K");
        }

        private void Give(MatterSite site, string reagent, float moles, float kelvin) =>
            Assert.That(_ledger.TransferNow(MatterSite.External(MatterAccount.Admin), site, _registry.IndexOf(reagent), moles, kelvin),
                Is.EqualTo(moles), reagent);

        private void Heat(MatterSite site, float kelvin)
        {
            Assert.That(_ledger.TryGetHeat(site, out float now, out float capacity), Is.True);
            _ledger.HeatNow(MatterSite.External(MatterAccount.Admin), site, (kelvin - now) * capacity);
        }

        // One reactions stage under the audit; holds the place's joules to the energy released, and returns the batches run.
        private float BurnAndBalance(MatterSite site)
        {
            double before = Joules(site);
            double reacted = _ledger.ReactedJoules;
            Assert.That(MatterAudit.Begin("test.reactions", _ledger), Is.True);
            _stage.Run(_ledger, _recipes, MatterTick.Seconds);
            Assert.That(MatterAudit.End(), Is.Zero);

            double released = _ledger.ReactedJoules - reacted;
            Assert.That(Joules(site) - before, Is.EqualTo(released).Within(1d + 1e-4d * Joules(site)));
            return (float)(released / _recipes.Gas[0].JoulesPerBatch);
        }

        private double Joules(MatterSite site) => _ledger.TryGetHeat(site, out float kelvin, out float capacity) ? (double)kelvin * capacity : 0d;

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

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(target, value);
        }
    }
}
