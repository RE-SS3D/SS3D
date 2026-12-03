using NUnit.Framework;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;

namespace EditorTests
{
    /// <summary>
    /// Slice 3 of the health GitBook parity plan: a brute hit that takes an arm into Severe drops what that hand
    /// holds, and either arm drops a two-handed weapon (health.md §5; plan decision 24). Burn never does, and a Downed
    /// body keeps its items (health.md §4). An arm turning Disabled drops nothing by itself; a severed one always does.
    /// </summary>
    public class ArmDropTests
    {
        private const float M4Round = 18f;

        [TestCase(BodyZone.LeftArm)]
        [TestCase(BodyZone.RightArm)]
        public void ThirdPiercingRoundOnAnArmDropsThatHand(BodyZone arm)
        {
            ZoneDamageState state = ZoneDamageState.Default;

            Assert.AreEqual(0, Hit(ref state, arm, M4Round, 0f, BruteType.Piercing), "first round");
            Assert.AreEqual(0, Hit(ref state, arm, M4Round, 0f, BruteType.Piercing), "second round");
            Assert.AreEqual(1 << (int)arm, Hit(ref state, arm, M4Round, 0f, BruteType.Piercing), "third round");
            Assert.AreEqual(0, Hit(ref state, arm, M4Round, 0f, BruteType.Piercing), "already Severe");
        }

        [Test]
        public void AHitStraightIntoDisabledAlsoDrops()
        {
            ZoneDamageState state = ZoneDamageState.Default;

            Assert.AreEqual(1 << (int)BodyZone.RightArm,
                Hit(ref state, BodyZone.RightArm, HealthConstants.DisabledThreshold, 0f, BruteType.Piercing));
        }

        [Test]
        public void BluntCrossesSevereSoonerOnAnArm()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            float justUnderSevere = HealthConstants.SevereThreshold - 3f;

            Assert.AreEqual(1 << (int)BodyZone.LeftArm,
                Hit(ref state, BodyZone.LeftArm, justUnderSevere, 0f, BruteType.Blunt));
        }

        [Test]
        public void DownedBodyKeepsWhatItHolds()
        {
            ZoneDamageState state = ZoneDamageState.Default;

            Assert.AreEqual(0,
                Hit(ref state, BodyZone.RightArm, HealthConstants.SevereThreshold, 0f, BruteType.Piercing, downed: true));
        }

        [Test]
        public void BurnIntoSevereNeverDrops()
        {
            ZoneDamageState state = ZoneDamageState.Default;

            Assert.AreEqual(0, Hit(ref state, BodyZone.RightArm, 0f, HealthConstants.BurnSevereThreshold, BruteType.Blunt));
        }

        [Test]
        public void SmallBruteOnABurnLedCrossingDoesNotDrop()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            Hit(ref state, BodyZone.RightArm, 0f, HealthConstants.BurnSevereThreshold - 1f, BruteType.Blunt);

            Assert.AreEqual(0, Hit(ref state, BodyZone.RightArm, 1f, 1f, BruteType.Piercing));
        }

        [Test]
        public void BurnFromSevereIntoDisabledNeverDrops()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            Hit(ref state, BodyZone.LeftArm, 0f, HealthConstants.BurnSevereThreshold, BruteType.Blunt);
            HealthSnapshot before = Snapshot(disabledMask: 0, severedMask: 0);

            WoundSeverity severity = HealthSimulation.ApplyZoneHit(
                ref state, BodyZone.LeftArm, 0f, HealthConstants.BurnDisabledThreshold, BruteType.Blunt);
            HealthSnapshot after = Snapshot(disabledMask: 1 << (int)BodyZone.LeftArm, severedMask: 0);

            Assert.IsTrue(state.IsDisabled);
            Assert.AreEqual(0, HealthSimulation.HeldItemDropMask(before, after, (BodyZone.LeftArm, severity, state)));
        }

        [Test]
        public void DownedBodyShotIntoDisabledKeepsWhatItHolds()
        {
            ZoneDamageState state = ZoneDamageState.Default;
            HealthSnapshot before = Snapshot(disabledMask: 0, severedMask: 0, downed: true);

            WoundSeverity severity = HealthSimulation.ApplyZoneHit(
                ref state, BodyZone.RightArm, HealthConstants.DisabledThreshold, 0f, BruteType.Piercing);
            HealthSnapshot after = Snapshot(disabledMask: 1 << (int)BodyZone.RightArm, severedMask: 0, downed: true);

            Assert.AreEqual(0, HealthSimulation.HeldItemDropMask(before, after, (BodyZone.RightArm, severity, state)));
        }

        [Test]
        public void ASeveredArmAlwaysDrops()
        {
            int arm = 1 << (int)BodyZone.RightArm;
            HealthSnapshot before = Snapshot(disabledMask: arm, severedMask: 0, downed: true);
            HealthSnapshot after = Snapshot(disabledMask: arm, severedMask: arm, downed: true);

            Assert.AreEqual(arm, HealthSimulation.HeldItemDropMask(before, after, hit: null));
        }

        [TestCase(BodyZone.Chest)]
        [TestCase(BodyZone.Head)]
        [TestCase(BodyZone.LeftLeg)]
        [TestCase(BodyZone.Groin)]
        public void OnlyArmsDrop(BodyZone zone)
        {
            ZoneDamageState state = ZoneDamageState.Default;

            Assert.AreEqual(0, Hit(ref state, zone, HealthConstants.SevereThreshold, 0f, BruteType.Piercing));
        }

        [TestCase(HandSide.Right, false, BodyZone.RightArm, true)]
        [TestCase(HandSide.Right, false, BodyZone.LeftArm, false)]
        [TestCase(HandSide.Right, true, BodyZone.LeftArm, true)]
        [TestCase(HandSide.Right, true, BodyZone.RightArm, true)]
        [TestCase(HandSide.Left, true, BodyZone.RightArm, true)]
        [TestCase(HandSide.Left, false, BodyZone.RightArm, false)]
        public void EitherArmDropsATwoHandedWeapon(HandSide hand, bool twoHanded, BodyZone hurtArm, bool drops)
        {
            Assert.AreEqual(drops, HealthBodyPresentation.HandDrops(hand, twoHanded, 1 << (int)hurtArm));
        }

        private static HealthSnapshot Snapshot(int disabledMask, int severedMask, bool downed = false)
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.DisabledZoneMask = disabledMask;
            snapshot.SeveredZoneMask = severedMask;
            snapshot.State = downed ? HealthState.Downed : snapshot.State;
            return snapshot;
        }

        private static int Hit(
            ref ZoneDamageState state,
            BodyZone zone,
            float brute,
            float burn,
            BruteType bruteType,
            bool downed = false)
        {
            WoundSeverity before = HealthSimulation.ApplyZoneHit(ref state, zone, brute, burn, bruteType);
            return HealthSimulation.ArmDropMask(zone, before, state, downed);
        }
    }
}
