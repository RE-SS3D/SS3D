namespace SS3D.Systems.ScreenEffects
{
    /// <summary>
    /// Sustained screen-space feedback states, each driven by an intensity in the 0..1 range.
    /// See the "Screen-Space Effect" sections of the main HUD design doc (§5) for the reference behaviour.
    /// Momentary events (e.g. a melee hit flash) are not part of this enum - see <see cref="ScreenEffectsSubSystem.TriggerHitFlash"/>.
    /// </summary>
    public enum ScreenEffectType
    {
        HotRoom,
        OnFire,
        ColdRoom,
        Freezing,
        LowOxygen,
        DyingCritical,
        BloodLossTunnelVision,
        Concussion,
        Unconscious,
        /// <summary>Shock (health.md §7): a grey vignette and drained colour that deepen in stages.</summary>
        Shock,
        /// <summary>Pending pain will carry shock past Downed: a slow dark pulse, the "you're about to go down" warning.</summary>
        ShockBuildUp,
        /// <summary>
        /// Heat far past <see cref="HotRoom"/>'s range (a room after a plasma burn): glare, a flickering white-orange
        /// vignette, colour fringing, embers and a heat haze over the whole view, growing with the temperature.
        /// </summary>
        Scorching,
        /// <summary>Shut inside a disposal unit (/tg/ <c>get_remote_view_fullscreens</c>): sight narrows to a tunnel.</summary>
        Enclosed,
        /// <summary>Drunk (chemistry.md §8a): the view rolls slowly from side to side.</summary>
        Drunk,
        /// <summary>
        /// Standing in a running gravity generator's heavy field (gravity.md §4): the view bulges and throbs with a fast
        /// heartbeat, squeezes one way then the other, and greys and narrows at the edges, as a body under 6 g greys out.
        /// </summary>
        HeavyGravity,
        /// <summary>Tripping (chemistry.md §8b): colours turn slowly around the wheel and back, and the view breathes.</summary>
        Trip,
    }
}
