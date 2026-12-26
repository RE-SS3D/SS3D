namespace SS3D.Systems.Evacuation
{
    /// <summary>What the station is told, and why a call or recall is refused. Pure C#.</summary>
    public static class EvacText
    {
        public const string Recalled = "The evacuation shuttle has been recalled.";
        public const string Departed = "The evacuation shuttle has left the station.";

        public static string Called(float seconds) => $"The evacuation shuttle has been called. It arrives in {Duration(seconds)}.";

        public static string CalledAutomatically(float seconds) =>
            $"Too few of the crew are left. The evacuation shuttle arrives in {Duration(seconds)} and can't be recalled.";

        public static string Docked(string dock, float seconds) => string.IsNullOrEmpty(dock)
            ? $"The evacuation shuttle has docked. It leaves in {Duration(seconds)}."
            : $"The evacuation shuttle has docked at {dock}. It leaves in {Duration(seconds)}.";

        public static string Refusal(EvacRefusal refusal) => refusal switch
        {
            EvacRefusal.NoRound => "No round is running",
            EvacRefusal.NoDock => "This station has no evacuation dock",
            EvacRefusal.TooEarly => $"The shift has only just started: no call in the first {Duration(EvacTimes.EarliestCall)}",
            EvacRefusal.AlreadyCalled => "The shuttle has already been called",
            EvacRefusal.StillReturning => "The recalled shuttle isn't back at CentCom yet",
            EvacRefusal.NothingToRecall => "No shuttle is on its way",
            EvacRefusal.RecallLocked => "An automatic call can't be recalled",
            _ => string.Empty,
        };

        /// <summary>A countdown, as m:ss.</summary>
        public static string Clock(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

        /// <summary>Whole minutes, or seconds below or between them.</summary>
        private static string Duration(float seconds)
        {
            int whole = (int)System.Math.Ceiling(seconds);
            if (whole % 60 != 0)
                return $"{whole} seconds";
            return whole == 60 ? "1 minute" : $"{whole / 60} minutes";
        }
    }
}
