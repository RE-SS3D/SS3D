using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>One hit on an <see cref="ICreatureHealth"/>, taken from the weapon's profile.</summary>
    public readonly struct CreatureHit
    {
        public readonly float Brute;
        public readonly float Burn;
        public readonly float StaminaDamage;

        /// <summary>A hit that would knock a person down stuns a creature for as long (npcs.md §2).</summary>
        public readonly float KnockdownSeconds;

        /// <summary>Where the hit came from, so the creature can go and look (npcs.md §3).</summary>
        public readonly Vector3 From;

        public CreatureHit(float brute, float burn, float staminaDamage, float knockdownSeconds, Vector3 from)
        {
            Brute = brute;
            Burn = burn;
            StaminaDamage = staminaDamage;
            KnockdownSeconds = knockdownSeconds;
            From = from;
        }
    }
}
