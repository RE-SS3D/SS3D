using SS3D.Systems.Atmospherics.Pipes;

namespace SS3D.UI.MachineInterface
{
    public static class AirAlarmAreaDeviceMapper
    {
        public static AirAlarmConnectedDevice ToConnectedDevice(AtmosAreaPortRecord record)
        {
            return new AirAlarmConnectedDevice
            {
                Id = record.ObjectId.ToString(),
                Kind = record.Kind == AtmosAreaPortKind.Vent
                    ? AirAlarmConnectedDeviceKind.Vent
                    : AirAlarmConnectedDeviceKind.Scrubber,
                Name = record.Name,
                Powered = record.Powered,
                TargetKpa = record.TargetKpa,
                ChecksRoom = record.ChecksRoom,
                ChecksLine = record.ChecksLine,
                LineMinimumKpa = record.LineMinimumKpa,
                Overclocked = record.Overclocked,
                FanWearPercent = record.FanWearPercent,
                FanBroken = record.FanBroken,
                Siphons = record.Siphons,
                Wide = record.Wide,
                FlowRate = record.FlowRate,
                RoomKpa = record.RoomKpa,
                LineKpa = record.LineKpa,
                Filters = new System.Collections.Generic.Dictionary<string, bool>
                {
                    ["O2"] = record.FilterO2,
                    ["N2"] = record.FilterN2,
                    ["CO2"] = record.FilterCo2,
                    ["Toxins"] = record.FilterToxins,
                },
            };
        }
    }
}
