using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The power cell's charge math (<see cref="PowerCellItem"/>), shared with SMES and APC storage.</summary>
    public class ChargeStoreTests
    {
        private const float OneHour = 3600f;
        private const float Tolerance = 0.0001f;

        private GameObject _cellObject;

        [TearDown]
        public void TearDown()
        {
            if (_cellObject != null)
            {
                Object.DestroyImmediate(_cellObject);
            }
        }

        [Test]
        public void NewCell_IsFullAndReadsOneHundredPercent()
        {
            PowerCellItem cell = NewCell();

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(5f).Within(Tolerance));
            Assert.AreEqual(100, cell.Percent);
            Assert.IsTrue(cell.IsFull);
        }

        [Test]
        public void Discharge_TakesEnergyAndLowersThePercent()
        {
            PowerCellItem cell = NewCell();

            float delivered = cell.RemovePowerKw(1f, OneHour);

            Assert.That(delivered, Is.EqualTo(1f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(4f).Within(Tolerance));
            Assert.AreEqual(80, cell.Percent);
        }

        [Test]
        public void Discharge_IsCappedByTheCellsRate()
        {
            PowerCellItem cell = NewCell();

            float delivered = cell.RemovePowerKw(50f, OneHour);

            // 10 kW is the rate, but a 5 kWh cell holds only 5 kW for an hour.
            Assert.That(delivered, Is.EqualTo(5f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(0f).Within(Tolerance));
        }

        [Test]
        public void Charge_IsCappedByTheCellsRateAndHeadroom()
        {
            PowerCellItem cell = NewCell();
            cell.ServerSetStoredEnergyKwh(0f);

            Assert.That(cell.AddPowerKw(3f, OneHour), Is.EqualTo(3f).Within(Tolerance));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(3f).Within(Tolerance));

            Assert.That(cell.AddPowerKw(100f, OneHour), Is.EqualTo(2f).Within(Tolerance), "only 2 kWh of headroom");
            Assert.IsTrue(cell.IsFull);
            Assert.That(cell.AddPowerKw(1f, OneHour), Is.EqualTo(0f).Within(Tolerance), "a full cell takes nothing");
        }

        [Test]
        public void ChargeRate_LimitsWhatOneTickAbsorbs()
        {
            PowerCellItem cell = NewCell();
            cell.ServerSetStoredEnergyKwh(0f);

            // 100 kW offered for one tick of 0.2 s: the cell takes its 10 kW rate, not 100.
            Assert.That(cell.AddPowerKw(100f, 0.2f), Is.EqualTo(10f).Within(Tolerance));
        }

        [Test]
        public void Percent_IsZeroOnlyWhenEmptyAndRoundsUpBelowOne()
        {
            PowerCellItem cell = NewCell();

            cell.ServerSetStoredEnergyKwh(0f);
            Assert.AreEqual(0, cell.Percent);

            cell.ServerSetStoredEnergyKwh(0.0001f);
            Assert.AreEqual(1, cell.Percent, "a cell with any charge never reads 0%");

            cell.ServerSetStoredEnergyKwh(2.5f);
            Assert.AreEqual(50, cell.Percent);

            cell.ServerSetStoredEnergyKwh(4.999999f);
            Assert.AreEqual(100, cell.Percent, "float noise under full still reads full");
        }

        [Test]
        public void PercentFor_HandlesEmptyAndZeroCapacity()
        {
            Assert.AreEqual(0, PowerCellItem.PercentFor(0f, 5f));
            Assert.AreEqual(0, PowerCellItem.PercentFor(3f, 0f));
            Assert.AreEqual(100, PowerCellItem.PercentFor(9f, 5f), "over capacity clamps");
            Assert.AreEqual(21, PowerCellItem.PercentFor(1.03f, 5f));
        }

        [Test]
        public void InfiniteCell_NeverRunsDown()
        {
            PowerCellItem cell = NewCell();
            PrivateFields.Set(cell, "_infinite", true);
            PrivateFields.Set(cell, "_maxCapacityKwh", 1000f);
            PrivateFields.Set(cell, "_maxDischargeRateKw", 1000f);
            cell.ServerSetStoredEnergyKwh(1000f);

            for (int i = 0; i < 50; i++)
            {
                Assert.That(cell.RemovePowerKw(500f, OneHour), Is.GreaterThan(0f));
            }

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(1000f).Within(Tolerance));
            Assert.AreEqual(100, cell.Percent);
            Assert.IsFalse(float.IsInfinity(cell.MaxCapacityKwh) || float.IsNaN(cell.MaxCapacityKwh));
        }

        [Test]
        public void MaxDeliverable_FallsWithTheChargeLeft()
        {
            PowerCellItem cell = NewCell();
            cell.ServerSetStoredEnergyKwh(0.5f);

            Assert.That(cell.MaxDeliverableKw(OneHour), Is.EqualTo(0.5f).Within(Tolerance));

            cell.ServerSetStoredEnergyKwh(0f);
            Assert.That(cell.MaxDeliverableKw(OneHour), Is.EqualTo(0f).Within(Tolerance));
        }

        private PowerCellItem NewCell()
        {
            _cellObject = new GameObject("PowerCellTest");
            // The sums below are for 5 kWh, whatever a standard cell holds.
            PowerCellItem cell = _cellObject.AddComponent<PowerCellItem>();
            PrivateFields.Set(cell, "_maxCapacityKwh", 5f);
            return cell;
        }
    }
}
