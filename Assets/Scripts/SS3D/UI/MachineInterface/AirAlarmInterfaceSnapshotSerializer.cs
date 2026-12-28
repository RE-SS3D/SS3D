using FishNet.Serializing;
using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    public static class AirAlarmInterfaceSnapshotSerializer
    {
        public static void WriteAirAlarmInterfaceSnapshot(this Writer writer, AirAlarmInterfaceSnapshot snapshot)
        {
            List<AirAlarmDeviceSnapshot> devices = snapshot.ConnectedDevices ?? new List<AirAlarmDeviceSnapshot>();

            writer.WriteInt32(snapshot.MachineObjectId);
            writer.WriteString(snapshot.InterfaceId);
            writer.WriteString(snapshot.Title);
            writer.WriteString(snapshot.ModelLabel);
            writer.WriteString(snapshot.DeviceTitle);
            writer.WriteString(snapshot.Subtitle);
            writer.WriteString(snapshot.AreaName);
            writer.WriteBoolean(snapshot.PowerOk);
            writer.WriteUInt8Unpacked(snapshot.Scenario);
            writer.WriteUInt8Unpacked(snapshot.AlarmState);
            writer.WriteUInt8Unpacked(snapshot.Indicator);
            writer.WriteBoolean(snapshot.AccessGranted);
            writer.WriteBoolean(snapshot.AccessScanning);
            writer.WriteBoolean(snapshot.AccessDenied);
            writer.WriteSingle(snapshot.PressureKpa);
            writer.WriteSingle(snapshot.OxygenFraction);
            writer.WriteSingle(snapshot.CarbonDioxideFraction);
            writer.WriteSingle(snapshot.NitrogenFraction);
            writer.WriteSingle(snapshot.PlasmaFraction);
            writer.WriteSingle(snapshot.TemperatureKelvin);
            writer.WriteBoolean(snapshot.HasSample);
            writer.WriteUInt8Unpacked(snapshot.ActiveMode);
            writer.WriteBoolean(snapshot.WarnsOnUnsafeAir);
            writer.WriteBoolean(snapshot.ReadsSensor);
            writer.WriteString(snapshot.SelectedDeviceId ?? string.Empty);
            writer.WriteUInt16((ushort)devices.Count);

            foreach (AirAlarmDeviceSnapshot device in devices)
            {
                WriteDevice(writer, device);
            }
        }

        public static AirAlarmInterfaceSnapshot ReadAirAlarmInterfaceSnapshot(this Reader reader)
        {
            AirAlarmInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = reader.ReadInt32(),
                InterfaceId = reader.ReadStringAllocated(),
                Title = reader.ReadStringAllocated(),
                ModelLabel = reader.ReadStringAllocated(),
                DeviceTitle = reader.ReadStringAllocated(),
                Subtitle = reader.ReadStringAllocated(),
                AreaName = reader.ReadStringAllocated(),
                PowerOk = reader.ReadBoolean(),
                Scenario = reader.ReadUInt8Unpacked(),
                AlarmState = reader.ReadUInt8Unpacked(),
                Indicator = reader.ReadUInt8Unpacked(),
                AccessGranted = reader.ReadBoolean(),
                AccessScanning = reader.ReadBoolean(),
                AccessDenied = reader.ReadBoolean(),
                PressureKpa = reader.ReadSingle(),
                OxygenFraction = reader.ReadSingle(),
                CarbonDioxideFraction = reader.ReadSingle(),
                NitrogenFraction = reader.ReadSingle(),
                PlasmaFraction = reader.ReadSingle(),
                TemperatureKelvin = reader.ReadSingle(),
                HasSample = reader.ReadBoolean(),
                ActiveMode = reader.ReadUInt8Unpacked(),
                WarnsOnUnsafeAir = reader.ReadBoolean(),
                ReadsSensor = reader.ReadBoolean(),
                SelectedDeviceId = reader.ReadStringAllocated(),
            };

            ushort deviceCount = reader.ReadUInt16();
            snapshot.ConnectedDevices = new List<AirAlarmDeviceSnapshot>(deviceCount);
            for (int i = 0; i < deviceCount; i++)
            {
                snapshot.ConnectedDevices.Add(ReadDevice(reader));
            }

            return snapshot;
        }

        public static AirAlarmDeviceSnapshot ToDeviceSnapshot(AirAlarmConnectedDevice device)
        {
            device.Filters ??= new Dictionary<string, bool>();

            return new AirAlarmDeviceSnapshot
            {
                Id = device.Id,
                Name = device.Name,
                Kind = (byte)device.Kind,
                Powered = device.Powered,
                TargetKpa = device.TargetKpa,
                RoomKpa = device.RoomKpa,
                LineKpa = device.LineKpa,
                ChecksRoom = device.ChecksRoom,
                ChecksLine = device.ChecksLine,
                LineMinimumKpa = device.LineMinimumKpa,
                Overclocked = device.Overclocked,
                FanWearPercent = device.FanWearPercent,
                FanBroken = device.FanBroken,
                Siphons = device.Siphons,
                Wide = device.Wide,
                FlowRate = device.FlowRate,
                FilterO2 = device.Filters.TryGetValue("O2", out bool o2) && o2,
                FilterN2 = device.Filters.TryGetValue("N2", out bool n2) && n2,
                FilterCo2 = device.Filters.TryGetValue("CO2", out bool co2) && co2,
                FilterToxins = device.Filters.TryGetValue("Toxins", out bool toxins) && toxins,
            };
        }

        public static AirAlarmConnectedDevice ToConnectedDevice(AirAlarmDeviceSnapshot snapshot)
        {
            return new AirAlarmConnectedDevice
            {
                Id = snapshot.Id,
                Kind = (AirAlarmConnectedDeviceKind)snapshot.Kind,
                Name = string.IsNullOrEmpty(snapshot.Name) ? snapshot.Id : snapshot.Name,
                Powered = snapshot.Powered,
                TargetKpa = snapshot.TargetKpa,
                RoomKpa = snapshot.RoomKpa,
                LineKpa = snapshot.LineKpa,
                ChecksRoom = snapshot.ChecksRoom,
                ChecksLine = snapshot.ChecksLine,
                LineMinimumKpa = snapshot.LineMinimumKpa,
                Overclocked = snapshot.Overclocked,
                FanWearPercent = snapshot.FanWearPercent,
                FanBroken = snapshot.FanBroken,
                Siphons = snapshot.Siphons,
                Wide = snapshot.Wide,
                FlowRate = snapshot.FlowRate,
                Filters = new Dictionary<string, bool>
                {
                    ["O2"] = snapshot.FilterO2,
                    ["N2"] = snapshot.FilterN2,
                    ["CO2"] = snapshot.FilterCo2,
                    ["Toxins"] = snapshot.FilterToxins,
                },
            };
        }

        private static void WriteDevice(Writer writer, AirAlarmDeviceSnapshot device)
        {
            writer.WriteString(device.Id ?? string.Empty);
            writer.WriteString(device.Name ?? string.Empty);
            writer.WriteUInt8Unpacked(device.Kind);
            writer.WriteBoolean(device.Powered);
            writer.WriteSingle(device.TargetKpa);
            writer.WriteSingle(device.RoomKpa);
            writer.WriteSingle(device.LineKpa);
            writer.WriteBoolean(device.FilterO2);
            writer.WriteBoolean(device.FilterN2);
            writer.WriteBoolean(device.FilterCo2);
            writer.WriteBoolean(device.FilterToxins);
            writer.WriteBoolean(device.ChecksRoom);
            writer.WriteBoolean(device.ChecksLine);
            writer.WriteInt32(device.LineMinimumKpa);
            writer.WriteBoolean(device.Overclocked);
            writer.WriteInt32(device.FanWearPercent);
            writer.WriteBoolean(device.FanBroken);
            writer.WriteBoolean(device.Siphons);
            writer.WriteBoolean(device.Wide);
            writer.WriteInt32(device.FlowRate);
        }

        private static AirAlarmDeviceSnapshot ReadDevice(Reader reader)
        {
            return new AirAlarmDeviceSnapshot
            {
                Id = reader.ReadStringAllocated(),
                Name = reader.ReadStringAllocated(),
                Kind = reader.ReadUInt8Unpacked(),
                Powered = reader.ReadBoolean(),
                TargetKpa = reader.ReadSingle(),
                RoomKpa = reader.ReadSingle(),
                LineKpa = reader.ReadSingle(),
                FilterO2 = reader.ReadBoolean(),
                FilterN2 = reader.ReadBoolean(),
                FilterCo2 = reader.ReadBoolean(),
                FilterToxins = reader.ReadBoolean(),
                ChecksRoom = reader.ReadBoolean(),
                ChecksLine = reader.ReadBoolean(),
                LineMinimumKpa = reader.ReadInt32(),
                Overclocked = reader.ReadBoolean(),
                FanWearPercent = reader.ReadInt32(),
                FanBroken = reader.ReadBoolean(),
                Siphons = reader.ReadBoolean(),
                Wide = reader.ReadBoolean(),
                FlowRate = reader.ReadInt32(),
            };
        }
    }
}
