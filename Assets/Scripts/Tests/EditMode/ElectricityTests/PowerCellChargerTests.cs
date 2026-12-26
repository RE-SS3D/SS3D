using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.StructuralDamage;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The cell charger refills the cell in its slot from grid power alone, idles when the cell is full or gone, and refuses
    /// a cell only when it is broken or occupied (electricity.md §4).
    /// </summary>
    public class PowerCellChargerTests
    {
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
        public void IsAGridOnlyConsumer_OnTheEquipmentChannel()
        {
            PowerCellCharger charger = NewCharger();

            Assert.IsInstanceOf<IGridOnlyConsumer>(charger);
            Assert.AreEqual(PowerChannel.Equipment, charger.Channel);
        }

        [Test]
        public void Funded_ChargesTheCell_ByTheRateAndTheTime()
        {
            PowerCellCharger charger = NewCharger();
            PowerCellItem cell = NewCell(stored: 0f);
            PrivateFields.Set(charger, "_cell", cell);
            charger.isIdle = false;

            charger.ServerOnFunded(2f, 3600f);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(2f).Within(Tolerance), "2 kW for an hour is 2 kWh");
            Assert.IsFalse(charger.isIdle, "still filling");
        }

        [Test]
        public void Funded_IsCappedByTheCellsOwnChargeRate()
        {
            PowerCellCharger charger = NewCharger();
            PowerCellItem cell = NewCell(stored: 0f);
            PrivateFields.Set(charger, "_cell", cell);

            charger.ServerOnFunded(50f, 360f);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(1f).Within(Tolerance), "the cell takes 10 kW at most: 1 kWh in 6 minutes");
        }

        [Test]
        public void ACellThatFills_SendsTheChargerIdle()
        {
            PowerCellCharger charger = NewCharger();
            PowerCellItem cell = NewCell(stored: 4.5f);
            PrivateFields.Set(charger, "_cell", cell);
            charger.isIdle = false;

            charger.ServerOnFunded(10f, 3600f);

            Assert.IsTrue(cell.IsFull);
            Assert.IsTrue(charger.isIdle, "full, it draws only the idle trickle");
            Assert.That(charger.PowerNeeded, Is.EqualTo(0.01f).Within(Tolerance));
        }

        [Test]
        public void FundedWithNoCell_Idles()
        {
            PowerCellCharger charger = NewCharger();
            charger.isIdle = false;

            charger.ServerOnFunded(10f, 3600f);

            Assert.IsTrue(charger.isIdle);
        }

        [Test]
        public void FundedWhileBroken_LeavesTheCell_AndIdles()
        {
            PowerCellCharger charger = NewCharger();
            PowerCellItem cell = NewCell(stored: 1f);
            PrivateFields.Set(charger, "_cell", cell);
            BreakableDevice device = charger.gameObject.AddComponent<BreakableDevice>();
            device.ServerApplyDamage(12f, StructuralDamageSource.Melee);
            device.ServerApplyDamage(12f, StructuralDamageSource.Melee);
            Assert.IsTrue(charger.IsBroken);
            charger.isIdle = false;

            charger.ServerOnFunded(10f, 3600f);

            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(1f).Within(Tolerance));
            Assert.IsTrue(charger.isIdle);
        }

        [Test]
        public void InUseDraw_IsTheMachineRate_AndIdleTheTrickle()
        {
            PowerCellCharger charger = NewCharger();

            charger.isIdle = false;
            Assert.That(charger.PowerNeeded, Is.EqualTo(10f).Within(Tolerance));
            charger.isIdle = true;
            Assert.That(charger.PowerNeeded, Is.EqualTo(0.01f).Within(Tolerance));
        }

        [Test]
        public void AcceptsCell_Rules_RefuseOnlyBrokenOrOccupied()
        {
            Assert.IsTrue(PowerCellRules.ChargerAcceptsCell(slotFree: true, broken: false), "powered or not");
            Assert.IsFalse(PowerCellRules.ChargerAcceptsCell(slotFree: false, broken: false), "occupied");
            Assert.IsFalse(PowerCellRules.ChargerAcceptsCell(slotFree: true, broken: true), "broken");
        }

        [Test]
        public void TakesASmallCell_NeverAMegacell()
        {
            PowerCellCharger charger = NewCharger();
            PowerCellItem small = NewCell(stored: 1f);
            PowerCellItem megacell = NewCell(stored: 1f);
            PrivateFields.Set(megacell, "_isMegacell", true);

            Assert.IsTrue(charger.Fits(small));
            Assert.IsFalse(charger.Fits(megacell), "an APC refills its own");
        }

        [Test]
        public void ACellCanAlwaysBeTakenOut_PoweredOrNot()
        {
            PowerCellCharger charger = NewCharger();
            PrivateFields.Set(charger, "_cell", NewCell(stored: 1f));
            charger.PowerStatus = PowerStatus.Inactive;

            Assert.IsTrue(charger.ReleasesCell);
        }

        [Test]
        public void Examine_ReadsThePowerLine_AndTheCellsCharge()
        {
            PowerCellCharger charger = NewCharger();
            charger.PowerStatus = PowerStatus.Powered;
            List<ExamineSection> empty = new();
            charger.AppendSections(null, empty);
            Assert.AreEqual(1, empty.Count, "only the power line without a cell");

            PrivateFields.Set(charger, "_cell", NewCell(stored: 2.5f));
            List<ExamineSection> loaded = new();
            charger.AppendSections(null, loaded);

            Assert.AreEqual(2, loaded.Count);
            Assert.AreEqual("Current charge: 50%.", ExamineKeywordFormatter.StripTags(loaded[1].Text));
        }

        [TestCase(0f, "<k=warn>0%</k>")]
        [TestCase(1f, "<k=warn>20%</k>")]
        [TestCase(2.5f, "<k=amount>50%</k>")]
        public void Examine_AnEmptyOrLowCellReadsAsAWarning(float stored, string reading)
        {
            List<ExamineSection> sections = new();
            NewCell(stored).AppendSections(null, sections);
            StringAssert.Contains(reading, sections[0].Text);
        }

        [Test]
        public void OffersOnlyTheTakeInteraction_InsertComesFromTheCell()
        {
            PowerCellCharger charger = NewCharger();

            IInteraction[] interactions = charger.CreateTargetInteractions(null);

            Assert.AreEqual(1, interactions.Length);
            Assert.IsInstanceOf<TakePowerCellInteraction>(interactions[0]);
        }

        private PowerCellCharger NewCharger()
        {
            GameObject go = new("PowerCellChargerTest");
            _objects.Add(go);
            PowerCellCharger charger = go.AddComponent<PowerCellCharger>();
            PrivateFields.Set(charger, "_powerConsumptionIdle", 0.01f);
            PrivateFields.Set(charger, "_powerConsumptionInUse", 10f);
            return charger;
        }

        private PowerCellItem NewCell(float stored)
        {
            GameObject go = new("PowerCellTest");
            _objects.Add(go);
            PowerCellItem cell = go.AddComponent<PowerCellItem>();
            // The sums below are for 5 kWh, whatever a standard cell holds.
            PrivateFields.Set(cell, "_maxCapacityKwh", 5f);
            cell.ServerSetStoredEnergyKwh(stored);
            return cell;
        }
    }
}
