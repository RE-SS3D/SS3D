using SS3D.Systems.Health;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Where a creature's bite lands (npcs.md §5, §8). A carp hangs at chest height, so it goes for the body and limbs:
    /// chest 40 %, each arm and each leg 15 %, never the head. A hostile rat on the floor bites a standing person's legs, and
    /// someone lying Downed with the carp's spread.
    /// </summary>
    public static class NpcBiteZones
    {
        /// <summary>Where a bite of <paramref name="set"/> lands on someone standing, or lying Downed.</summary>
        /// <param name="roll">Uniform in [0, 1).</param>
        public static BodyZone Pick(NpcBiteZoneSet set, double roll, bool downed) => set switch
        {
            NpcBiteZoneSet.Legs => downed ? Pick(roll) : PickLegs(roll),
            _ => Pick(roll),
        };

        /// <summary>The carp's spread, and a hostile rat's on someone Downed: chest 40 %, arms 30 %, legs 30 %.</summary>
        public static BodyZone Pick(double roll) => roll switch
        {
            < 0.40 => BodyZone.Chest,
            < 0.55 => BodyZone.LeftArm,
            < 0.70 => BodyZone.RightArm,
            < 0.85 => BodyZone.LeftLeg,
            _ => BodyZone.RightLeg,
        };

        /// <summary>Either leg, evenly.</summary>
        public static BodyZone PickLegs(double roll) => roll < 0.5 ? BodyZone.LeftLeg : BodyZone.RightLeg;
    }
}
