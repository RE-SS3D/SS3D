using NUnit.Framework;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;

namespace SS3D.Tests.EditMode.Atmospherics
{
    /// <summary>
    /// A stepper's MIN and MAX ask for <see cref="NumericStepper.LimitDelta"/> steps: each atmos panel's optimistic value
    /// lands on its range's ends, as the server's clamped setters do.
    /// </summary>
    public sealed class StepperLimitTests
    {
        private static void Apply(object model, byte control, float delta)
        {
            MachineOptimisticControlRegistry.EnsureRegistered();
            Assert.IsTrue(MachineOptimisticControlRegistry.TryGet(model.GetType(), out IMachineOptimisticControlHandler handler));
            handler.ApplyNumeric(model, control, delta, default);
        }

        [Test]
        public void MinAndMax_RunEachAtmosSettingToItsEnds()
        {
            VentInterfaceViewModel vent = new() { AccessGranted = true };
            Apply(vent, MachineInterfaceControlIds.Atmos.TargetPressure, NumericStepper.LimitDelta);
            Assert.AreEqual(AtmosPortConstants.VentMaxPressureKpa, vent.TargetPressureKpa);
            Apply(vent, MachineInterfaceControlIds.Atmos.TargetPressure, -NumericStepper.LimitDelta);
            Assert.AreEqual(0, vent.TargetPressureKpa);

            Apply(vent, MachineInterfaceControlIds.Atmos.LineMinimum, NumericStepper.LimitDelta);
            Assert.AreEqual(AtmosPortConstants.VentMaxPressureKpa, vent.LineMinimumKpa);
            Apply(vent, MachineInterfaceControlIds.Atmos.LineMinimum, -NumericStepper.LimitDelta);
            Assert.AreEqual(0, vent.LineMinimumKpa);

            ScrubberInterfaceViewModel scrubber = new() { AccessGranted = true };
            Apply(scrubber, MachineInterfaceControlIds.Atmos.FlowRate, NumericStepper.LimitDelta);
            Assert.AreEqual(AtmosPortConstants.ScrubberMaxFlowRate, scrubber.FlowRate);
            Apply(scrubber, MachineInterfaceControlIds.Atmos.FlowRate, -NumericStepper.LimitDelta);
            Assert.AreEqual(1, scrubber.FlowRate);

            PumpInterfaceViewModel pump = new() { AccessGranted = true };
            Apply(pump, MachineInterfaceControlIds.Atmos.TargetPressure, NumericStepper.LimitDelta);
            Assert.AreEqual(AtmosPortConstants.MaxTargetPressureKpa, pump.TargetOutletPressureKpa);
            Apply(pump, MachineInterfaceControlIds.Atmos.TargetPressure, -NumericStepper.LimitDelta);
            Assert.AreEqual(0, pump.TargetOutletPressureKpa);

            CanisterInterfaceViewModel canister = new();
            Apply(canister, MachineInterfaceControlIds.Atmos.TargetPressure, NumericStepper.LimitDelta);
            Assert.AreEqual((int)CanisterRelease.MaxReleaseKpa, canister.ReleasePressureKpa);
            Apply(canister, MachineInterfaceControlIds.Atmos.TargetPressure, -NumericStepper.LimitDelta);
            Assert.AreEqual((int)CanisterRelease.ClampReleaseKpa(0f), canister.ReleasePressureKpa);
        }

        [TestCase("150 kPa", true, 150)]
        [TestCase(" 4500", true, 4500)]
        [TestCase("101.3", true, 101)]
        [TestCase("-5", true, -5)]
        [TestCase("1e30", false, 0)]
        [TestCase("NaN", false, 0)]
        [TestCase("full", false, 0)]
        [TestCase("", false, 0)]
        public void ATypedNumber_IsReadWithOrWithoutItsUnit(string text, bool reads, int expected)
        {
            Assert.AreEqual(reads, NumericStepper.TryReadNumber(text, out int number));
            Assert.AreEqual(expected, number);
        }

        [Test]
        public void ATypedVentPressure_IsClampedToTheVentsRange()
        {
            VentInterfaceViewModel vent = new() { AccessGranted = true };
            Enter(vent, MachineInterfaceControlIds.Atmos.LineMinimum, 150);
            Enter(vent, MachineInterfaceControlIds.Atmos.TargetPressure, 9000);
            Assert.AreEqual(150, vent.LineMinimumKpa);
            Assert.AreEqual(AtmosPortConstants.VentMaxPressureKpa, vent.TargetPressureKpa);

            vent.AccessGranted = false;
            Enter(vent, MachineInterfaceControlIds.Atmos.LineMinimum, 900);
            Assert.AreEqual(150, vent.LineMinimumKpa, "a locked panel takes nothing");
        }

        private static void Enter(object model, byte control, int value)
        {
            MachineOptimisticControlRegistry.EnsureRegistered();
            Assert.IsTrue(MachineOptimisticControlRegistry.TryGet(model.GetType(), out IMachineOptimisticControlHandler handler));
            handler.ApplyAction(model, control, value, default);
        }

        [Test]
        public void TheScrubbersRateReadsInMolesPerSecond()
        {
            Assert.AreEqual(AtmosPortConstants.ScrubberRatedFlowMolesPerSecond,
                ScrubberController.GetRatedFlowMolesPerSecond(AtmosPortConstants.ScrubberMaxFlowRate), 0.001f);
        }
    }
}
