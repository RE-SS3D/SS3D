using SS3D.Systems.Area;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Applies air alarm preset modes to vents and scrubbers in an area, by <see cref="AirAlarmModeRules"/>.
    /// </summary>
    public static class AirAlarmPresetDispatcher
    {
        public static void ApplyPreset(AreaId areaId, AirAlarmPresetMode mode)
        {
            if (areaId.IsNone)
            {
                return;
            }

            VentOrder vents = AirAlarmModeRules.VentsIn(mode);
            ScrubberOrder scrubbers = AirAlarmModeRules.ScrubbersIn(mode);
            AtmosAreaDeviceQuery.ForEachAreaPort(areaId, (port, _) =>
            {
                if (port is VentController vent)
                {
                    vent.ServerSetEnabled(vents.On);
                    if (vents.On)
                        vent.ServerApplyOrder(vents);
                }
                else if (port is ScrubberController scrubber)
                {
                    scrubber.ServerSetEnabled(scrubbers.On);
                    if (scrubbers.On)
                        scrubber.ServerApplyOrder(scrubbers);
                }
            });
        }
    }
}
