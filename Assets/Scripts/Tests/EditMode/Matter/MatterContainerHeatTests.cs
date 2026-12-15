using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's phase 2 (2026-12_matter-model.md): a container's heat is real energy shared over its contents and
    /// vessel, it trades heat with its cell's air without making or losing any, and its hazards reach the air.
    /// </summary>
    public sealed class MatterContainerHeatTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const float RoomKelvin = 293.15f;

        private readonly List<GameObject> _objects = new();
        private ReagentRegistry _registry;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            Assert.That(_registry, Is.Not.Null);
            _registry.Initialize();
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

        [Test]
        public void TheSameReaction_WarmsAVialMoreThanABeaker()
        {
            var mixture = new List<MixtureEntry> { Entry("precursor_a", 2.5f), Entry("precursor_b", 2.5f) };
            ReactionResult result = Resolver().Resolve(mixture, RoomKelvin);
            Assert.That(result.Outcome, Is.EqualTo(ReactionOutcome.Success));

            float contents = ContainerHeat.ContentsHeatCapacity(mixture, _registry);
            float vial = result.EnergyJoules / (contents + ContainerHeat.VesselHeatCapacity(5f));
            float beaker = result.EnergyJoules / (contents + ContainerHeat.VesselHeatCapacity(500f));

            TestContext.WriteLine($"[matter] 5 mL reacting: vial +{vial:0.00} K, beaker +{beaker:0.00} K");
            Assert.That(vial, Is.GreaterThan(4f), "a vial holds little heat of its own");
            Assert.That(vial, Is.GreaterThan(beaker * 5f), "a beaker's glass shares the heat");
        }

        [Test]
        public void AStationCell_HoldsTheJoulesRealAirOfItsMolesWould()
        {
            // Decision 62: atmos counts joules, so the cell's heat capacity is what its moles of real diatomic air hold at
            // constant volume, 5/2 R a mole (it was 0.789 of that before the rescale).
            using AtmosSimulation sim = StationAirRoom(out TileCoord cell, out AtmosCellAir air);
            Assert.That(air.TryGetAir(cell, out float _, out float capacity), Is.True);
            float real = (sim.GetMoles(cell, AtmosConstants.Oxygen) + sim.GetMoles(cell, AtmosConstants.Nitrogen)) * 2.5f * AtmosConstants.GasConstant;
            MatterPin.Near("air.capacity_over_real", capacity / real, 1f, 0.01f);
        }

        [Test]
        public void AHotContainer_WarmsItsCellByTheEnergyItLoses()
        {
            using AtmosSimulation sim = StationAirRoom(out TileCoord cell, out AtmosCellAir air);
            Assert.That(air.TryGetAir(cell, out float airKelvin, out float airCapacity), Is.True);
            float startAir = airKelvin;
            float atmosEnergy = sim.GetTotalThermalEnergy();

            // A full 100 mL mug of boiling water.
            float capacity = ContainerHeat.ContentsHeatCapacity(new List<MixtureEntry> { Entry("water", 100f) }, _registry)
                + ContainerHeat.VesselHeatCapacity(100f);
            float heat = capacity * 373.15f;
            float lost = 0f;
            float conductance = ContainerHeat.Conductance(100f);
            for (int step = 0; step < 50; step++)
            {
                Assert.That(air.TryGetAir(cell, out airKelvin, out airCapacity), Is.True);
                float joules = ContainerHeat.ExchangeJoules(heat / capacity, capacity, airKelvin, airCapacity, conductance, AtmosConstants.TickInterval);
                Assert.That(AddHeat(air, cell, joules), Is.True);
                heat -= joules;
                lost += joules;
            }

            Assert.That(heat / capacity, Is.LessThan(373.15f - 5f), "it cools");
            Assert.That(air.TryGetAir(cell, out float endAir, out float _), Is.True);
            // The cell warms by what the mug lost over its heat capacity, and atmos's energy rises by the same joules.
            Assert.That(endAir - startAir, Is.EqualTo(lost / airCapacity).Within(0.01f));
            Assert.That(sim.GetTotalThermalEnergy() - atmosEnergy, Is.EqualTo(lost).Within(lost * 0.002f));

            // Atmos then shares it round the room and keeps it.
            float shared = sim.GetTotalThermalEnergy();
            Run(sim, 10f);
            Assert.That(sim.GetTotalThermalEnergy(), Is.EqualTo(shared).Within(shared * 0.005f));
        }

        [Test]
        public void TheExchange_NeverCarriesEitherPastTheirSharedTemperature()
        {
            const float container = 50f;
            const float cell = 20f;
            float joules = ContainerHeat.ExchangeJoules(400f, container, 300f, cell, conductance: 1e6f, deltaTime: 1f);

            Assert.That(joules, Is.EqualTo(ContainerHeat.SettleJoules(400f, container, 300f, cell)).Within(1e-3f));
            Assert.That(400f - joules / container, Is.EqualTo(300f + joules / cell).Within(1e-3f));
            Assert.That(ContainerHeat.ExchangeJoules(400f, container, 300f, airCapacity: 0f, 22f, 0.2f), Is.Zero, "a vacuum takes nothing");
        }

        [Test]
        public void AVacuumCell_TakesNoHeat()
        {
            using AtmosSimulation sim = StationAirRoom(out TileCoord _, out AtmosCellAir air);
            var empty = new TileCoord(sim.MapId, 1, 1);
            Assert.That(sim.TryRemoveMoles(empty, AtmosConstants.Oxygen, 1000f, out float _, out float _), Is.True);
            Assert.That(sim.TryRemoveMoles(empty, AtmosConstants.Nitrogen, 1000f, out float _, out float _), Is.True);

            Assert.That(air.TryGetAir(empty, out float _, out float _), Is.False);
            Assert.That(AddHeat(air, empty, 1000f), Is.False);
        }

        [Test]
        public void AnExothermPastTheFlashPoint_IgnitesTheCell()
        {
            // Heat product's recipe, set off at 360 K: its 40 K lifts the mix past heat product's own flash point.
            var mixture = new List<MixtureEntry> { Entry("heat_precursor", 50f), Entry("water", 50f) };
            ReactionResult result = Resolver().Resolve(mixture, 360f);
            Assert.That(result.Outcome, Is.EqualTo(ReactionOutcome.Success));
            float capacity = ContainerHeat.ContentsHeatCapacity(mixture, _registry) + ContainerHeat.VesselHeatCapacity(100f);
            float kelvin = 360f + result.EnergyJoules / capacity;
            Assert.That(kelvin, Is.GreaterThan(MixtureOperations.LowestFlashPointKelvin(mixture, _registry)));

            using AtmosSimulation sim = StationAirRoom(out TileCoord cell, out AtmosCellAir air);
            sim.DebugAddMoles(cell, AtmosConstants.Plasma, 5f);
            Assert.That(air.ExposeFlame(cell, SubstanceConstants.FlameKelvin), Is.True, "the plasma in the room catches");
            Assert.That(sim.TryGetCellTemperature(cell, out float cellKelvin), Is.True);
            Assert.That(cellKelvin, Is.EqualTo(SubstanceConstants.FlameKelvin).Within(0.01f));
        }

        [Test]
        public void AGasRelease_PutsTheGasIntoTheCell_AndOnlyAGas()
        {
            using AtmosSimulation sim = StationAirRoom(out TileCoord cell, out AtmosCellAir air);
            float before = sim.GetMoles(cell, AtmosConstants.Plasma);

            Assert.That(AddGas(air, cell, "plasma", 2f), Is.True);
            Assert.That(AddGas(air, cell, "welding_fuel", 2f), Is.False, "atmos doesn't carry welding fuel");
            Assert.That(sim.GetMoles(cell, AtmosConstants.Plasma) - before, Is.EqualTo(2f).Within(1e-4f));
        }

        [Test]
        public void AFlashFreeze_ChillsTheCellByTheHeatItTakes()
        {
            using AtmosSimulation sim = StationAirRoom(out TileCoord cell, out AtmosCellAir air);
            Assert.That(air.TryGetAir(cell, out float before, out float capacity), Is.True);
            float joules = SubstanceConstants.FlashFreezeJoulesPerMl * 100f;

            Assert.That(AddHeat(air, cell, -joules), Is.True);
            Assert.That(air.TryGetAir(cell, out float after, out float _), Is.True);
            TestContext.WriteLine($"[matter] 100 mL flash-freeze: cell {before:0.0} K -> {after:0.0} K");
            Assert.That(before - after, Is.EqualTo(joules / capacity).Within(0.01f));
        }

        private AtmosSimulation StationAirRoom(out TileCoord cell, out AtmosCellAir air)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out int map);
            cell = AtmosTestFixtures.InteriorCoord(map, 5);
            // Every floor cell starts with station air at room temperature.
            Assert.That(sim.GetMoles(cell, AtmosConstants.Nitrogen), Is.EqualTo(AtmosConstants.StationNitrogenMoles).Within(1e-3f));
            air = new AtmosCellAir(AtmosTestFixtures.Ledgered(sim), query: null);
            return sim;
        }

        private ReactionResolver Resolver() => new(_registry, _registry.Recipes);

        // Heat into (or out of) a cell through the ledger, from the structure account, as a container's posts arrive.
        private static bool AddHeat(AtmosCellAir air, TileCoord cell, float joules)
        {
            if (!air.Site.TryGetSite(cell, out MatterSite site))
            {
                return false;
            }

            MatterSite structure = MatterSite.External(MatterAccount.Structure);
            return (joules >= 0f ? air.Site.Ledger.HeatNow(structure, site, joules) : air.Site.Ledger.HeatNow(site, structure, -joules)) > 0f;
        }

        private bool AddGas(AtmosCellAir air, TileCoord cell, string reagent, float moles) =>
            air.Site.TryGetSite(cell, out MatterSite site)
            && air.Site.Ledger.TransferNow(MatterSite.External(MatterAccount.Admin), site, _registry.IndexOf(reagent), moles, RoomKelvin) > 0f;

        private MixtureEntry Entry(string id, float volumeMl) => new(_registry.IndexOf(id), volumeMl);

        private static void Run(AtmosSimulation sim, float seconds)
        {
            for (float passed = 0f; passed < seconds; passed += AtmosConstants.TickInterval)
            {
                sim.Tick(AtmosConstants.TickInterval);
            }
        }
    }
}
