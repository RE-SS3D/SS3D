using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.UI.MachineInterface;

namespace EditorTests
{
    public class AirAlarmInterfaceInteractionTests
    {
        [Test]
        public void ApplyPresetMode_RequiresAccessGranted()
        {
            AirAlarmInterfaceViewModel model = AirAlarmInterfaceViewModel.CreateNormal();
            model.AccessGranted = false;

            AirAlarmInterfaceInteractionLogic.ApplyAction(
                model,
                MachineInterfaceControlIds.Atmos.PresetMode,
                (int)AirAlarmPresetMode.Panic);

            Assert.AreEqual(AirAlarmPresetMode.Filtering, model.ActiveMode);
        }

        [Test]
        public void ApplyPresetMode_UpdatesModeWhenAccessGranted()
        {
            AirAlarmInterfaceViewModel model = AirAlarmInterfaceViewModel.CreateNormal();
            model.AccessGranted = true;

            AirAlarmInterfaceInteractionLogic.ApplyAction(
                model,
                MachineInterfaceControlIds.Atmos.PresetMode,
                (int)AirAlarmPresetMode.Panic);

            Assert.AreEqual(AirAlarmPresetMode.Panic, model.ActiveMode);
        }

        // Guards: each mode's orders against /tg/'s air_alarm_modes.dm, through the panel's prediction, which reads the table the
        // server's dispatcher reads (AirAlarmModeRules) · Not cheaper because: this is the cheap tier
        [TestCase(AirAlarmPresetMode.Filtering, 101, true, false, false, false)]
        [TestCase(AirAlarmPresetMode.Contaminated, 101, true, false, true, true)]
        [TestCase(AirAlarmPresetMode.Draught, 203, true, true, false, false)]
        [TestCase(AirAlarmPresetMode.Refill, 304, true, false, false, false)]
        [TestCase(AirAlarmPresetMode.Cycle, -1, true, true, true, false)]
        [TestCase(AirAlarmPresetMode.Siphon, -1, true, true, false, false)]
        [TestCase(AirAlarmPresetMode.Panic, -1, true, true, true, false)]
        [TestCase(AirAlarmPresetMode.Off, -1, false, false, false, false)]
        public void EachMode_OrdersTheRoomsDevices(
            AirAlarmPresetMode mode, int ventKpa, bool scrubs, bool siphons, bool fast, bool takesToxins)
        {
            AirAlarmConnectedDevice vent = new() { Kind = AirAlarmConnectedDeviceKind.Vent, TargetKpa = 5f, ChecksRoom = false, ChecksLine = true };
            AirAlarmConnectedDevice scrubber = new() { Kind = AirAlarmConnectedDeviceKind.Scrubber };
            AirAlarmInterfaceViewModel model = new() { ConnectedDevices = { vent, scrubber } };

            AirAlarmInterfaceInteractionLogic.ApplyPresetMode(model, mode);

            Assert.AreEqual(ventKpa >= 0, vent.Powered);
            if (vent.Powered)
            {
                Assert.AreEqual(ventKpa, vent.TargetKpa);
                Assert.IsTrue(vent.ChecksRoom && !vent.ChecksLine, "A mode puts the vents back on the room's pressure");
            }

            Assert.AreEqual(scrubs, scrubber.Powered);
            if (!scrubs)
                return;

            Assert.AreEqual(siphons, scrubber.Siphons);
            Assert.AreEqual(fast, scrubber.Wide);
            Assert.AreEqual(fast ? AtmosPortConstants.ScrubberMaxFlowRate : AtmosPortConstants.ScrubberNormalFlowRate, scrubber.FlowRate);
            if (!siphons)
            {
                Assert.That(
                    ScrubberGasFilters.Keys,
                    Has.All.Matches<string>(key => scrubber.Filters[key] == (key == "CO2" || (key == "Toxins" && takesToxins))));
            }
        }

        [Test]
        public void Cycle_GoesBackToFiltering_OnlyOnceTheRoomIsEmpty()
        {
            Assert.IsFalse(AirAlarmModeRules.CycleHasEmptied(AirAlarmPresetMode.Cycle, 5.1f));
            Assert.IsTrue(AirAlarmModeRules.CycleHasEmptied(AirAlarmPresetMode.Cycle, 5f));
            Assert.IsFalse(AirAlarmModeRules.CycleHasEmptied(AirAlarmPresetMode.Panic, 0f), "A panic siphon keeps going");
        }

        [Test]
        public void DeviceSettings_NeedAccess_AndOnlyReachTheSelectedDevice()
        {
            AirAlarmConnectedDevice vent = new() { Id = "1", Kind = AirAlarmConnectedDeviceKind.Vent, TargetKpa = 101f };
            AirAlarmConnectedDevice scrubber = new() { Id = "2", Kind = AirAlarmConnectedDeviceKind.Scrubber };
            AirAlarmInterfaceViewModel model = new() { ConnectedDevices = { vent, scrubber }, SelectedDeviceId = "2" };

            AirAlarmInterfaceInteractionLogic.ApplyBool(model, MachineInterfaceControlIds.Atmos.Warnings, false);
            AirAlarmInterfaceInteractionLogic.ApplyNumeric(model, MachineInterfaceControlIds.Atmos.FlowRate, 1f);
            Assert.IsTrue(model.WarnsOnUnsafeAir);
            Assert.AreEqual(AtmosPortConstants.ScrubberNormalFlowRate, scrubber.FlowRate, "Locked without an ID");

            model.AccessGranted = true;
            AirAlarmInterfaceInteractionLogic.ApplyBool(model, MachineInterfaceControlIds.Atmos.Warnings, false);
            AirAlarmInterfaceInteractionLogic.ApplyBool(model, MachineInterfaceControlIds.Atmos.Wide, true);
            AirAlarmInterfaceInteractionLogic.ApplyNumeric(model, MachineInterfaceControlIds.Atmos.FlowRate, 100f);
            AirAlarmInterfaceInteractionLogic.ApplyAction(model, MachineInterfaceControlIds.Atmos.TargetPressure, 150);
            Assert.IsFalse(model.WarnsOnUnsafeAir);
            Assert.IsTrue(scrubber.Wide);
            Assert.AreEqual(AtmosPortConstants.ScrubberMaxFlowRate, scrubber.FlowRate);
            Assert.AreEqual(101f, vent.TargetKpa, "The vent isn't selected");

            model.SelectedDeviceId = "1";
            AirAlarmInterfaceInteractionLogic.ApplyAction(model, MachineInterfaceControlIds.Atmos.TargetPressure, 150);
            AirAlarmInterfaceInteractionLogic.ApplyAction(model, MachineInterfaceControlIds.Atmos.LineMinimum, 99999);
            Assert.AreEqual(150f, vent.TargetKpa);
            Assert.AreEqual(AtmosPortConstants.VentMaxPressureKpa, vent.LineMinimumKpa, "A typed pressure is clamped");

            AirAlarmInterfaceInteractionLogic.ApplyBool(model, MachineInterfaceControlIds.Atmos.Overclock, true);
            Assert.IsTrue(vent.Overclocked);
            Assert.IsFalse(scrubber.Overclocked);
            vent.FanBroken = true;
            AirAlarmInterfaceInteractionLogic.ApplyBool(model, MachineInterfaceControlIds.Atmos.Overclock, true);
            Assert.IsFalse(vent.Overclocked, "A broken fan can't be overclocked");
        }
    }
}
