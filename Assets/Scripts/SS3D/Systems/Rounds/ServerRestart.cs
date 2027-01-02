namespace SS3D.Systems.Rounds
{
    /// <summary>The restart of the server process an admin asked for (<c>admin-tools.md</c> §6).</summary>
    public enum ServerRestart : byte
    {
        None = 0,
        AfterRound = 1,
        Now = 2,
    }

    /// <summary>Which restart requests apply when. Plain rules, no scene needed.</summary>
    public static class ServerRestartRules
    {
        /// <summary>How long players are warned before <see cref="ServerRestart.Now"/> takes the server down.</summary>
        public const int WarningSeconds = 15;

        /// <summary>
        /// What <paramref name="action"/> turns <paramref name="current"/> into; false when it doesn't apply. "After this round"
        /// needs a round, from its loading to its summary. "Now" works in any state, so a round that is stuck can't block it.
        /// </summary>
        public static bool TryApply(RoundAdminAction action, ServerRestart current, RoundState state, out ServerRestart next)
        {
            next = action switch
            {
                RoundAdminAction.RestartServerAfterRound when current == ServerRestart.None && IsRoundOn(state) => ServerRestart.AfterRound,
                RoundAdminAction.RestartServerNow => ServerRestart.Now,
                RoundAdminAction.CancelServerRestart => ServerRestart.None,
                _ => current,
            };
            return next != current;
        }

        /// <summary>The round-end summary says the server restarts: by its round limit, or while an admin's restart is planned.</summary>
        public static bool ShowsOnSummary(RoundOutcome outcome, ServerRestart planned) => outcome.ServerRestarts || planned != ServerRestart.None;

        public static bool IsRoundOn(RoundState state) => state is not (RoundState.Stopped or RoundState.Ended);
    }
}
