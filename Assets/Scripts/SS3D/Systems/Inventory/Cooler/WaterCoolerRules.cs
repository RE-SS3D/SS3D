using UnityEngine;

namespace SS3D.Systems.Inventory.Cooler
{
    /// <summary>
    /// When a water cooler offers each of its verbs, as pure rules: the interactions read the world and pass the facts in, so
    /// every state (no jug, a dry jug, a full hand) is an EditMode test.
    /// </summary>
    public static class WaterCoolerRules
    {
        /// <summary>A jug goes on the cooler: its socket is free, the held item is a jug and the hand can act.</summary>
        public static bool CanPlace(bool socketFree, bool heldIsJug, bool actorCanAct) => socketFree && heldIsJug && actorCanAct;

        /// <summary>The jug comes off into an empty hand that can act.</summary>
        public static bool CanTake(bool hasJug, bool handEmpty, bool actorCanAct) => hasJug && handEmpty && actorCanAct;

        /// <summary>
        /// The tap gives water: there is a jug, it is open and drainable (not locked) and something in it pours. A jug that
        /// has run dry, or whose water is frozen, serves nothing.
        /// </summary>
        public static bool CanServe(bool hasJug, bool canGiveOut, bool hasLoose) => hasJug && canGiveOut && hasLoose;

        /// <summary>mL one swallow at the spout takes: the cooler's gulp, no more than the jug has that pours.</summary>
        public static float Gulp(float gulpMl, float looseMl) => Mathf.Max(0f, Mathf.Min(gulpMl, looseMl));
    }
}
