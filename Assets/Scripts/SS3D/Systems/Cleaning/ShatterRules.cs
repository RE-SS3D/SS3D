namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// When a glass vessel breaks (chemistry.md §3; owner, 2026-12-18): on any hard impact, which is stricter than /tg/'s drinking
    /// glasses that break only when thrown (<c>code/modules/reagents/reagent_containers/cups/drinks.dm</c> <c>smash</c>). Thrown, it
    /// breaks at the first thing it hits; loose, it breaks hitting something at <c>shatterSpeed</c> or faster. A drop from the
    /// hand (about 4.4 m/s from a metre) and a knock off a table (about 3.8 m/s) break it; shoved along the floor into something
    /// (about 3.1 m/s) it holds (owner, 2026-12-25), set down on a surface it arrives slower, and placed it never falls. A speed of 0 never breaks.
    /// </summary>
    public static class ShatterRules
    {
        /// <summary>Metres a second a glass vessel must hit something at to break: under a knock off a table, over a shove.</summary>
        public const float GlassSpeed = 3.5f;

        /// <summary>
        /// The chance a break leaves a glass shard as well as the splash: /tg/'s <c>broken_bottle.mimic_broken</c> drops a
        /// <c>/obj/item/shard</c> one time in three (owner, 2026-12-19).
        /// </summary>
        public const float ShardChance = 1f / 3f;

        public static bool Shatters(float shatterSpeed, float impactSpeed, bool thrown) =>
            shatterSpeed > 0f && (thrown || impactSpeed >= shatterSpeed);
    }
}
