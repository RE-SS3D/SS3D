using SS3D.Systems.Atmospherics.Pipes;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Client-side air alarm UI state transitions (mirrors design prototype behaviour).
    /// </summary>
    public static class AirAlarmInterfaceInteractionLogic
    {
        private static readonly string[] FilterKeys = { "O2", "N2", "CO2", "Toxins" };

        public static void ApplyAction(AirAlarmInterfaceViewModel model, byte controlId, int value)
        {
            if (model == null)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.PresetMode:
                {
                    if (model.AccessGranted)
                    {
                        ApplyPresetMode(model, (AirAlarmPresetMode)value);
                    }

                    break;
                }

                case MachineInterfaceControlIds.Atmos.SelectDevice:
                {
                    ToggleDeviceSelection(model, value);
                    break;
                }

                case MachineInterfaceControlIds.Atmos.CloseDevice:
                {
                    model.SelectedDeviceId = null;
                    break;
                }

                case MachineInterfaceControlIds.Atmos.DeviceFilter:
                {
                    if (model.AccessGranted)
                    {
                        ToggleSelectedDeviceFilter(model, value);
                    }

                    break;
                }

                // A typed pressure carries the number itself.
                case MachineInterfaceControlIds.Atmos.TargetPressure:
                case MachineInterfaceControlIds.Atmos.LineMinimum:
                {
                    if (model.AccessGranted)
                    {
                        SetSelectedVentPressure(model, controlId, _ => VentController.ClampPressureKpa(value));
                    }

                    break;
                }
            }
        }

        public static void ApplyBool(AirAlarmInterfaceViewModel model, byte controlId, bool value)
        {
            if (model == null || !model.AccessGranted)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.Warnings)
            {
                model.WarnsOnUnsafeAir = value;
                return;
            }

            AirAlarmConnectedDevice device = GetSelectedDevice(model);
            if (device == null)
            {
                return;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Atmos.Power:
                    device.Powered = value;
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksRoom:
                    device.ChecksRoom = value;
                    break;
                case MachineInterfaceControlIds.Atmos.ChecksLine:
                    device.ChecksLine = value;
                    break;
                case MachineInterfaceControlIds.Atmos.Overclock:
                    device.Overclocked = value && device.Kind == AirAlarmConnectedDeviceKind.Vent && !device.FanBroken;
                    break;
                case MachineInterfaceControlIds.Atmos.Siphon:
                    device.Siphons = value;
                    break;
                case MachineInterfaceControlIds.Atmos.Wide:
                    device.Wide = value;
                    break;
            }
        }

        public static void ApplyNumeric(AirAlarmInterfaceViewModel model, byte controlId, float delta)
        {
            if (model == null || !model.AccessGranted)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.FlowRate)
            {
                AirAlarmConnectedDevice device = GetSelectedDevice(model);
                if (device != null && device.Kind == AirAlarmConnectedDeviceKind.Scrubber)
                {
                    device.FlowRate = Mathf.Clamp(
                        device.FlowRate + Mathf.RoundToInt(delta), 1, AtmosPortConstants.ScrubberMaxFlowRate);
                }

                return;
            }

            SetSelectedVentPressure(model, controlId, current => VentController.StepPressureKpa(current, delta));
        }

        /// <summary>Predicts what the server's <see cref="AirAlarmPresetDispatcher"/> does, by the same rules.</summary>
        public static void ApplyPresetMode(AirAlarmInterfaceViewModel model, AirAlarmPresetMode mode)
        {
            model.ActiveMode = mode;
            VentOrder vents = AirAlarmModeRules.VentsIn(mode);
            ScrubberOrder scrubbers = AirAlarmModeRules.ScrubbersIn(mode);

            foreach (AirAlarmConnectedDevice device in model.ConnectedDevices)
            {
                bool isVent = device.Kind == AirAlarmConnectedDeviceKind.Vent;
                device.Powered = isVent ? vents.On : scrubbers.On;
                if (!device.Powered)
                {
                    continue;
                }

                if (isVent)
                {
                    device.TargetKpa = vents.TargetKpa;
                    device.ChecksRoom = true;
                    device.ChecksLine = false;
                    continue;
                }

                device.Siphons = scrubbers.Siphons;
                device.Wide = scrubbers.Wide;
                device.FlowRate = scrubbers.FlowRate;
                if (!scrubbers.Siphons)
                {
                    SetScrubberFilters(device, o2: false, n2: false, co2: true, toxins: scrubbers.TakesToxins);
                }
            }
        }

        private static void SetSelectedVentPressure(AirAlarmInterfaceViewModel model, byte controlId, Func<int, int> change)
        {
            AirAlarmConnectedDevice device = GetSelectedDevice(model);
            if (device == null || device.Kind != AirAlarmConnectedDeviceKind.Vent)
            {
                return;
            }

            if (controlId == MachineInterfaceControlIds.Atmos.TargetPressure)
            {
                device.TargetKpa = change(Mathf.RoundToInt(device.TargetKpa));
            }
            else if (controlId == MachineInterfaceControlIds.Atmos.LineMinimum)
            {
                device.LineMinimumKpa = change(device.LineMinimumKpa);
            }
        }

        private static void ToggleDeviceSelection(AirAlarmInterfaceViewModel model, int deviceIndex)
        {
            if (deviceIndex < 0 || deviceIndex >= model.ConnectedDevices.Count)
            {
                model.SelectedDeviceId = null;
                return;
            }

            string deviceId = model.ConnectedDevices[deviceIndex].Id;
            model.SelectedDeviceId = model.SelectedDeviceId == deviceId ? null : deviceId;
        }

        private static void ToggleSelectedDeviceFilter(AirAlarmInterfaceViewModel model, int filterIndex)
        {
            AirAlarmConnectedDevice device = GetSelectedDevice(model);
            if (device == null
                || device.Kind != AirAlarmConnectedDeviceKind.Scrubber
                || filterIndex < 0
                || filterIndex >= FilterKeys.Length)
            {
                return;
            }

            string key = FilterKeys[filterIndex];
            device.Filters ??= new Dictionary<string, bool>();
            device.Filters.TryGetValue(key, out bool current);
            device.Filters[key] = !current;
        }

        public static AirAlarmConnectedDevice GetSelectedDevice(AirAlarmInterfaceViewModel model)
        {
            if (string.IsNullOrEmpty(model.SelectedDeviceId))
            {
                return null;
            }

            foreach (AirAlarmConnectedDevice device in model.ConnectedDevices)
            {
                if (device.Id == model.SelectedDeviceId)
                {
                    return device;
                }
            }

            return null;
        }

        private static void SetScrubberFilters(
            AirAlarmConnectedDevice device,
            bool o2,
            bool n2,
            bool co2,
            bool toxins)
        {
            device.Filters ??= new Dictionary<string, bool>();
            device.Filters["O2"] = o2;
            device.Filters["N2"] = n2;
            device.Filters["CO2"] = co2;
            device.Filters["Toxins"] = toxins;
        }
    }
}
