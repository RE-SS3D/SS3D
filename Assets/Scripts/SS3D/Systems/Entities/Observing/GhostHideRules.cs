namespace SS3D.Systems.Entities.Observing
{
    /// <summary>Which ghosts a ghost's own player sees (<c>observer.md</c> §3, "Hide ghosts").</summary>
    public enum GhostsShown : byte
    {
        All = 0,
        OnlyMine = 1,
        None = 2,
    }

    /// <summary>
    /// The Hide ghosts steps and what each hides. /tg/ <c>observer.dm</c> "Toggle Ghost Vision" is the precedent, on or off;
    /// the step that keeps your own ghost is SS3D's (issue RE-SS3D/SS3D#1955).
    /// </summary>
    public static class GhostHideRules
    {
        public const GhostsShown Default = GhostsShown.All;

        /// <summary>The step after <paramref name="shown"/>, wrapping from None back to All.</summary>
        public static GhostsShown Next(GhostsShown shown) => shown switch
        {
            GhostsShown.All => GhostsShown.OnlyMine,
            GhostsShown.OnlyMine => GhostsShown.None,
            _ => GhostsShown.All,
        };

        /// <summary>Whether a ghost, the player's own or another's, is hidden from that player.</summary>
        public static bool IsHidden(GhostsShown shown, bool isMine) => shown switch
        {
            GhostsShown.OnlyMine => !isMine,
            GhostsShown.None => true,
            _ => false,
        };

        /// <summary>The words the slot's name ends with.</summary>
        public static string Label(GhostsShown shown) => shown switch
        {
            GhostsShown.OnlyMine => "Only yours shown",
            GhostsShown.None => "All hidden",
            _ => "All shown",
        };
    }
}
