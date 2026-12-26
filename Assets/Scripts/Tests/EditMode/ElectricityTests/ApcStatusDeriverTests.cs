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
            Assert.AreEqual(ApcBatteryState.Missing, ApcStatusDeriver.DeriveBatteryState(stats, ApcBatteryState.NotCharging));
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

        [TestCase(1f, false, ApcBatteryState.Charged)]
        [TestCase(0.5f, true, ApcBatteryState.Charging)]
        [TestCase(0.5f, false, ApcBatteryState.NotCharging)]
        public void ACellBelowFull_IsChargingOnlyWhileItTakesSome(float charge, bool tookCharge, ApcBatteryState expected)
        {
            Assert.AreEqual(expected, ApcStatusDeriver.DeriveCellState(true, charge, true, tookCharge));
            Assert.AreEqual(ApcBatteryState.NotCharging, ApcStatusDeriver.DeriveCellState(true, charge, false, tookCharge), "switched off");
            Assert.AreEqual(ApcBatteryState.Missing, ApcStatusDeriver.DeriveCellState(false, charge, true, tookCharge), "a dead panel");
        }

        [Test]
        public void AFlatCellOnALiveGrid_KeepsThePanelLit_WithChargingOff()
        {
            bool lit = ApcStatusDeriver.PanelPowered(false, true, 0f, 5f);

            Assert.AreEqual(ApcBatteryState.NotCharging, ApcStatusDeriver.DeriveCellState(lit, 0f, false, false));
        }

        [Test]
        public void ThePanelAndTheWall_SayTheSame_WhenTheRoomUsesUpTheSupply()
        {
            CircuitStats stats = new() { ApcBatteryCharge = 0.5f, GridAvailableKw = 10f, GridMeetsLoad = true };
            ApcBatteryState wall = ApcStatusDeriver.DeriveCellState(true, 0.5f, true, tookCharge: false);

            Assert.AreEqual(ApcBatteryState.NotCharging, wall);
            Assert.AreEqual(wall, ApcStatusDeriver.DeriveBatteryState(stats, wall));
        }

        [Test]
        public void ALowCell_IsNoPowerFailure_WhileTheGridHasPowerAndNothingDraws()
        {
            CircuitStats stats = new() { ApcBatteryCharge = 0.1f, GridAvailableKw = 10f, GridMeetsLoad = true };

            Assert.AreEqual(ApcPowerState.Nominal, ApcStatusDeriver.DerivePowerState(stats));
        }
    }
}
