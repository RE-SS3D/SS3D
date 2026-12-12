namespace SS3D.Systems.Examine
{
    /// <summary>Examine lines for the supermatter crystal (supermatter-engine.plan.md, electricity.md §8).</summary>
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
        public const string CoilReadoutFallback = "Its display reads: generation at {0}%, {1} stored, putting out {2}.";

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

        public static readonly (string Key, string Value)[] All =
        {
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
