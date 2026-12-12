using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Tests;
using SS3D.UI.MachineInterface;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The APC holds no charge of its own: it reads and drains the power cell in its slot, and with no cell it powers
    /// nothing (electricity.md §4).
    /// </summary>
    public class ApcCellFacadeTests
    {
        private const float OneHour = 3600f;
        private const float Tolerance = 0.0001f;

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        [Test]
        public void ApcWithNoCell_FeedsNothingAndHoldsNothing()
        {
            ApcController apc = NewApc();

            Assert.IsFalse(apc.CellPresent);
            Assert.AreEqual(ApcControlFlags.None, apc.Channels, "every channel reads off with no cell");
            Assert.AreEqual(0f, apc.MaxCapacityKwh);
            Assert.AreEqual(0f, apc.StoredEnergyKwh);
            Assert.AreEqual(0f, apc.MaxDeliverableKw(OneHour));
            Assert.AreEqual(0f, apc.AddPowerKw(5f, OneHour));
            Assert.AreEqual(0f, apc.RemovePowerKw(5f, OneHour));
            Assert.IsFalse(apc.IsLoopRunning, "no cell, no hum");
        }

        [Test]
        public void ApcWithACell_ReadsAndDrainsIt()
        {
            ApcController apc = NewApc();
            PowerCellItem cell = NewCell();
            Insert(apc, cell);

            Assert.IsTrue(apc.CellPresent);
            Assert.AreEqual(ApcControlFlags.All, apc.Channels);
            Assert.That(apc.MaxCapacityKwh, Is.EqualTo(5f).Within(Tolerance));
            Assert.That(apc.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance));
            Assert.IsTrue(apc.IsLoopRunning);

            Assert.That(apc.RemovePowerKw(2f, OneHour), Is.EqualTo(2f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(3f).Within(Tolerance), "the cell, not the APC, lost the charge");
            Assert.That(apc.AddPowerKw(1f, OneHour), Is.EqualTo(1f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(4f).Within(Tolerance));
        }

        [Test]
        public void ApcFillsItsCell_ByAtMostOnePercentASecond()
        {
            ApcController apc = NewApc();
            PowerCellItem megacell = NewCell();
            PrivateFields.Set(megacell, "_maxCapacityKwh", 1000f / 3600f);
            PrivateFields.Set(megacell, "_maxChargeRateKw", 1000f);
            Insert(apc, megacell);
            megacell.ServerSetStoredEnergyKwh(0f);

            Assert.That(apc.MaxChargeRateKw, Is.EqualTo(10f).Within(Tolerance), "1% of 1 MJ a second");
            Assert.That(apc.AddPowerKw(100f, 1f), Is.EqualTo(10f).Within(Tolerance), "however much the grid has");
            Assert.That(megacell.StoredEnergyKwh, Is.EqualTo(10f / 3600f).Within(Tolerance));
        }

        [Test]
        public void ApcWithAnEmptyCell_PowersNothingFromItAndIsSilent()
        {
            ApcController apc = NewApc();
            PowerCellItem cell = NewCell();
            Insert(apc, cell);
            cell.ServerSetStoredEnergyKwh(0f);

            Assert.IsTrue(apc.CellPresent);
            Assert.AreEqual(0f, apc.MaxDeliverableKw(OneHour));
            Assert.IsFalse(apc.IsLoopRunning, "a flat cell is silent");
        }

        [Test]
        public void ApcStats_FlagAMissingCell()
        {
            ApcController apc = NewApc();

            CircuitStats withNone = AreaApcPowerDistribution.BuildApcStats(10f, apc, new List<IPowerConsumer>());
            Assert.IsTrue(withNone.ApcCellMissing);
            Assert.AreEqual(ApcBatteryState.Missing, ApcStatusDeriver.DeriveBatteryState(withNone));
            Assert.AreEqual(ApcPowerState.Critical, ApcStatusDeriver.DerivePowerState(withNone));

            Insert(apc, NewCell());
            CircuitStats withCell = AreaApcPowerDistribution.BuildApcStats(10f, apc, new List<IPowerConsumer>());
            Assert.IsFalse(withCell.ApcCellMissing);
            Assert.AreEqual(1f, withCell.ApcBatteryCharge, Tolerance);
            Assert.AreEqual(ApcBatteryState.Charged, ApcStatusDeriver.DeriveBatteryState(withCell));
        }

        [Test]
        public void SnapshotRoundTrip_CarriesTheCellFlag_AndThePanelSaysNoCell()
        {
            ApcInterfaceSnapshot snapshot = new()
            {
                InterfaceId = "apc",
                Title = "APC",
                AreaName = "Engineering",
                BatteryState = (byte)ApcBatteryState.Missing,
                CellPresent = false,
                PowerState = (byte)ApcPowerState.Critical,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteApcInterfaceSnapshot(snapshot);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            ApcInterfaceSnapshot read = reader.ReadApcInterfaceSnapshot();
            reader.Store();
            writer.Store();

            Assert.IsFalse(read.CellPresent);
            Assert.AreEqual((byte)ApcBatteryState.Missing, read.BatteryState);

            ApcInterfaceViewModel model = ApcInterfaceSnapshotMapper.ToViewModel(read);
            Assert.AreEqual("NO CELL", model.BatteryStateText);
            Assert.AreEqual("NO POWER CELL", model.StatusHeadline);
            Assert.AreEqual(0f, model.BatteryCharge);

            read.CellPresent = true;
            writer = WriterPool.Retrieve();
            writer.WriteApcInterfaceSnapshot(read);
            reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            Assert.IsTrue(reader.ReadApcInterfaceSnapshot().CellPresent);
            reader.Store();
            writer.Store();
        }

        private ApcController NewApc()
        {
            GameObject go = new("ApcTest");
            _objects.Add(go);
            return go.AddComponent<ApcController>();
        }

        private PowerCellItem NewCell()
        {
            GameObject go = new("PowerCellTest");
            _objects.Add(go);
            // The sums below are for 5 kWh, whatever a standard cell holds.
            PowerCellItem cell = go.AddComponent<PowerCellItem>();
            PrivateFields.Set(cell, "_maxCapacityKwh", 5f);
            return cell;
        }

        // The slot's container needs a spawned network; EditMode sets the facade's cached cell, as its change event would.
        private static void Insert(ApcController apc, PowerCellItem cell) => PrivateFields.Set(apc, "_cell", cell);
    }
}
