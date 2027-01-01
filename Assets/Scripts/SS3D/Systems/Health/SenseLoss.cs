using System;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// One sense lost for a while (health.md, "Senses"): how badly, and until when. It is sent once and never while it runs
    /// down, since every peer reads the level off the network clock (<see cref="Senses"/>). Default is a sense that works.
    /// </summary>
    [Serializable]
    public struct SenseLoss
    {
        /// <summary>The network tick it is over at.</summary>
        public uint UntilTick;

        /// <summary>0 to 1: how much of the sense is gone until it starts to come back.</summary>
        public float Strength;

        public SenseLoss(uint untilTick, float strength)
        {
            UntilTick = untilTick;
            Strength = strength;
        }

        public bool IsOver(uint now) => Strength <= 0f || now >= UntilTick;
    }
}
