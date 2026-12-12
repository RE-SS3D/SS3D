using SS3D.Systems.Health;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Where a carp's bite lands (npcs.md §5): chest 40 %, each arm and each leg 15 %, never the head. A carp hangs at chest
    /// height, so it goes for the body and limbs, not over them.
    /// </summary>
    public static class NpcBiteZones
    {
        /// <summary>Where a bite of <paramref name="set"/> lands.</summary>
        public static BodyZone Pick(NpcBiteZoneSet set, double roll) => set switch
        {
            _ => Pick(roll),
        };

        /// <param name="roll">Uniform in [0, 1).</param>
        public static BodyZone Pick(double roll) => roll switch
        {
            < 0.40 => BodyZone.Chest,
            < 0.55 => BodyZone.LeftArm,
            < 0.70 => BodyZone.RightArm,
            < 0.85 => BodyZone.LeftLeg,
            _ => BodyZone.RightLeg,
        };
    }
}
