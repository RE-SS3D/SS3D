using System.Collections.Generic;
using EditorTests;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's atmos baselines (2026-12_matter-model.md, phase 0): the gas table phase 1 moves onto reagents, a
    /// mixed sealed room that keeps its moles and energy and settles where it does today, and the plasma burn phase 6 moves
    /// into the recipe table.
    /// </summary>
    public sealed class MatterBaselineAtmosTests
    {
        private readonly List<GameObject> _objects = new();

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
        public void TheGasTable_KeepsItsIdsMolarMassesAndSpecificHeats()
        {
            Assert.That(GasDefaults.Core, Has.Length.EqualTo(6));
            AssertGas(AtmosConstants.Oxygen, "O2", 32f, 2.5347026f);
            AssertGas(AtmosConstants.Nitrogen, "N2", 28f, 25.347026f);
            AssertGas(AtmosConstants.CarbonDioxide, "CO2", 44f, 3.8020539f);
            AssertGas(AtmosConstants.Plasma, "Plasma", 78f, 12.673513f);
            AssertGas(AtmosConstants.WaterVapour, "H2O", 18f, 50.694052f);
            AssertGas(AtmosConstants.TobaccoSmoke, "Smoke", 30f, 25.347026f);
        }

        [Test]
        public void AMixedSealedRoom_KeepsItsMolesAndEnergy_AndSettlesWhereItDoesToday()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 6, out int map);
            var cold = new TileCoord(map, 1, 1);
            var hot = new TileCoord(map, 6, 6);
            sim.DebugAddMoles(cold, AtmosConstants.Nitrogen, 300f);
            sim.SetTemperature(cold, 200f);
            // Plasma, and all of it below its ignition at 373 K: a burn would take moles (fire is pinned below).
            sim.DebugAddMoles(hot, AtmosConstants.CarbonDioxide, 80f);
            sim.SetTemperature(hot, 360f);
            sim.DebugAddMoles(new TileCoord(map, 3, 4), AtmosConstants.Plasma, 50f);

            float moles = sim.GetTotalMoles();
            float energy = sim.GetTotalThermalEnergy();
            Run(sim, 60f);

            MatterPin.Near("room.moles", sim.GetTotalMoles(), moles, 0.1f);
            MatterPin.Near("room.energy", sim.GetTotalThermalEnergy(), energy, 0.5f);
            MatterPin.Near("room.cold.temperature", Temperature(sim, cold), 282.2175f);
            MatterPin.Near("room.hot.temperature", Temperature(sim, hot), 286.8955f);
            MatterPin.Near("room.cold.pressure", sim.GetCellPressure(cold), 109.6908f);
            MatterPin.Near("room.cold.plasma", sim.GetMoles(cold, AtmosConstants.Plasma), 1.4043f, 2f);
        }

        [Test]
        public void OneCellsBurn_TakesAndGivesWhatItDoesToday()
        {
            ReactAtmosJobResult burn = AtmosTestFixtures.RunReactAtmosJobOnCell(
                plasmaMoles: 10f,
                oxygenMoles: 40f,
                carbonDioxideMoles: 0f,
                nitrogenMoles: 83f,
                temperature: 1000f,
                deltaTime: AtmosConstants.TickInterval);

            MatterPin.Near("burn.plasma", burn.PlasmaBurned, 1.25f);
            MatterPin.Near("burn.oxygen", burn.OxygenConsumed, 2.5f);
            MatterPin.Near("burn.co2", burn.CarbonDioxideProduced, 1.25f);
            MatterPin.Near("burn.intensity", burn.BurnIntensity, 1f);
            MatterPin.Near("burn.temperature", burn.TemperatureAfter, 1349.76f);
        }

        [Test]
        public void APlasmaFireInASealedRoom_BurnsAndHeatsAsItDoesToday()
        {
            const int size = 5;
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, size, out int map);
            TileCoord centre = AtmosTestFixtures.InteriorCoord(map, size);
            AtmosTestFixtures.IgnitePlasmaFire(sim, centre, plasmaMoles: 10f, oxygenMoles: 40f);

            float plasma = AtmosTestFixtures.SumGas(sim, map, size, AtmosConstants.Plasma);
            float carbonDioxide = AtmosTestFixtures.SumGas(sim, map, size, AtmosConstants.CarbonDioxide);
            float energy = sim.GetTotalThermalEnergy();
            Run(sim, 10f);

            // Each mole of plasma burned releases 633,676 J of heat into the cell (500,000 before Decision 62): phase 6's rate recipe must carry it.
            float burned = plasma - AtmosTestFixtures.SumGas(sim, map, size, AtmosConstants.Plasma);
            MatterPin.Near("fire.burned", burned, 2.4177f, 1f);
            MatterPin.Near("fire.co2", AtmosTestFixtures.SumGas(sim, map, size, AtmosConstants.CarbonDioxide) - carbonDioxide, 2.4177f, 1f);
            MatterPin.Near("fire.energy_per_mole", (sim.GetTotalThermalEnergy() - energy) / burned, 633675.6f, 1f);
            MatterPin.Near("fire.centre.temperature", Temperature(sim, centre), 355.12f, 1f);
            MatterPin.Near("fire.corner.temperature", Temperature(sim, new TileCoord(map, 1, 1)), 350.85f, 1f);
        }

        private static void AssertGas(GasId id, string symbol, float molarMass, float specificHeat)
        {
            GasDefault gas = GasDefaults.Core[id.Value];
            Assert.That(gas.Id, Is.EqualTo(id.Value), symbol);
            Assert.That(gas.Symbol, Is.EqualTo(symbol));
            Assert.That(gas.MolarMass, Is.EqualTo(molarMass), symbol);
            Assert.That(gas.SpecificHeat, Is.EqualTo(specificHeat), symbol);
        }

        private static float Temperature(AtmosSimulation sim, TileCoord coord)
        {
            Assert.That(sim.TryGetCellDebugInfo(coord, out AtmosCellDebugInfo info), Is.True);
            return info.Temperature;
        }

        private static void Run(AtmosSimulation sim, float seconds)
        {
            for (float passed = 0f; passed < seconds; passed += AtmosConstants.TickInterval)
            {
                sim.Tick(AtmosConstants.TickInterval);
            }
        }
    }
}
