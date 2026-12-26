namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Server: what other systems hold of the running round (<see cref="RoundSubSystem.Holds"/>). Every round starts
    /// with nothing held.
    /// </summary>
    public sealed class RoundHolds
    {
        /// <summary>
        /// The round's clock stands still, so the round neither ages nor runs out (an admin's map editor pause holds
        /// it, owner 2026-12-02; set every server frame by the editor's systems view hub).
        /// </summary>
        public bool ClockHeld { get; set; }

        /// <summary>The evacuation shuttle is called, so the round's time limit waits (<c>round-end.md</c> §2).</summary>
        public bool TimeLimitHeld { get; set; }

        /// <summary>The evacuation shuttle has left, so nobody joins or respawns any more (<c>round-end.md</c> §3).</summary>
        public bool ArrivalsClosed { get; set; }

        public void Release()
        {
            ClockHeld = false;
            TimeLimitHeld = false;
            ArrivalsClosed = false;
        }
    }
}
