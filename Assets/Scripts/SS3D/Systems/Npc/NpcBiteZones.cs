using SS3D.Systems.Health;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// Where a creature's bite lands: a weighted pick from its profile's <see cref="NpcProfile.BiteZones"/> (npcs.md §5).
    /// </summary>
    public static class NpcBiteZones
    {
        /// <summary>
        /// A carp's: chest 40 %, each arm and each leg 15 %, never the head. A carp hangs at chest height, so it goes for the
        /// body and limbs, not over them. A new array each call: a profile's default must not share it.
        /// </summary>
        public static NpcBiteZoneWeight[] CarpSpread() => new NpcBiteZoneWeight[]
        {
            new NpcBiteZoneWeight(BodyZone.Chest, 0.40f),
            new NpcBiteZoneWeight(BodyZone.LeftArm, 0.15f),
            new NpcBiteZoneWeight(BodyZone.RightArm, 0.15f),
            new NpcBiteZoneWeight(BodyZone.LeftLeg, 0.15f),
            new NpcBiteZoneWeight(BodyZone.RightLeg, 0.15f),
        };

        /// <summary>A hostile rat's on someone standing: either leg, evenly (npcs.md §8). New each call.</summary>
        public static NpcBiteZoneWeight[] Legs() => new NpcBiteZoneWeight[]
        {
            new NpcBiteZoneWeight(BodyZone.LeftLeg, 0.5f),
            new NpcBiteZoneWeight(BodyZone.RightLeg, 0.5f),
        };

        /// <summary>The zone <paramref name="roll"/> falls in, by weight. None, or no weight: the chest.</summary>
        /// <param name="roll">Uniform in [0, 1).</param>
        public static BodyZone Pick(NpcBiteZoneWeight[] zones, double roll)
        {
            float total = 0f;
            foreach (NpcBiteZoneWeight zone in zones)
            {
                total += zone.Weight;
            }

            if (total <= 0f)
            {
                return BodyZone.Chest;
            }

            double at = roll * total;
            BodyZone last = BodyZone.Chest;
            foreach (NpcBiteZoneWeight zone in zones)
            {
                if (zone.Weight <= 0f)
                {
                    continue;
                }

                last = zone.Zone;
                at -= zone.Weight;
                if (at < 0)
                {
                    return zone.Zone;
                }
            }

            return last;
        }
    }
}
