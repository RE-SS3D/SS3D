namespace SS3D.Systems.Examine
{
    /// <summary>Examine lines for gas canisters and large gas tanks (gas-canisters.plan.md).</summary>
    public static class ExamineCanisterKeys
    {
        public const string Gauge = "examine.canister.gauge";
        public const string GaugeFallback = "The gauge reads <k=amount>{0} kPa</k>.";

        public const string ValveOpen = "examine.canister.valve_open";
        public const string ValveOpenFallback = "Its valve is <k=warn>open</k>, releasing at <k=amount>{0} kPa</k>.";

        public const string Straining = "examine.canister.straining";
        public const string StrainingFallback = "The casing is <k=danger>groaning</k> under the pressure.";

        public const string NearLimit = "examine.canister.near_limit";
        public const string NearLimitFallback = "The casing <k=warn>creaks</k> now and then. It's close to its pressure limit.";

        public const string Leaking = "examine.canister.leaking";
        public const string LeakingFallback = "Gas <k=danger>hisses</k> out of its punctured casing.";

        public const string Dented = "examine.canister.dented";
        public const string DentedFallback = "Its casing is <k=warn>dented</k>.";

        public const string Burst = "examine.canister.burst";
        public const string BurstFallback = "It has <k=danger>burst open</k>. It's empty.";

        public const string Fastened = "examine.canister.fastened";
        public const string FastenedFallback = "It is fastened to a connector port. A wrench lets it go.";

        public static readonly (string Key, string Value)[] All =
        {
            (Gauge, GaugeFallback),
            (ValveOpen, ValveOpenFallback),
            (Straining, StrainingFallback),
            (NearLimit, NearLimitFallback),
            (Leaking, LeakingFallback),
            (Dented, DentedFallback),
            (Burst, BurstFallback),
            (Fastened, FastenedFallback),
        };
    }
}
