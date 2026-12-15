using System;

namespace SS3D.Systems.Substances
{
    /// <summary>One of a body's systemic pools a reagent in the blood can move (health.md §2).</summary>
    public enum BodyPool : byte
    {
        Toxin = 0,
        OxyDebt = 1,
        Blood = 2,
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

        public ReagentBodyEffect(BodyPool pool, float perMlSecond)
        {
            Pool = pool;
            PerMlSecond = perMlSecond;
        }
    }
}
