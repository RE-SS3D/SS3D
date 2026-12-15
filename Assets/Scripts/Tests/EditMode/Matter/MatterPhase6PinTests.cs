using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// Phase 6's pins (2026-12_matter-model.md, `pins`), taken on the three hardcoded reactions before one recipe table replaces
    /// them: the plasma burn over a grid of mixes and temperatures, fuel and oil fires on a floor over a live room, and every
    /// container recipe over a grid of ratios and temperatures. Recorded in <c>Matter/Pins</c> as phase 5's sweep is.
    /// </summary>
    public sealed class MatterPhase6PinTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";
        private const int Size = 5;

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

        // One tick of the plasma burn: what it burns, where it ends and how bright, from just under ignition to far past the
        // ramp's top, starved of either gas and around the least moles that burn.
        [Test]
        public void PlasmaBurn_OverMixesAndTemperatures()
        {
            var sweep = new MatterSweep("burn_grid");
            foreach (float kelvin in new[] { 373f, 373.15f, 380f, 450f, 600f, 746.3f, 1000f, 3000f })
            {
                foreach (float plasma in new[] { 0.005f, 0.05f, 1f, 10f, 100f })
                {
                    foreach (float oxygen in new[] { 0.005f, 1f, 20f, 200f })
                    {
                        ReactAtmosJobResult burn = AtmosTestFixtures.RunReactAtmosJobOnCell(plasma, oxygen, 1f, 83f, kelvin,
                            AtmosConstants.TickInterval);
                        string key = $"{kelvin}K.p{plasma}.o{oxygen}";
                        sweep.Value($"{key}.burned", burn.PlasmaBurned);
                        sweep.Value($"{key}.oxygen", burn.OxygenConsumed);
                        sweep.Value($"{key}.co2", burn.CarbonDioxideProduced);
                        sweep.Value($"{key}.K", burn.TemperatureAfter);
                        sweep.Value($"{key}.intensity", burn.BurnIntensity);
                    }
                }
            }

            sweep.Check();
        }

        // A lit pool on the middle of a sealed 5 x 5 room's floor, the room's air ticking over it: each second its litres, its
        // strength, the room's oxygen and carbon dioxide, and its cell's kelvin.
        [TestCase("fuel", 1f, 0f, 0f)]
        [TestCase("oil", 0f, 1f, 0f)]
        [TestCase("fuel_and_oil", 0.6f, 0.4f, 0f)]
        [TestCase("wet_fuel", 1f, 0f, 0.7f)]
        [TestCase("starved_fuel", 4f, 0f, 0f)]
        public void AFloorFire_BurnsItsPoolAndTheRoom(string name, float fuelLitres, float oilLitres, float waterLitres)
        {
            var kinds = new FloorLiquidKinds(_registry.Definitions);
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, Size, out int map);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(sim);
            var catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            var terrain = new FakeFloorTerrain();
            terrain.Floor(3, 3, 3, 3);
            terrain.WallRing(2, 2, 4, 4);
            using var tiles = new FloorLiquidTiles(terrain, new FakeFloorLiquidGrid(terrain), kinds.Traits, catalog.FilmLitres, catalog.Flow,
                catalog.WindFrom, catalog.WindPull, kinds.HeatPerLitre);
            var floor = new FloorReservoirs(tiles, kinds);
            cells.Ledger.Bind(MatterSiteKind.Floor, floor);
            var air = new RoomAir(cells, map);
            var recipes = new RecipeTable(_registry, _registry.Recipes);
            tiles.Losses = new FloorLiquidLedgerLosses(cells.Ledger, floor, kinds, () => air, () => recipes);
            var heat = new FloorLiquidHeat(tiles, kinds.Traits, kinds.Points, air);
            var tile = new TileCoord(0, 3, 3);
            var above = new TileCoord(map, 3, 3);
            if (name == "starved_fuel")
            {
                for (int x = 1; x <= Size; x++)
                {
                    for (int z = 1; z <= Size; z++)
                    {
                        cells.TakeGasNow(new TileCoord(map, x, z), AtmosConstants.Oxygen, 19f, MatterAccount.Admin);
                    }
                }
            }

            var mix = default(FloorLiquidMix);
            Pour(ref mix, kinds, ReagentIds.WeldingFuel, fuelLitres);
            Pour(ref mix, kinds, ReagentIds.Oil, oilLitres);
            Pour(ref mix, kinds, ReagentIds.Water, waterLitres);
            Assert.That(tiles.Pour(tile, Vector2.zero, 0f, mix, 293.15f), Is.True);
            Assert.That(heat.Expose(tile, FloorLiquidHeat.FlameKelvin), Is.True, "it caught");

            var sweep = new MatterSweep($"floor_fire_{name}");
            for (int second = 1; second <= 30; second++)
            {
                for (int step = 0; step < 5; step++)
                {
                    sim.Tick(AtmosConstants.TickInterval);
                    heat.Burn(AtmosConstants.TickInterval);
                }

                sweep.Value($"{second}s.litres", tiles.LitresAt(tile));
                sweep.Value($"{second}s.strength", heat.FireAt(tile));
                sweep.Value($"{second}s.o2", AtmosTestFixtures.SumGas(sim, map, Size, AtmosConstants.Oxygen));
                sweep.Value($"{second}s.co2", AtmosTestFixtures.SumGas(sim, map, Size, AtmosConstants.CarbonDioxide));
                Assert.That(sim.TryGetCellTemperature(above, out float kelvin), Is.True);
                sweep.Value($"{second}s.K", kelvin);
            }

            sweep.Check();
        }

        // Every authored container recipe at ratios from far off to exact and temperatures either side of its gate: the outcome,
        // the hazard, the joules and what is left of each reagent.
        [Test]
        public void ContainerRecipes_OverRatiosAndTemperatures()
        {
            var resolver = new ReactionResolver(_registry, _registry.Recipes);
            var sweep = new MatterSweep("container_recipes");
            foreach ((string a, string b, string product) in new[] { ("precursor_a", "precursor_b", "product_c"), ("heat_precursor", "water", "heat_product") })
            {
                foreach (float share in new[] { 0.1f, 0.2f, 0.4f, 0.46f, 0.5f, 0.54f, 0.6f, 0.84f, 0.9f })
                {
                    foreach (float kelvin in new[] { 200f, 293.15f, 349f, 350f, 500f })
                    {
                        foreach (string bystander in new[] { null, "blood" })
                        {
                            var mix = new List<MixtureEntry> { Entry(a, 100f * share), Entry(b, 100f * (1f - share)) };
                            if (bystander != null)
                            {
                                mix.Add(Entry(bystander, 20f));
                            }

                            ReactionResult result = resolver.Resolve(mix, kelvin);
                            string key = $"{product}.{share}.{kelvin}K.{bystander ?? "pure"}";
                            sweep.Value($"{key}.outcome", (int)result.Outcome);
                            sweep.Value($"{key}.hazard", (int)result.Hazard);
                            sweep.Value($"{key}.waits", result.AwaitsTemperature ? 1f : 0f);
                            sweep.Value($"{key}.joules", result.EnergyJoules);
                            sweep.Value($"{key}.a", MixtureOperations.GetVolume(mix, _registry.IndexOf(a)));
                            sweep.Value($"{key}.b", MixtureOperations.GetVolume(mix, _registry.IndexOf(b)));
                            sweep.Value($"{key}.product", MixtureOperations.GetVolume(mix, _registry.IndexOf(product)));
                        }
                    }
                }
            }

            sweep.Check();
        }

        private static void Pour(ref FloorLiquidMix mix, FloorLiquidKinds kinds, string reagent, float litres)
        {
            if (litres > 0f)
            {
                Assert.That(kinds.TryGetKind(reagent, out byte kind), Is.True, reagent);
                Assert.That(mix.TryAdd(kind, litres), Is.True, reagent);
            }
        }

        private MixtureEntry Entry(string id, float volumeMl) => new(_registry.IndexOf(id), volumeMl);

        // The live room over the floor, as AtmosFloorLiquidAir and AtmosCellAir give it on the server.
        private sealed class RoomAir : IFloorLiquidAir, ICellAir
        {
            private readonly AtmosLedgerSite _cells;
            private readonly int _map;

            public RoomAir(AtmosLedgerSite cells, int map)
            {
                _cells = cells;
                _map = map;
            }

            public float TemperatureAt(TileCoord tile) => _cells.Simulation.TryGetCellTemperature(Over(tile), out float kelvin) ? kelvin : 0f;

            public float OxygenAt(TileCoord tile) => _cells.Simulation.GetMoles(Over(tile), AtmosConstants.Oxygen);

            public float PressureAt(TileCoord tile) => _cells.Simulation.GetCellPressure(Over(tile));

            public Vector2 WindAt(TileCoord tile) => Vector2.zero;

            public bool TryGetAir(Vector3 world, out float kelvin, out float heatCapacity)
            {
                kelvin = 0f;
                heatCapacity = 0f;
                return TryGetSite(world, out MatterSite site) && _cells.TryGetHeat(site.Index, out kelvin, out heatCapacity);
            }

            public bool TryGetSite(Vector3 world, out MatterSite site) =>
                _cells.TryGetSite(new TileCoord(_map, Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z)), out site);

            public void ExposeFlame(Vector3 world, float kelvin)
            {
            }

            private TileCoord Over(TileCoord tile) => new(_map, tile.Grid.x, tile.Grid.y);
        }
    }
}
