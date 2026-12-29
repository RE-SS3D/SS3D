using SS3D.Systems.Entities;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: what enough damage does to a dead body (health.md §4): blunt damage bursts it, heat burns it to ash. What it
    /// took while alive counts, but nothing here touches the living.
    /// </summary>
    public sealed class CorpseRuin
    {
        /// <summary>Blunt damage over all zones at which a dead body bursts: SS14's (<c>Mobs/base.yml</c>, BaseMobDestructible).</summary>
        public const float GibBlunt = 400f;

        /// <summary>Heat damage over all zones at which a dead body is ash: SS14's, as <see cref="GibBlunt"/>.</summary>
        public const float AshHeat = 1500f;

        /// <summary>The burn that was heat: a zone's own figure has the cold's in it too.</summary>
        public float Heat { get; private set; }

        /// <summary>Counts heat just added to <paramref name="zones"/>; treated burns come off it, as heat can't exceed the burn there is.</summary>
        public void AddHeat(float burn, ZoneDamageState[] zones) => Heat = Mathf.Min(Heat + Mathf.Max(0f, burn), Burn(zones));

        /// <summary>Bursts a dead body that has taken enough blunt damage. Call it once a hit has landed.</summary>
        public static void TryBurst(HumanHealthController body, bool dead, ZoneDamageState[] zones)
        {
            if (dead && Blunt(zones) >= GibBlunt)
            {
                HumanGibbing.TryServerGib(body, out _);
            }
        }

        /// <summary>
        /// Turns a dead body that has taken enough heat to ash; what it carried falls loose, as in SS14. The body is gone at
        /// once, so this runs from the health tick and never inside a hit.
        /// </summary>
        public bool TryBurnToAsh(HumanHealthController body, ZoneDamageState[] zones) =>
            Mathf.Min(Heat, Burn(zones)) >= AshHeat && !EntityInvincibility.IsInvincible(body)
            && HumanDusting.TryServerDust(body, out _, MatterAccount.Fire, keepCarried: true);

        public static float Blunt(ZoneDamageState[] zones)
        {
            float blunt = 0f;
            foreach (ZoneDamageState zone in zones)
            {
                blunt += zone.Brute * zone.BluntShare;
            }

            return blunt;
        }

        private static float Burn(ZoneDamageState[] zones)
        {
            float burn = 0f;
            foreach (ZoneDamageState zone in zones)
            {
                burn += zone.Burn;
            }

            return burn;
        }
    }
}
