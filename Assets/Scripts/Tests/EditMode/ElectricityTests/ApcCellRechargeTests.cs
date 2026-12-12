using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// An APC's cell refills after every load, from the circuit's producer surplus and then SMES output, as /tg/'s do from
    /// the powernet: first come first served, within the SMES's output rate, and before the surplus reaches the SMES
    /// (electricity.md §4).
    /// </summary>
    public class ApcCellRechargeTests
    {
        private const float OneHour = 3600f;
        private const float Tolerance = 0.001f;

        [Test]
        public void Surplus_RefillsTheCell_AndFallsByExactlyTheChargeTaken()
        {
            FakeProducer generator = new(3f);
            FakeCell cell = new FakeApcCell(stored: 1f, capacity: 5f, rateKw: 10f);
            Circuit circuit = CircuitOf(generator, cell);
            circuit.UpdateCableDistributionOnly(OneHour);
            Assert.That(circuit.PendingProducerSurplus, Is.EqualTo(3f).Within(Tolerance));

            float absorbed = AreaApcPowerDistribution.RefillCell(cell, circuit, OneHour);

            Assert.That(absorbed, Is.EqualTo(3f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(4f).Within(Tolerance));
            Assert.That(circuit.PendingProducerSurplus, Is.EqualTo(0f).Within(Tolerance), "the surplus fell by what the cell took");
        }

        [Test]
        public void Refill_IsCappedByTheCellsChargeRate()
        {
            FakeProducer generator = new(50f);
            FakeCell cell = new FakeApcCell(stored: 0f, capacity: 100f, rateKw: 10f);
            Circuit circuit = CircuitOf(generator, cell);
            circuit.UpdateCableDistributionOnly(OneHour);

            float absorbed = AreaApcPowerDistribution.RefillCell(cell, circuit, OneHour);

            Assert.That(absorbed, Is.EqualTo(10f).Within(Tolerance));
            Assert.That(circuit.PendingProducerSurplus, Is.EqualTo(40f).Within(Tolerance));
        }

        [Test]
        public void ShortSurplus_GoesFirstComeFirstServed()
        {
            FakeProducer generator = new(4f);
            FakeCell first = new FakeApcCell(stored: 0f, capacity: 5f, rateKw: 3f);
            FakeCell second = new FakeApcCell(stored: 0f, capacity: 5f, rateKw: 3f);
            Circuit circuit = CircuitOf(generator, first, second);
            circuit.UpdateCableDistributionOnly(OneHour);

            AreaApcPowerDistribution.RefillCell(first, circuit, OneHour);
            AreaApcPowerDistribution.RefillCell(second, circuit, OneHour);

            Assert.That(first.StoredEnergyKwh, Is.EqualTo(3f).Within(Tolerance), "the first cell takes its full rate");
            Assert.That(second.StoredEnergyKwh, Is.EqualTo(1f).Within(Tolerance), "the second gets what is left");
        }

        [Test]
        public void SmesOutput_RefillsCells_UpToItsOutputRate()
        {
            FakeCell first = new FakeApcCell(stored: 0f, capacity: 20f, rateKw: 6f);
            FakeCell second = new FakeApcCell(stored: 0f, capacity: 20f, rateKw: 6f);
            FakeCell smes = new(stored: 50f, capacity: 50f, rateKw: 8f);
            Circuit circuit = CircuitOf(smes, first, second);
            circuit.UpdateCableDistributionOnly(OneHour);

            AreaApcPowerDistribution.RefillCell(first, circuit, OneHour);
            AreaApcPowerDistribution.RefillCell(second, circuit, OneHour);

            Assert.That(first.StoredEnergyKwh, Is.EqualTo(6f).Within(Tolerance));
            Assert.That(second.StoredEnergyKwh, Is.EqualTo(2f).Within(Tolerance), "what is left of the SMES's 8 kW");
            Assert.That(smes.StoredEnergyKwh, Is.EqualTo(42f).Within(Tolerance));
        }

        [Test]
        public void GeneratorSurplus_GoesBeforeSmesOutput()
        {
            FakeProducer generator = new(4f);
            FakeCell cell = new FakeApcCell(stored: 0f, capacity: 20f, rateKw: 6f);
            FakeCell smes = new(stored: 50f, capacity: 50f, rateKw: 50f);
            Circuit circuit = CircuitOf(generator, smes, cell);
            circuit.UpdateCableDistributionOnly(OneHour);

            AreaApcPowerDistribution.RefillCell(cell, circuit, OneHour);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(6f).Within(Tolerance));
            Assert.That(smes.StoredEnergyKwh, Is.EqualTo(48f).Within(Tolerance), "only the 2 kW the generator couldn't give");
        }

        [Test]
        public void AStage_FillsACellOnlyThatFar()
        {
            FakeProducer generator = new(50f);
            FakeCell cell = new FakeApcCell(stored: 0f, capacity: 5f, rateKw: 10f);
            Circuit circuit = CircuitOf(generator, cell);
            circuit.UpdateCableDistributionOnly(OneHour);

            AreaApcPowerDistribution.RefillCell(cell, circuit, OneHour, upToCharge: 0.2f);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(1f).Within(Tolerance));
        }

        [Test]
        public void WhatTheCellsDontTake_ReachesTheSmes()
        {
            FakeProducer generator = new(8f);
            FakeCell cell = new FakeApcCell(stored: 3f, capacity: 5f, rateKw: 10f);
            FakeCell smes = new(stored: 0f, capacity: 50f, rateKw: 50f);
            Circuit circuit = CircuitOf(generator, cell, smes);
            circuit.UpdateCableDistributionOnly(OneHour);

            AreaApcPowerDistribution.RefillCell(cell, circuit, OneHour);
            circuit.ChargePendingProducerSurplus(OneHour);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance), "the room's cell fills first");
            Assert.That(smes.StoredEnergyKwh, Is.EqualTo(6f).Within(Tolerance), "the other 6 kW charges the SMES");
        }

        [Test]
        public void AFullCell_AndNoCell_TakeNothing()
        {
            FakeProducer generator = new(5f);
            FakeCell full = new FakeApcCell(stored: 5f, capacity: 5f, rateKw: 10f);
            FakeCell none = new FakeApcCell(stored: 0f, capacity: 0f, rateKw: 0f);
            Circuit circuit = CircuitOf(generator, full, none);
            circuit.UpdateCableDistributionOnly(OneHour);

            Assert.AreEqual(0f, AreaApcPowerDistribution.RefillCell(full, circuit, OneHour));
            Assert.AreEqual(0f, AreaApcPowerDistribution.RefillCell(none, circuit, OneHour));
            Assert.AreEqual(0f, AreaApcPowerDistribution.RefillCell(null, circuit, OneHour));
            Assert.That(circuit.PendingProducerSurplus, Is.EqualTo(5f).Within(Tolerance));
        }

        private static Circuit CircuitOf(params IElectricDevice[] devices)
        {
            Circuit circuit = new();
            foreach (IElectricDevice device in devices)
            {
                circuit.AddElectricDevice(device);
            }

            // No consumers are cable-fed here: everything a producer makes is surplus.
            circuit.SetCableDistributionFilter(_ => false);
            return circuit;
        }

        private sealed class FakeProducer : IPowerProducer
        {
            public FakeProducer(float kw)
            {
                PowerProduction = kw;
            }

            public float PowerProduction { get; }

            public PlacedTileObject TileObject => null;
        }

        /// <summary>An APC's cell: the circuit tells it from an SMES by IApcChannelSource.</summary>
        private sealed class FakeApcCell : FakeCell, IApcChannelSource
        {
            public FakeApcCell(float stored, float capacity, float rateKw)
                : base(stored, capacity, rateKw)
            {
            }

            public ApcControlFlags Channels => ApcControlFlags.All;
        }

        /// <summary>An SMES.</summary>
        private class FakeCell : IPowerStorage
        {
            private readonly float _rateKw;

            public FakeCell(float stored, float capacity, float rateKw)
            {
                StoredEnergyKwh = stored;
                MaxCapacityKwh = capacity;
                _rateKw = rateKw;
            }

            public float StoredEnergyKwh { get; private set; }

            public float MaxCapacityKwh { get; }

            public float RemainingCapacityKwh => MaxCapacityKwh - StoredEnergyKwh;

            public float MaxDischargeRateKw => _rateKw;

            public float MaxChargeRateKw => _rateKw;

            public bool IsOn => true;

            public PlacedTileObject TileObject => null;

            public float MaxDeliverableKw(float tickSeconds) =>
                PowerStorageMath.MaxDeliverableKw(StoredEnergyKwh, _rateKw, tickSeconds);

            public float AddPowerKw(float requestedKw, float tickSeconds)
            {
                float stored = StoredEnergyKwh;
                float added = PowerStorageMath.AddPowerKw(ref stored, MaxCapacityKwh, _rateKw, requestedKw, tickSeconds);
                StoredEnergyKwh = stored;
                return added;
            }

            public float RemovePowerKw(float requestedKw, float tickSeconds)
            {
                float stored = StoredEnergyKwh;
                float removed = PowerStorageMath.RemovePowerKw(ref stored, _rateKw, requestedKw, tickSeconds);
                StoredEnergyKwh = stored;
                return removed;
            }
        }
    }
}
