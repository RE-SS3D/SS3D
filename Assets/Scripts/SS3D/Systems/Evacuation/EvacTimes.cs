namespace SS3D.Systems.Evacuation
{
    /// <summary>How long each part of an evacuation takes, in seconds (<c>round-end.md</c> §3; owner, 2026-12-24).</summary>
    public static class EvacTimes
    {
        /// <summary>From a call until the shuttle docks.</summary>
        public const float Arrival = 300f;

        /// <summary>Docked, while the crew boards.</summary>
        public const float Boarding = 180f;

        /// <summary>From leaving the dock until CentCom.</summary>
        public const float Transit = 60f;

        /// <summary>The least a recalled shuttle takes to fly back: from right in front of the dock it still has to back off and jump.</summary>
        public const float ShortestReturn = 25f;

        /// <summary>A round younger than this takes no call, except the automatic one.</summary>
        public const float EarliestCall = 600f;

        /// <summary>An automatic call's share of <see cref="Arrival"/>.</summary>
        public const float AutomaticShare = 0.4f;

        /// <summary>The share of <see cref="Arrival"/> a call for want of a console takes: /tg/'s <c>ALERT_COEFF_AUTOEVAC_NORMAL</c>.</summary>
        public const float NoConsoleShare = 2.5f;

        /// <summary>What an admin's skip leaves of a countdown: the shuttle still has to be drawn into its dock.</summary>
        public const float Skipped = 8f;
    }
}
