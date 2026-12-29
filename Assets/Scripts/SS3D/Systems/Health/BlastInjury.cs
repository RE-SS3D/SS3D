using System;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What a blast does to a person, from the force on their tile (explosives-destruction.md §5): the force lands on all
    /// seven zones at once, a share on each; bomb armor keeps part of it off the zones it covers; and enough of it getting
    /// through bursts the body.
    /// </summary>
    public static class BlastInjury
    {
        /// <summary>
        /// Force past bomb armor that bursts a body: a C4 (180, less 45 a tile) does it on its own tile and the four beside
        /// it, but not at two tiles (90) or diagonally (116). Provisional.
        /// </summary>
        public const float GibForce = 130f;

        // By zone, in BodyZone's order: head, chest, arms, legs, groin. They add up to 1, so a blast does in all what its force says.
        private static readonly float[] Shares = { 0.1f, 0.3f, 0.1f, 0.1f, 0.125f, 0.125f, 0.15f };

        /// <summary>The share of the force that lands on this zone.</summary>
        public static float Share(BodyZone zone) => Shares[(int)zone];

        /// <summary>The share of the force one piece lets through; a broken one lets it all through.</summary>
        public static float Passed(float bombArmor, float integrity) =>
            integrity > 0f ? 1f - Math.Clamp(bombArmor, 0f, 1f) : 1f;

        /// <summary>The force that reaches a body past its bomb armor, all zones together.</summary>
        /// <param name="passed">The share each zone's armor lets through, in <see cref="BodyZone"/>'s order.</param>
        public static float ForceThrough(float force, ReadOnlySpan<float> passed)
        {
            float through = 0f;
            for (int i = 0; i < Shares.Length; i++)
            {
                through += force * Shares[i] * passed[i];
            }

            return through;
        }

        public static bool Bursts(float forceThrough) => forceThrough >= GibForce;
    }
}
