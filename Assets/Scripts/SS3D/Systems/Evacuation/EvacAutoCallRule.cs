using System;

namespace SS3D.Systems.Evacuation
{
    /// <summary>When so few of the crew are left that the shuttle is called on its own (<c>round-end.md</c> §3).</summary>
    public static class EvacAutoCallRule
    {
        /// <summary>With fewer crew than this, one death is already a large share: the round timer ends those rounds.</summary>
        public const int LeastCrew = 5;

        /// <summary>True when at most <paramref name="percent"/> of the <paramref name="spawned"/> crew is alive; never at 0, which is off.</summary>
        public static bool IsDue(int spawned, int living, int percent) =>
            percent > 0 && spawned >= LeastCrew && Math.Max(0, living) * 100 <= percent * spawned;
    }
}
