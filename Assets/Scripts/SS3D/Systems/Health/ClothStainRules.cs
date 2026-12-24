using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A wearer's own blood soaking into their clothes (health.md §5). As in /tg/ (<c>add_blood_DNA_to_items</c>) it gets on
    /// the outermost layer over the wound and stays there until washed. Only a wound that is bleeding soaks anything, so a
    /// bandaged one leaves washed or fresh clothes clean. Levels are 0..1 per <see cref="BodyZone"/>, kept by the garment
    /// (<see cref="ClothSoot.Stains"/>). Cosmetic.
    /// </summary>
    public static class ClothStainRules
    {
        /// <summary>Seconds in which a wound bleeding at a rate of 1 (a severe one) soaks a zone through.</summary>
        public const float SecondsToSoak = 60f;

        private const BodyZoneMask Arms = BodyZoneMask.LeftArm | BodyZoneMask.RightArm;
        private const BodyZoneMask Coat = BodyZoneMask.Chest | BodyZoneMask.Groin | Arms;
        private const BodyZoneMask Body = Coat | BodyZoneMask.LeftLeg | BodyZoneMask.RightLeg;

        /// <summary>The zones an outer suit covers: what it armors, or without armor the body, less the legs for a coat.</summary>
        public static BodyZoneMask SuitCover(BodyZoneMask armored, bool coversLegs) =>
            armored != BodyZoneMask.None ? armored : coversLegs ? Body : Coat;

        /// <summary>
        /// The zones whose blood gets on a garment worn as <paramref name="type"/>, under an outer suit that covers
        /// <paramref name="suit"/> (none without one). Shoes, belts, bags and earpieces take none, as in /tg/.
        /// </summary>
        public static BodyZoneMask Zones(ClothType type, BodyZoneMask suit) => type switch
        {
            ClothType.ExoSuit => suit,
            ClothType.Jumpsuit => Body & ~suit,
            ClothType.GloveLeft or ClothType.GloveRight => Arms & ~suit,
            ClothType.Head or ClothType.Mask or ClothType.Glasses => BodyZoneMask.Head,
            _ => BodyZoneMask.None,
        };

        /// <summary>
        /// Soaks the bleeding zones among <paramref name="zones"/> into <paramref name="levels"/>: at once as much as the
        /// wound shows, then more for as long as it bleeds. A dead body's wounds still stain, but no longer pour.
        /// </summary>
        public static void Soak(float[] levels, in HealthDebugDetail wounds, BodyZoneMask zones, bool isDead, float seconds)
        {
            for (int i = 0; i < HealthConstants.ZoneCount; i++)
            {
                ZoneDamageState zone = wounds.GetZone((BodyZone)i);
                if (zone.BleedingRate <= 0f || !zones.Contains((BodyZone)i))
                    continue;

                float poured = isDead ? 0f : zone.BleedingRate * seconds / SecondsToSoak;
                levels[i] = Mathf.Clamp01(Mathf.Max(levels[i], LimbDamageLook.Cut(zone)) + poured);
            }
        }
    }
}
