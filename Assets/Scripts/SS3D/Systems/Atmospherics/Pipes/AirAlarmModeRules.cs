using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>What a mode tells every vent: off, or on and checking the room up to a target.</summary>
    public readonly struct VentOrder
    {
        public readonly bool On;
        public readonly int TargetKpa;

        private VentOrder(int targetKpa)
        {
            On = true;
            TargetKpa = targetKpa;
        }

        /// <summary>Fill the room to <paramref name="atmospheres"/>.</summary>
        public static VentOrder FillTo(float atmospheres) =>
            new(Mathf.RoundToInt(atmospheres * AirAlarmModeRules.AtmosphereKpa));
    }

    /// <summary>What a mode tells every scrubber. The default is off.</summary>
    public readonly struct ScrubberOrder
    {
        public readonly bool On;
        public readonly bool Siphons;
        public readonly bool Wide;

        /// <summary>Takes toxic gases as well as CO₂. A siphon takes everything and leaves the filters as they were.</summary>
        public readonly bool TakesToxins;

        public readonly int FlowRate;

        private ScrubberOrder(bool siphons, bool takesToxins, bool fast)
        {
            On = true;
            Siphons = siphons;
            TakesToxins = takesToxins;
            Wide = fast;
            FlowRate = fast ? AtmosPortConstants.ScrubberMaxFlowRate : AtmosPortConstants.ScrubberNormalFlowRate;
        }

        public static ScrubberOrder Scrub(bool toxins, bool fast) => new(siphons: false, toxins, fast);

        public static ScrubberOrder Siphon(bool fast) => new(siphons: true, takesToxins: false, fast);
    }

    /// <summary>
    /// What each <see cref="AirAlarmPresetMode"/> does, as /tg/'s <c>air_alarm_modes.dm</c>. Our scrubbers have a speed and
    /// /tg/'s don't, so the modes /tg/ runs wide ("quickly") also run at full speed. The server orders its devices by this
    /// and the panel predicts by it.
    /// </summary>
    public static class AirAlarmModeRules
    {
        public const float AtmosphereKpa = 101.325f;

        /// <summary>A cycling room counts as empty below this share of an atmosphere.</summary>
        private const float CycleEmptyAtmospheres = 0.05f;

        public static VentOrder VentsIn(AirAlarmPresetMode mode) => mode switch
        {
            AirAlarmPresetMode.Filtering or AirAlarmPresetMode.Contaminated => VentOrder.FillTo(1f),
            AirAlarmPresetMode.Draught => VentOrder.FillTo(2f),
            AirAlarmPresetMode.Refill => VentOrder.FillTo(3f),
            _ => default,
        };

        public static ScrubberOrder ScrubbersIn(AirAlarmPresetMode mode) => mode switch
        {
            AirAlarmPresetMode.Filtering or AirAlarmPresetMode.Refill => ScrubberOrder.Scrub(toxins: false, fast: false),
            AirAlarmPresetMode.Contaminated => ScrubberOrder.Scrub(toxins: true, fast: true),
            AirAlarmPresetMode.Draught or AirAlarmPresetMode.Siphon => ScrubberOrder.Siphon(fast: false),
            AirAlarmPresetMode.Cycle or AirAlarmPresetMode.Panic => ScrubberOrder.Siphon(fast: true),
            _ => default,
        };

        /// <summary>A cycling room has been emptied, so its alarm goes back to filtering and the vents refill it.</summary>
        public static bool CycleHasEmptied(AirAlarmPresetMode mode, float roomKpa) =>
            mode == AirAlarmPresetMode.Cycle && roomKpa < CycleEmptyAtmospheres * AtmosphereKpa;
    }
}
