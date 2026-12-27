using System;
using SS3D.Systems.Electricity;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    internal static class AccessGatedOptimisticHelpers
    {
        public static void ToggleAccessScan(IAccessGatedInterfaceViewModel model)
        {
            if (model.AccessGranted)
            {
                model.AccessGranted = false;
                model.AccessScanning = false;
                model.AccessDenied = false;
            }
            else if (!model.AccessScanning)
            {
                model.AccessScanning = true;
                model.AccessDenied = false;
            }
        }
    }

    internal sealed class ApcOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(ApcInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not ApcInterfaceViewModel apc || !apc.AccessGranted)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Apc.MainBreaker:
                    apc.MainBreakerOn = isOn;
                    apc.PredictFed();
                    break;
                case MachineInterfaceControlIds.Apc.ChargeMode:
                    apc.ChargeModeOn = isOn;
                    break;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not ApcInterfaceViewModel apc)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Apc.ReadId)
            {
                // Locking takes access (ApcController.LockingNeedsAccess), so only the server knows whether it will lock.
                if (!apc.AccessGranted)
                {
                    AccessGatedOptimisticHelpers.ToggleAccessScan(apc);
                }

                return;
            }

            if (!apc.AccessGranted)
            {
                return;
            }

            ApcChannelSetting setting = (ApcChannelSetting)value;
            string channelId;
            switch (controlId)
            {
                case MachineInterfaceControlIds.Apc.Lighting:
                    apc.LightingSetting = setting;
                    channelId = "lighting";
                    break;
                case MachineInterfaceControlIds.Apc.Equipment:
                    apc.EquipmentSetting = setting;
                    channelId = "equipment";
                    break;
                case MachineInterfaceControlIds.Apc.Environment:
                    apc.EnvironmentSetting = setting;
                    channelId = "environment";
                    break;
                default:
                    return;
            }

            apc.PredictFed();
            callbacks.ChannelToggled?.Invoke(channelId, setting != ApcChannelSetting.Off);
        }
    }

    internal sealed class SmesOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(SmesInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not SmesInterfaceViewModel smes || !smes.AccessGranted)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Smes.Input:
                    smes.InputEnabled = isOn;
                    break;
                case MachineInterfaceControlIds.Smes.Output:
                    smes.OutputEnabled = isOn;
                    break;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not SmesInterfaceViewModel smes || !smes.AccessGranted)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Smes.Input:
                    smes.InputMaxKw = Math.Clamp(smes.InputMaxKw + delta, SmesController.MinRateKw, SmesController.MaxRateKw);
                    break;
                case MachineInterfaceControlIds.Smes.Output:
                    smes.OutputMaxKw = Math.Clamp(smes.OutputMaxKw + delta, SmesController.MinRateKw, SmesController.MaxRateKw);
                    break;
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is SmesInterfaceViewModel smes && controlId == MachineInterfaceControlIds.Smes.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(smes);
            }
        }
    }

    internal sealed class VendingOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(VendingInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not VendingInterfaceViewModel vending)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Vending.SelectProduct:
                    if (value >= 0 && value < vending.Products.Count && vending.Products[value].CanSelect)
                    {
                        vending.VendingProductIndex = value;
                    }

                    break;
                case MachineInterfaceControlIds.Vending.TakeTrayItem:
                    if (value >= 0 && value < vending.TrayItems.Count)
                    {
                        vending.TrayItems.RemoveAt(value);
                    }

                    break;
            }
        }
    }

    internal sealed class ScrubberOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(ScrubberInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not ScrubberInterfaceViewModel scrubber || !scrubber.AccessGranted)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.Power:
                    scrubber.Powered = isOn;
                    break;
                case MachineInterfaceControlIds.Atmos.Siphon:
                    scrubber.Siphons = isOn;
                    break;
                case MachineInterfaceControlIds.Atmos.Wide:
                    scrubber.Wide = isOn;
                    break;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is ScrubberInterfaceViewModel scrubber
                && controlId == MachineInterfaceControlIds.Atmos.FlowRate
                && scrubber.AccessGranted)
            {
                scrubber.FlowRate = Math.Clamp(scrubber.FlowRate + (int)delta, 1, 10);
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not ScrubberInterfaceViewModel scrubber)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(scrubber);
                return;
            }

            if (controlId != MachineInterfaceControlIds.Atmos.DeviceFilter
                || !scrubber.AccessGranted
                || value < 0
                || value >= ScrubberGasFilters.KeyCount)
            {
                return;
            }

            string key = ScrubberGasFilters.Keys[value];
            scrubber.Filters ??= ScrubberGasFilters.CreateDefaultMap();
            scrubber.Filters.TryGetValue(key, out bool current);
            scrubber.Filters[key] = !current;
        }
    }

    internal sealed class VentOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(VentInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not VentInterfaceViewModel vent || !vent.AccessGranted)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.Power:
                    vent.Powered = isOn;
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksRoom:
                    vent.ChecksRoom = isOn;
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksLine:
                    vent.ChecksLine = isOn;
                    break;
                case MachineInterfaceControlIds.Atmos.Overclock:
                    vent.Overclocked = isOn && !vent.FanBroken;
                    break;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not VentInterfaceViewModel vent || !vent.AccessGranted)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.TargetPressure)
            {
                vent.TargetPressureKpa = VentController.StepPressureKpa(vent.TargetPressureKpa, delta);
            }
            else if (controlId == MachineInterfaceControlIds.Atmos.LineMinimum)
            {
                vent.LineMinimumKpa = VentController.StepPressureKpa(vent.LineMinimumKpa, delta);
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not VentInterfaceViewModel vent)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(vent);
            }
            else if (vent.AccessGranted && controlId == MachineInterfaceControlIds.Atmos.TargetPressure)
            {
                vent.TargetPressureKpa = VentController.ClampPressureKpa(value);
            }
            else if (vent.AccessGranted && controlId == MachineInterfaceControlIds.Atmos.LineMinimum)
            {
                vent.LineMinimumKpa = VentController.ClampPressureKpa(value);
            }
        }
    }

    internal sealed class PumpOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(PumpInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is PumpInterfaceViewModel pump
                && controlId == MachineInterfaceControlIds.Atmos.Power
                && pump.AccessGranted)
            {
                pump.Powered = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is PumpInterfaceViewModel pump
                && controlId == MachineInterfaceControlIds.Atmos.TargetPressure
                && pump.AccessGranted)
            {
                int step = (int)MathF.Round(delta * 100f);
                if (pump.Regulation == PumpRegulation.Temperature)
                {
                    pump.TargetOutletPressureKpa = (int)Math.Clamp(
                        pump.TargetOutletPressureKpa + (step / 10),
                        AtmosThermomachine.MinTargetTemperature,
                        AtmosThermomachine.MaxTargetTemperature);
                }
                else if (pump.Regulation == PumpRegulation.Volume)
                {
                    pump.TargetLitresPerSecond = Math.Clamp(
                        pump.TargetLitresPerSecond + step,
                        0,
                        AtmosPortConstants.VolumePumpMaxLitresPerSecond);
                }
                else
                {
                    pump.TargetOutletPressureKpa = Math.Clamp(pump.TargetOutletPressureKpa + step, 0, AtmosPortConstants.MaxTargetPressureKpa);
                }
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is PumpInterfaceViewModel pump && controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(pump);
            }
        }
    }

    internal sealed class DisposalUnitOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(DisposalUnitInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not DisposalUnitInterfaceViewModel unit)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Disposal.Handle && !unit.HandleLocked)
            {
                unit.HandleDown = isOn;
            }
            else if (controlId == MachineInterfaceControlIds.Disposal.Pump && !unit.PumpLocked)
            {
                unit.PumpOn = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
        }
    }

    internal sealed class GravityGeneratorOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(GravityGeneratorInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is GravityGeneratorInterfaceViewModel generator
                && controlId == MachineInterfaceControlIds.Gravity.Breaker
                && !generator.PowerLocked)
            {
                generator.PowerOn = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
        }
    }

    internal sealed class GeneratorOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(GeneratorInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is GeneratorInterfaceViewModel generator
                && controlId == MachineInterfaceControlIds.Generator.Power
                && !generator.SwitchLocked)
            {
                generator.Running = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is GeneratorInterfaceViewModel generator && controlId == MachineInterfaceControlIds.Generator.Level)
            {
                generator.Level = GeneratorRules.ClampLevel(value, generator.LimiterOff);
            }
        }
    }

    internal sealed class CanisterOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(CanisterInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is CanisterInterfaceViewModel canister
                && controlId == MachineInterfaceControlIds.Atmos.Power
                && !canister.ControlsLocked)
            {
                canister.ValveOpen = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is CanisterInterfaceViewModel canister
                && controlId == MachineInterfaceControlIds.Atmos.TargetPressure
                && !canister.ControlsLocked)
            {
                float next = canister.ReleasePressureKpa
                    + (Math.Clamp(delta, -Components.NumericStepper.LimitDelta, Components.NumericStepper.LimitDelta) * CanisterRelease.ReleaseStepKpa);
                canister.ReleasePressureKpa = (int)MathF.Round(CanisterRelease.ClampReleaseKpa(next));
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
        }
    }

    internal sealed class FilterOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(FilterInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is FilterInterfaceViewModel filter
                && controlId == MachineInterfaceControlIds.Atmos.Power
                && filter.AccessGranted)
            {
                filter.Powered = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is FilterInterfaceViewModel filter
                && controlId == MachineInterfaceControlIds.Atmos.FlowRate
                && filter.AccessGranted)
            {
                filter.FlowLitresPerSecond = Math.Clamp(
                    filter.FlowLitresPerSecond + ((int)MathF.Round(delta) * AtmosPortConstants.FilterStepLitresPerSecond),
                    0,
                    AtmosPortConstants.FilterMaxLitresPerSecond);
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not FilterInterfaceViewModel filter)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(filter);
                return;
            }

            if (controlId != MachineInterfaceControlIds.Atmos.DeviceFilter || !filter.AccessGranted)
            {
                return;
            }

            foreach (GasFilterRowView gas in filter.Gases)
            {
                if (gas.Id == value)
                {
                    gas.Selected = !gas.Selected;
                }
            }
        }
    }

    internal sealed class MixerOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(MixerInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is MixerInterfaceViewModel mixer
                && controlId == MachineInterfaceControlIds.Atmos.Power
                && mixer.AccessGranted)
            {
                mixer.Powered = isOn;
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not MixerInterfaceViewModel mixer || !mixer.AccessGranted)
            {
                return;
            }

            int steps = (int)MathF.Round(delta);
            if (controlId == MachineInterfaceControlIds.Atmos.TargetPressure)
            {
                mixer.TargetOutletPressureKpa = Math.Clamp(
                    mixer.TargetOutletPressureKpa + steps * 100,
                    0,
                    AtmosPortConstants.MaxTargetPressureKpa);
            }
            else if (controlId == MachineInterfaceControlIds.Atmos.InletRatio)
            {
                mixer.Inlet1Percent = Math.Clamp(mixer.Inlet1Percent + steps * 5, 0, 100);
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is MixerInterfaceViewModel mixer && controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                AccessGatedOptimisticHelpers.ToggleAccessScan(mixer);
            }
        }
    }

    internal sealed class AirAlarmOptimisticControlHandler : IMachineOptimisticControlHandler
    {
        public Type ViewModelType => typeof(AirAlarmInterfaceViewModel);

        public void ApplyBool(object model, byte controlId, bool isOn, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is AirAlarmInterfaceViewModel airAlarm)
            {
                AirAlarmInterfaceInteractionLogic.ApplyBool(airAlarm, controlId, isOn);
            }
        }

        public void ApplyNumeric(object model, byte controlId, float delta, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is AirAlarmInterfaceViewModel airAlarm)
            {
                AirAlarmInterfaceInteractionLogic.ApplyNumeric(airAlarm, controlId, delta);
            }
        }

        public void ApplyAction(object model, byte controlId, int value, MachineOptimisticControlCallbacks callbacks)
        {
            if (model is not AirAlarmInterfaceViewModel airAlarm)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.ReadId)
            {
                if (airAlarm.AccessGranted)
                {
                    airAlarm.AccessGranted = false;
                    airAlarm.AccessScanning = false;
                    airAlarm.AccessDenied = false;
                    airAlarm.SelectedDeviceId = null;
                }
                else if (!airAlarm.AccessScanning)
                {
                    airAlarm.AccessScanning = true;
                    airAlarm.AccessDenied = false;
                }

                return;
            }

            AirAlarmInterfaceInteractionLogic.ApplyAction(airAlarm, controlId, value);
        }
    }
}
