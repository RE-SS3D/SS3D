using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Health;

namespace SS3D.Systems.Combat
{
    /// <summary>Server: what the armor a body wears does to a hit on one of its zones (Documents/design/armor.md §2).</summary>
    public static class WornArmor
    {
        /// <summary>
        /// Runs a hit through every worn piece covering the zone, outermost first: each one's absorption reduces what the
        /// next piece sees. The hit also wears the seal of the outermost sealed piece covering the zone (armor.md §3).
        /// </summary>
        /// <param name="share">
        /// The share of one hit this zone takes: a blast's lands on all of them, so each piece's flat absorption counts for that
        /// share here and not in full on every zone.
        /// </param>
        /// <param name="sealBrute">The brute the seal feels, where that isn't this zone's own: a blast is felt once, whole.</param>
        public static (float Brute, float Burn) ServerAbsorb(WornGear worn, BodyZone zone, float brute, float burn,
            BruteType bruteType, float share = 1f, float? sealBrute = null)
        {
            SealedGearItemExtension outermostSeal = null;
            foreach (ArmorItemExtension armor in Covering(worn, zone))
            {
                if (outermostSeal == null && armor.TryGetComponent(out outermostSeal))
                {
                    outermostSeal.ServerTakeHit(sealBrute ?? brute, burn, bruteType);
                }

                (brute, burn) = armor.ServerAbsorb(brute, burn, share);
            }

            return (brute, burn);
        }

        /// <summary>Whether an intact worn piece with <see cref="ArmorProfile.BlocksStun"/> covers this zone.</summary>
        public static bool BlocksStun(WornGear worn, BodyZone zone) =>
            Covering(worn, zone).Any(armor => armor.Profile.BlocksStun && armor.Integrity > 0f);

        /// <summary>The share of a blast's force that reaches this zone past the bomb armor of the intact pieces covering it.</summary>
        public static float BlastPassed(WornGear worn, BodyZone zone)
        {
            float passed = 1f;
            foreach (ArmorItemExtension armor in Covering(worn, zone))
            {
                passed *= BlastInjury.Passed(armor.Profile.BombArmor, armor.Integrity);
            }

            return passed;
        }

        private static IEnumerable<ArmorItemExtension> Covering(WornGear worn, BodyZone zone) =>
            worn.With<ArmorItemExtension>().Where(armor => armor.Profile.CoveredZones.Contains(zone));
    }
}
