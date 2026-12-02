using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>
    /// Slice 2 of the health GitBook parity plan: brute subtypes as a tag on the hit (combat.md §2, health.md §5).
    /// Slash bleeds ×1.5, piercing ×1.0, blunt ×0.5; blunt counts ×1.15 toward a limb's severity; only slash severs.
    /// </summary>
    public class DamageSubtypeTests
    {
        private static ZoneDamageState Hit(BodyZone zone, float brute, BruteType type, float burn = 0f)
        {
            ZoneDamageState state = ZoneDamageState.Default;
            HealthSimulation.ApplyZoneHit(ref state, zone, brute, burn, type);
            return state;
        }

        [Test]
        public void AKnifeWoundBleedsThreeTimesAClubWoundOfTheSameTier()
        {
            ZoneDamageState knife = Hit(BodyZone.Chest, 30f, BruteType.Slash);
            ZoneDamageState club = Hit(BodyZone.Chest, 30f, BruteType.Blunt);

            Assert.AreEqual(WoundSeverity.Wound, knife.Severity);
            Assert.AreEqual(WoundSeverity.Wound, club.Severity);
            Assert.AreEqual(0.75f, knife.BleedingRate, 1e-5f);
            Assert.AreEqual(0.25f, club.BleedingRate, 1e-5f);
            Assert.AreEqual(3f, knife.BleedingRate / club.BleedingRate, 1e-4f);
        }

        [TestCase(30f, WoundSeverity.Wound)]
        [TestCase(80f, WoundSeverity.Disabled)]
        public void PiercingBleedsAtThePlainRate(float brute, WoundSeverity tier)
        {
            ZoneDamageState state = Hit(BodyZone.LeftLeg, brute, BruteType.Piercing);

            Assert.AreEqual(tier, state.Severity);
            Assert.AreEqual(HealthSimulation.BleedingRateForSeverity(tier), state.BleedingRate, 1e-5f);
        }

        [Test]
        public void TheOldZoneHitIsAPiercingHit()
        {
            ZoneDamageState old = ZoneDamageState.Default;
            HealthSimulation.ApplyZoneHit(ref old, 30f, 0f);
            ZoneDamageState piercing = Hit(BodyZone.Chest, 30f, BruteType.Piercing);

            Assert.AreEqual(piercing.Severity, old.Severity);
            Assert.AreEqual(piercing.BleedingRate, old.BleedingRate);
            Assert.AreEqual(0f, old.SlashShare);
            Assert.AreEqual(0f, old.BluntShare);
        }

        [Test]
        public void AClubbedLegBreaksSooner()
        {
            // 66 brute: Severe on its own, 75.9 with the blunt bonus, past the 75 Disabled line.
            Assert.AreEqual(WoundSeverity.Severe, Hit(BodyZone.LeftLeg, 66f, BruteType.Piercing).Severity);
            Assert.AreEqual(WoundSeverity.Severe, Hit(BodyZone.LeftLeg, 66f, BruteType.Slash).Severity);
            ZoneDamageState clubbed = Hit(BodyZone.LeftLeg, 66f, BruteType.Blunt);
            Assert.AreEqual(WoundSeverity.Disabled, clubbed.Severity);
            Assert.IsTrue(clubbed.IsDisabled);
        }

        [Test]
        public void TheBluntBonusIsForLimbsOnly()
        {
            Assert.AreEqual(WoundSeverity.Severe, Hit(BodyZone.Chest, 66f, BruteType.Blunt).Severity);
            Assert.AreEqual(WoundSeverity.Severe, Hit(BodyZone.Head, 66f, BruteType.Blunt).Severity);
        }

        [Test]
        public void SharesBlendByBrute()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            HealthSimulation.ApplyZoneHit(ref state, BodyZone.Chest, 20f, 0f, BruteType.Slash);
            HealthSimulation.ApplyZoneHit(ref state, BodyZone.Chest, 20f, 0f, BruteType.Blunt);

            Assert.AreEqual(0.5f, state.SlashShare, 1e-5f);
            Assert.AreEqual(0.5f, state.BluntShare, 1e-5f);
            Assert.AreEqual(1f, state.BleedBias, 1e-5f, "half slash, half blunt bleeds like piercing");

            HealthSimulation.ApplyZoneHit(ref state, BodyZone.Chest, 40f, 0f, BruteType.Piercing);
            Assert.AreEqual(0.25f, state.SlashShare, 1e-5f);
            Assert.AreEqual(0.25f, state.BluntShare, 1e-5f);
        }

        [Test]
        public void AZeroInitialisedZoneReadsAsPiercing()
        {
            Assert.AreEqual(1f, default(ZoneDamageState).BleedBias);
        }

        [Test]
        public void HealingBruteAwayClearsTheMix()
        {
            ZoneDamageState state = Hit(BodyZone.RightArm, 30f, BruteType.Slash);
            state.Brute = 0f;
            HealthSimulation.RefreshZoneDerivedState(ref state, BodyZone.RightArm);

            Assert.AreEqual(0f, state.SlashShare);
            Assert.AreEqual(0f, state.BluntShare);
        }

        [Test]
        public void ABurnLedTierBleedsAtThePlainRate()
        {
            // Burn decides Severe; the small blunt hit doesn't halve its bleeding.
            ZoneDamageState state = Hit(BodyZone.Chest, 10f, BruteType.Blunt, burn: 55f);

            Assert.AreEqual(WoundSeverity.Severe, state.Severity);
            Assert.AreEqual(HealthSimulation.BleedingRateForSeverity(WoundSeverity.Severe), state.BleedingRate, 1e-5f);
        }

        [Test]
        public void ASeveredZoneKeepsItsBleedRate()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            HealthSimulation.ApplySeverance(ref state);
            HealthSimulation.ApplyZoneHit(ref state, BodyZone.LeftArm, 20f, 0f, BruteType.Slash);

            Assert.AreEqual(HealthSimulation.BleedingRateForSeverity(WoundSeverity.Severed), state.BleedingRate);
        }

        [Test]
        public void OnlySlashSevers()
        {
            Assert.IsTrue(new MeleeDamagePacket(10f, bruteType: BruteType.Slash).CanSever);
            Assert.IsFalse(new MeleeDamagePacket(10f, bruteType: BruteType.Piercing).CanSever);
            Assert.IsFalse(new MeleeDamagePacket(10f).CanSever, "a packet defaults to blunt");
        }

        [TestCase(0.25f)]
        [TestCase(0.75f)]
        [TestCase(2.25f)]
        [TestCase(2f)]
        public void TheSnapshotCarriesQuarterStepBleedRates(float rate)
        {
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            zones[(int)BodyZone.RightLeg] = new ZoneDamageState { BleedingRate = rate, Severity = WoundSeverity.Wound };
            zones[(int)BodyZone.Head] = new ZoneDamageState { BleedingRate = 0.5f, Severity = WoundSeverity.Wound };

            HealthSnapshot snapshot = HealthSimulation.BuildSnapshot(
                SystemicPools.Default, zones, new[] { OrganState.Default(OrganType.Brain) });

            Assert.AreEqual(rate, snapshot.GetZoneBleedingRate(BodyZone.RightLeg), 1e-5f);
            Assert.AreEqual(0.5f, snapshot.GetZoneBleedingRate(BodyZone.Head), 1e-5f);
            Assert.AreEqual(0f, snapshot.GetZoneBleedingRate(BodyZone.Chest));
        }
    }
}
