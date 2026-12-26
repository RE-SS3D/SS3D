using NUnit.Framework;
using SS3D.Systems.Electricity;

namespace EditorTests
{
    public class ApcStatusDeriverTests
    {
        [Test]
        public void DerivePowerState_NoGridAndEmptyCell_ReturnsCritical()
        {
            var stats = new CircuitStats
            {
                TotalSupplyKw = 0f,
                TotalDemandKw = 0f,
                ApcBatteryCharge = 0f,
                GridMeetsLoad = true,
            };

            Assert.AreEqual(ApcPowerState.Critical, ApcStatusDeriver.DerivePowerState(stats));
        }

        [Test]
        public void DerivePowerState_LoadExceedsSupply_ReturnsOverload()
        {
            var stats = new CircuitStats
            {
                TotalSupplyKw = 5f,
                TotalDemandKw = 12f,
                ApcBatteryCharge = 0.8f,
                GridMeetsLoad = false,
                BatteryDraining = true,
            };

            Assert.AreEqual(ApcPowerState.Overload, ApcStatusDeriver.DerivePowerState(stats));
        }

        [Test]
        public void DerivePowerState_SupplyMeetsLoad_ReturnsNominal()
        {
            var stats = new CircuitStats
            {
                TotalSupplyKw = 20f,
                TotalDemandKw = 12f,
                ApcBatteryCharge = 0.8f,
                GridMeetsLoad = true,
            };

            Assert.AreEqual(ApcPowerState.Nominal, ApcStatusDeriver.DerivePowerState(stats));
        }

        [Test]
        public void NoCell_IsCritical_AndMissing_EvenWithGridPower()
        {
            var stats = new CircuitStats
            {
                TotalSupplyKw = 20f,
                TotalDemandKw = 12f,
                ApcBatteryCharge = 0f,
                GridMeetsLoad = true,
                ApcCellMissing = true,
            };

            Assert.AreEqual(ApcPowerState.Critical, ApcStatusDeriver.DerivePowerState(stats), "no cell, nothing is powered");
            Assert.AreEqual(ApcBatteryState.Missing, ApcStatusDeriver.DeriveBatteryState(stats));
        }

        [Test]
        public void PanelPowered_NeedsACell_AndSomethingToDrawOn()
        {
            Assert.IsTrue(ApcStatusDeriver.PanelPowered(false, true, 1f, 0f), "running on the cell");
            Assert.IsTrue(ApcStatusDeriver.PanelPowered(false, true, 0f, 1f), "flat cell, live grid");
            Assert.IsFalse(ApcStatusDeriver.PanelPowered(false, true, 0f, 0f), "flat cell, no grid");
            Assert.IsFalse(ApcStatusDeriver.PanelPowered(false, false, 0f, 5f), "no cell, whatever the grid does");
            Assert.IsFalse(ApcStatusDeriver.PanelPowered(true, true, 1f, 5f), "broken");
        }

        [TestCase(1f, 10f, ApcBatteryState.Charged)]
        [TestCase(0.5f, 10f, ApcBatteryState.Charging)]
        [TestCase(0.5f, 0f, ApcBatteryState.NotCharging)]
        public void ACellBelowFull_IsChargingOnlyWhileTheGridHasSpare(float charge, float gridKw, ApcBatteryState expected)
        {
            CircuitStats stats = new() { ApcBatteryCharge = charge, GridAvailableKw = gridKw, GridMeetsLoad = true };

            Assert.AreEqual(expected, ApcStatusDeriver.DeriveBatteryState(stats));
            Assert.AreEqual(ApcBatteryState.NotCharging, ApcStatusDeriver.DeriveBatteryState(stats, mayCharge: false), "switched off");
        }

        [Test]
        public void ALowCell_IsNoPowerFailure_WhileTheGridHasPowerAndNothingDraws()
        {
            CircuitStats stats = new() { ApcBatteryCharge = 0.1f, GridAvailableKw = 10f, GridMeetsLoad = true };

            Assert.AreEqual(ApcPowerState.Nominal, ApcStatusDeriver.DerivePowerState(stats));
        }
    }
}
