using System;

namespace SS3D.Systems.Substances
{
    /// <summary>What a reagent in the blood can move (health.md §2): the systemic pools, and the damage the health controller keeps itself.</summary>
    public enum BodyPool : byte
    {
        Toxin = 0,
        OxyDebt = 1,
        Blood = 2,

        /// <summary>Wounds, shared over the hurt zones in points of brute.</summary>
        Brute = 3,

        /// <summary>Burns, shared over the hurt zones in points of burn.</summary>
        Burn = 4,

        /// <summary>Harm to the brain, in % of its function.</summary>
        Brain = 5,

        /// <summary>The radiation load, 0–1.</summary>
        Irradiation = 6,
    }

    /// <summary>
    /// What a reagent in the bloodstream does while it is there (chemistry.md §8): it moves one pool by
    /// <see cref="PerMlSecond"/> for every mL in the blood, every second. Negative heals.
    /// </summary>
    [Serializable]
    public struct ReagentBodyEffect
    {
        public BodyPool Pool;
        public float PerMlSecond;

        /// <summary>While any of it is in the blood, the liver doesn't bring toxin down (plasma).</summary>
        public bool StopsToxinRecovery;

        /// <summary>Toxin left behind for each unit of the pool it actually takes away (convermol).</summary>
        public float ToxinPerRemoved;

        public ReagentBodyEffect(BodyPool pool, float perMlSecond, bool stopsToxinRecovery = false)
        {
            Pool = pool;
            PerMlSecond = perMlSecond;
            StopsToxinRecovery = stopsToxinRecovery;
            ToxinPerRemoved = 0f;
        }
    }
}
