using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Stop, drop and roll (combat.md §3, /tg/ <c>stop_drop_roll.dm</c>): the numbers and who may. Pure, so EditMode tests can
    /// check it.
    /// </summary>
    public static class FireRollRules
    {
        /// <summary>One roll, /tg/'s <c>tick_interval</c>.</summary>
        public const float RollSeconds = 0.8f;

        /// <summary>
        /// A rolling body's fire burns out this many times as fast: a fresh coat of fuel (<see cref="NapalmPatchSet.BurnSeconds"/>)
        /// takes three rolls. /tg/ takes one of a body's fire stacks a roll, and someone set alight has about as many.
        /// </summary>
        public const float BurnsOutTimes = 2.5f;

        /// <summary>
        /// After this many rolls a body still burning stops, and the player may ask again: in a pool of burning fuel no amount
        /// of rolling helps, and they should get to crawl out of it.
        /// </summary>
        public const int MostRolls = 5;

        /// <summary>Knockdown kept in hand while rolling (/tg/ <c>tick_interval * 1.2</c>).</summary>
        public const float StayDownSeconds = RollSeconds * 1.2f;

        /// <summary>Which roll a body is on, <paramref name="seconds"/> after it began: 0 for the first.</summary>
        public static int RollAt(float seconds) => Mathf.Max(0, Mathf.FloorToInt(seconds / RollSeconds));

        /// <summary>To one side and back again, so that the body stays about where it dropped.</summary>
        public static float Side(int roll) => roll % 2 == 0 ? 1f : -1f;

        /// <summary>Awake, alight, on a floor and free to throw itself down: not in someone's hold, nor inside something.</summary>
        public static bool MayRoll(bool burning, bool awake, bool held, bool stowed, bool floating) =>
            burning && awake && !held && !stowed && !floating;
    }
}
