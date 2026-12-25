namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// The stage every peer knows, and the server tick from which it sets a body's pace. An owner walks about a quarter second
    /// ahead of the server, so a stage that slowed the server's step at once would pull the owner back; both step by the stage
    /// at the tick the owner had seen instead, as they do for doors and wind (body-network.md Pitfalls). Pure.
    /// </summary>
    public struct HungerPace
    {
        /// <summary>
        /// How far ahead a change is announced (seconds): longer than the synced value takes to be sent, so an owner has it
        /// before it sees the tick it starts at.
        /// </summary>
        public const double NoticeSeconds = 0.2;

        /// <summary>The oldest seen tick the server believes (ticks back), so a client can't put off its slowdown by claiming to lag.</summary>
        public const uint MaxTicksBack = 16;

        public HungerStage Stage;
        public HungerStage Previous;

        /// <summary>The first server tick a body walks by <see cref="Stage"/>.</summary>
        public uint FromTick;

        /// <summary>The pace after a change to <paramref name="stage"/> that starts at <paramref name="fromTick"/>.</summary>
        public readonly HungerPace ChangedTo(HungerStage stage, uint fromTick) => new() { Stage = stage, Previous = Stage, FromTick = fromTick };

        /// <summary>The stage a step walks by, for an owner that had seen up to <paramref name="seenTick"/>.</summary>
        public readonly HungerStage StageAt(uint seenTick) => seenTick >= FromTick ? Stage : Previous;

        /// <summary>Server: <paramref name="claimed"/> held to at most <see cref="MaxTicksBack"/> behind <paramref name="tick"/>.</summary>
        public static uint BoundSeenTick(uint claimed, uint tick) =>
            tick > MaxTicksBack && claimed < tick - MaxTicksBack ? tick - MaxTicksBack : claimed;
    }
}
