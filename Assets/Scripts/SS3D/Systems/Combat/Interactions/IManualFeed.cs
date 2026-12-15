namespace SS3D.Systems.Combat.Interactions
{
    /// <summary>
    /// A gun loaded by hand rather than by a timed magazine reload: the debug double-barrel's <see cref="BreakActionShotgun"/>.
    /// <see cref="RangedWeaponItemExtension"/> reads the rounds it can fire from it, never starts a reload for it, and asks it to
    /// fire each round once the gun's own cooldown allows the shot.
    /// </summary>
    public interface IManualFeed
    {
        /// <summary>Rounds the trigger can fire now, as this peer sees the gun (the feed syncs its state to every peer).</summary>
        int ReadyRounds { get; }

        /// <summary>Server: fires one round from the action. False is a dry click: nothing fired.</summary>
        bool ServerTryFireRound();
    }
}
