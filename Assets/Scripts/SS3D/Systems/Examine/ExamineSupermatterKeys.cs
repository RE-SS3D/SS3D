namespace SS3D.Systems.Examine
{
    /// <summary>Examine lines for the supermatter engine and its geiger counter (supermatter-engine.plan.md, electricity.md §8).</summary>
    public static class ExamineSupermatterKeys
    {
        public const string Inactive = "examine.supermatter.inactive";
        public const string InactiveFallback = "It sits dark and still.";

        public const string Calm = "examine.supermatter.calm";
        public const string CalmFallback = "It glows a steady gold and hums softly.";

        public const string Bright = "examine.supermatter.bright";
        public const string BrightFallback = "It <k=warn>blazes</k>, and the hum fills the room.";

        public const string Hot = "examine.supermatter.hot";
        public const string HotFallback = "Heat shimmers around it.";

        public const string Cracked = "examine.supermatter.cracked";
        public const string CrackedFallback = "Hairline <k=warn>cracks</k> run through it.";

        public const string Fracturing = "examine.supermatter.fracturing";
        public const string FracturingFallback = "Deep <k=danger>fractures</k> split it, shedding sparks.";

        public const string Delaminating = "examine.supermatter.delaminating";
        public const string DelaminatingFallback = "It is <k=danger>tearing itself apart</k>.";

        public const string Headache = "examine.supermatter.headache";
        public const string HeadacheFallback = "You get headaches just from looking at it.";

        public const string CoilReadout = "examine.supermatter.coil_readout";
        public const string CoilReadoutFallback = "Its display reads: generation at <k=amount>{0}%</k>, <k=amount>{1}</k> stored, putting out <k=amount>{2}</k>.";

        public const string CoilLoose = "examine.supermatter.coil_loose";
        public const string CoilLooseFallback = "It isn't bolted down, so it catches nothing.";

        public const string EmitterOff = "examine.supermatter.emitter_off";
        public const string EmitterOffFallback = "It is switched off.";

        public const string EmitterOn = "examine.supermatter.emitter_on";
        public const string EmitterOnFallback = "It is <k=warn>firing</k>, one beam every 2 to 10 seconds.";

        public const string EmitterUnpowered = "examine.supermatter.emitter_unpowered";
        public const string EmitterUnpoweredFallback = "It is switched on, but its power light is out.";

        public const string EmitterLocked = "examine.supermatter.emitter_locked";
        public const string EmitterLockedFallback = "Its controls are locked.";

        // Geiger counter (/tg/ geiger_counter.dm examine).
        public const string GeigerClear = "examine.supermatter.geiger_clear";
        public const string GeigerClearFallback = "Ambient radiation level count reports that all is well.";

        public const string GeigerLow = "examine.supermatter.geiger_low";
        public const string GeigerLowFallback = "Ambient radiation levels slightly above average.";

        public const string GeigerMedium = "examine.supermatter.geiger_medium";
        public const string GeigerMediumFallback = "Ambient radiation levels <k=warn>above average</k>.";

        public const string GeigerHigh = "examine.supermatter.geiger_high";
        public const string GeigerHighFallback = "Ambient radiation levels <k=danger>highly above average</k>.";

        public const string GeigerExtreme = "examine.supermatter.geiger_extreme";
        public const string GeigerExtremeFallback = "Ambient radiation levels <k=danger>reaching critical level!</k>";

        public static readonly (string Key, string Value)[] All =
        {
            (GeigerClear, GeigerClearFallback),
            (GeigerLow, GeigerLowFallback),
            (GeigerMedium, GeigerMediumFallback),
            (GeigerHigh, GeigerHighFallback),
            (GeigerExtreme, GeigerExtremeFallback),
            (CoilReadout, CoilReadoutFallback),
            (CoilLoose, CoilLooseFallback),
            (EmitterOff, EmitterOffFallback),
            (EmitterOn, EmitterOnFallback),
            (EmitterUnpowered, EmitterUnpoweredFallback),
            (EmitterLocked, EmitterLockedFallback),
            (Inactive, InactiveFallback),
            (Calm, CalmFallback),
            (Bright, BrightFallback),
            (Hot, HotFallback),
            (Cracked, CrackedFallback),
            (Fracturing, FracturingFallback),
            (Delaminating, DelaminatingFallback),
            (Headache, HeadacheFallback),
        };
    }
}
