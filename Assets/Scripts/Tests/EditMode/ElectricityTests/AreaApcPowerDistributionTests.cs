using NUnit.Framework;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using SS3D.Systems.Electricity;

namespace EditorTests
{
    public class AreaApcPowerDistributionTests
    {
        private const float TestTickSeconds = 3600f;
        private const float Tolerance = 0.0001f;

        [Test]
        public void PowerAreaConsumers_GridCoversDemand_PowersAllConsumers()
        {
            TestConsumer consumer = new TestConsumer(5f, PowerChannel.Lighting);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 10f,
                new[] { consumer },
                new[] { consumer },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, consumer.PowerStatus);
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance));
        }

        [Test]
        public void PowerAreaConsumers_GridDeficit_DrainsApcCell()
        {
            // Ensure the APC cell can fully cover the consumer demand so the test asserts a drain, not load shedding.
            TestConsumer consumer = new TestConsumer(4f, PowerChannel.Lighting);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 0f,
                new[] { consumer },
                new[] { consumer },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, consumer.PowerStatus);
            Assert.That(apc.StoredEnergyKwh, Is.LessThan(5f));
        }

        [Test]
        public void PowerAreaConsumers_GridDeficit_ShedsEquipmentBeforeLighting()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestConsumer equipment = new TestConsumer(2f, PowerChannel.Equipment);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 2f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 0f,
                new[] { lighting, equipment },
                new[] { lighting, equipment },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, lighting.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, equipment.PowerStatus);
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(3f).Within(Tolerance));
        }

        [Test]
        public void PowerAreaConsumers_PartialBudget_RestoresLightingBeforeEquipment()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestConsumer equipment = new TestConsumer(2f, PowerChannel.Equipment);
            // No cell contribution: only grid supply is available for this tick.
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 0f, maxCapacityKwh: 5f, maxDischargeRateKw: 0f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 2f,
                new[] { lighting, equipment },
                new[] { lighting, equipment },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, lighting.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, equipment.PowerStatus);
        }

        [Test]
        public void BuildApcStats_UsesAreaConsumerDemandOnly()
        {
            var stats = AreaApcPowerDistribution.BuildApcStats(
                gridSupplyKw: 10f,
                apcCell: new TestApcStorage(1f, 5f, 5f),
                new[] { new TestConsumer(2f, PowerChannel.Lighting), new TestConsumer(3f, PowerChannel.Equipment) });

            Assert.AreEqual(5f, stats.TotalDemandKw);
            Assert.AreEqual(2f, stats.LightingLoadKw);
            Assert.AreEqual(3f, stats.EquipmentLoadKw);
            Assert.IsTrue(stats.GridMeetsLoad);
        }

        [Test]
        public void GridOnly_IsFundedFromGridLeftAfterRegularLoads_AndNeverTouchesTheCell()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestGridOnly charger = new TestGridOnly(4f);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 6f,
                new IPowerConsumer[] { lighting, charger },
                new IPowerConsumer[] { lighting, charger },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, lighting.PowerStatus);
            Assert.AreEqual(PowerStatus.Powered, charger.PowerStatus);
            Assert.That(charger.FundedKw, Is.EqualTo(4f).Within(Tolerance));
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance), "the cell paid for none of it");
        }

        [Test]
        public void GridOnly_GridShortWithFullCell_GetsNothing_AndDoesNotDrawTheCell()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestGridOnly charger = new TestGridOnly(10f);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            // The grid covers the light and nothing more; a full cell with 5 kW to give must not be spent on the charger.
            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 2f,
                new IPowerConsumer[] { lighting, charger },
                new IPowerConsumer[] { lighting, charger },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, lighting.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, charger.PowerStatus);
            Assert.AreEqual(0f, charger.FundedKw);
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance));
        }

        [Test]
        public void GridOnly_GridDeficitForRegularLoads_CellCoversThemAndTheChargerSheds()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestGridOnly charger = new TestGridOnly(1f);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 0f,
                new IPowerConsumer[] { lighting, charger },
                new IPowerConsumer[] { lighting, charger },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, lighting.PowerStatus);
            Assert.AreEqual(PowerStatus.Inactive, charger.PowerStatus, "a machine that runs only on the grid has none");
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(3f).Within(Tolerance), "the cell paid for the light alone");
        }

        [Test]
        public void GridOnly_GridLeftNobodyUsed_RefillsTheCell()
        {
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);
            TestGridOnly charger = new TestGridOnly(10f);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 1f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            // 5 kW of grid: the light takes 2, the charger's 10 doesn't fit, and the 3 left tops the cell up.
            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 5f,
                new IPowerConsumer[] { lighting, charger },
                new IPowerConsumer[] { lighting, charger },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Inactive, charger.PowerStatus);
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(4f).Within(Tolerance));
        }

        [Test]
        public void GridOnly_FundedChargerSpendsItsShareOfTheLeftover_TheRestRefillsTheCell()
        {
            TestGridOnly charger = new TestGridOnly(2f);
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 1f, maxCapacityKwh: 5f, maxDischargeRateKw: 5f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: 3f,
                new IPowerConsumer[] { charger },
                new IPowerConsumer[] { charger },
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, charger.PowerStatus);
            Assert.That(charger.FundedKw, Is.EqualTo(2f).Within(Tolerance));
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(2f).Within(Tolerance), "1 kW of grid was left for the cell");
        }

        [Test]
        public void GridOnly_AShareThatExactlyFits_IsFundedDespiteFloatRounding()
        {
            // A live room's loads in kW: as floats, the total minus the regular loads lands a hair under two idle shares.
            TestConsumer[] regular =
            {
                new(0.3f, PowerChannel.Environment), new(0.25f, PowerChannel.Lighting),
                new(0.15f, PowerChannel.Environment), new(0.3f, PowerChannel.Environment),
                new(0.25f, PowerChannel.Lighting), new(0.05f, PowerChannel.Lighting),
                new(0.2f, PowerChannel.Environment), new(0.2f, PowerChannel.Environment),
            };
            TestGridOnly first = new TestGridOnly(0.01f);
            TestGridOnly second = new TestGridOnly(0.01f);
            List<IPowerConsumer> room = new(regular) { first, second };
            TestApcStorage apc = new TestApcStorage(storedEnergyKwh: 5f, maxCapacityKwh: 5f, maxDischargeRateKw: 10f);

            AreaApcPowerDistribution.PowerAreaConsumers(
                apc,
                apc,
                gridSupplyKw: AreaApcPowerDistribution.SumPowerNeeded(room),
                room,
                room,
                TestTickSeconds);

            Assert.AreEqual(PowerStatus.Powered, first.PowerStatus, "the first idle charger");
            Assert.AreEqual(PowerStatus.Powered, second.PowerStatus, "the second idle charger");
        }

        [Test]
        public void BuildApcStats_GridOnlyLoadShowsInTheTotalsButNotInTheGridOrBatteryReadings()
        {
            TestGridOnly charger = new TestGridOnly(10f);
            TestConsumer lighting = new TestConsumer(2f, PowerChannel.Lighting);

            CircuitStats stats = AreaApcPowerDistribution.BuildApcStats(
                gridSupplyKw: 3f,
                apcCell: new TestApcStorage(5f, 5f, 5f),
                new IPowerConsumer[] { lighting, charger });

            Assert.AreEqual(12f, stats.TotalDemandKw);
            Assert.AreEqual(10f, stats.EquipmentLoadKw);
            Assert.IsTrue(stats.GridMeetsLoad, "3 kW of grid covers the 2 kW of regular load");
            Assert.IsFalse(stats.BatteryDraining, "the charger never draws the cell");
        }

        [Test]
        public void Circuit_FundsAGridOnlyConsumerNoApcServes()
        {
            TestGridOnly charger = new TestGridOnly(10f);
            Circuit circuit = new Circuit();
            circuit.AddElectricDevice(new TestProducer(20f));
            circuit.AddElectricDevice(charger);

            circuit.UpdateCircuitPower(TestTickSeconds);

            Assert.AreEqual(10f, charger.FundedKw, Tolerance, "what a charger draws reaches its cell");
        }

        private sealed class TestProducer : IPowerProducer
        {
            public TestProducer(float powerProduction)
            {
                PowerProduction = powerProduction;
            }

            public float PowerProduction { get; }

            public PlacedTileObject TileObject => null;
        }

        private sealed class TestGridOnly : IGridOnlyConsumer
        {
            public TestGridOnly(float powerNeeded)
            {
                PowerNeeded = powerNeeded;
            }

            public float PowerNeeded { get; }

            public PowerChannel Channel => PowerChannel.Equipment;

            public PowerStatus PowerStatus { get; set; }

            public PlacedTileObject TileObject => null;

            public float FundedKw { get; private set; }

            public void ServerOnFunded(float kw, float tickSeconds)
            {
                FundedKw = kw;
            }
        }

        private sealed class TestConsumer : IPowerConsumer
        {
            public TestConsumer(float powerNeeded, PowerChannel channel)
            {
                PowerNeeded = powerNeeded;
                Channel = channel;
            }

            public float PowerNeeded { get; }

            public PowerChannel Channel { get; }

            public PowerStatus PowerStatus { get; set; }

            public PlacedTileObject TileObject => null;
        }

        private sealed class TestApcStorage : IApcChannelSource, IPowerStorage
        {
            public TestApcStorage(float storedEnergyKwh, float maxCapacityKwh, float maxDischargeRateKw, float maxChargeRateKw = -1f)
            {
                StoredEnergyKwh = storedEnergyKwh;
                _maxCapacityKwh = maxCapacityKwh;
                _maxDischargeRateKw = maxDischargeRateKw;
                _maxChargeRateKw = maxChargeRateKw < 0f ? maxDischargeRateKw : maxChargeRateKw;
            }

            private readonly float _maxCapacityKwh;
            private readonly float _maxDischargeRateKw;
            private readonly float _maxChargeRateKw;

            public ApcControlFlags Channels => ApcControlFlags.All;

            public float StoredEnergyKwh { get; set; }

            public float MaxCapacityKwh => _maxCapacityKwh;

            public float RemainingCapacityKwh => _maxCapacityKwh - StoredEnergyKwh;

            public float MaxDischargeRateKw => _maxDischargeRateKw;

            public float MaxChargeRateKw => _maxChargeRateKw;

            public float MaxDeliverableKw(float tickSeconds)
            {
                if (StoredEnergyKwh <= 0f)
                {
                    return 0f;
                }

                return UnityEngine.Mathf.Min(_maxDischargeRateKw, ElectricityUnits.KwhToKw(StoredEnergyKwh, tickSeconds));
            }

            public bool IsOn => true;

            public PlacedTileObject TileObject => null;

            public float AddPowerKw(float requestedKw, float tickSeconds)
            {
                if (requestedKw <= 0f || RemainingCapacityKwh <= 0f)
                {
                    return 0f;
                }

                float absorbedKw = UnityEngine.Mathf.Min(requestedKw, _maxChargeRateKw);
                float energyToAdd = ElectricityUnits.KwToKwh(absorbedKw, tickSeconds);
                float addedEnergy = UnityEngine.Mathf.Min(RemainingCapacityKwh, energyToAdd);
                StoredEnergyKwh += addedEnergy;
                return ElectricityUnits.KwhToKw(addedEnergy, tickSeconds);
            }

            public float RemovePowerKw(float requestedKw, float tickSeconds)
            {
                if (requestedKw <= 0f || StoredEnergyKwh <= 0f)
                {
                    return 0f;
                }

                float deliverableKw = MaxDeliverableKw(tickSeconds);
                float deliveredKw = UnityEngine.Mathf.Min(requestedKw, deliverableKw);
                StoredEnergyKwh -= ElectricityUnits.KwToKwh(deliveredKw, tickSeconds);
                return deliveredKw;
            }
        }
    }
}
