using NUnit.Framework;
using SS3D.Systems.Health;

namespace EditorTests
{
    /// <summary>
    /// Slice 1 of the health GitBook parity plan: a severed limb takes its share of blood capacity, so the body drains
    /// and fills faster, while severing itself never changes the blood ratio (plan decisions 11, 12).
    /// </summary>
    public class BloodCapacityTests
    {
        [TestCase(BodyZone.LeftArm, 0.95f)]
        [TestCase(BodyZone.RightArm, 0.95f)]
        [TestCase(BodyZone.LeftLeg, 0.84f)]
        [TestCase(BodyZone.RightLeg, 0.84f)]
        [TestCase(BodyZone.Head, 1f)]
        public void SeveringTakesTheLimbsShareOfCapacity(BodyZone zone, float expected)
        {
            ZoneDamageState[] zones = Zones(zone);

            Assert.AreEqual(expected, HealthSimulation.BloodCapacity(zones), 1e-5f);
        }

        [Test]
        public void EveryLimbSeveredLeavesTheTorsosShare()
        {
            ZoneDamageState[] zones = Zones(BodyZone.LeftArm, BodyZone.RightArm, BodyZone.LeftLeg, BodyZone.RightLeg);

            Assert.AreEqual(0.58f, HealthSimulation.BloodCapacity(zones), 1e-5f);
        }

        [TestCase(BodyZone.LeftArm)]
        [TestCase(BodyZone.RightArm)]
        [TestCase(BodyZone.LeftLeg)]
        [TestCase(BodyZone.RightLeg)]
        [TestCase(BodyZone.Head)]
        public void SeveringNeverChangesTheBloodRatio(BodyZone zone)
        {
            SystemicPools pools = new() { BloodVolumeRatio = 0.73f };
            ZoneDamageState[] zones = Zones(zone);

            HealthSnapshot snapshot = HealthSimulation.BuildSnapshot(pools, zones, HealthyOrgans());

            Assert.AreEqual(0.73f, snapshot.Pools.BloodVolumeRatio, 1e-6f);
        }

        [Test]
        public void AWholeBodyDrainsAtTheFixedRate()
        {
            ZoneDamageState[] zones = Zones();
            zones[(int)BodyZone.Chest].BleedingRate = 1f;
            SystemicPools pools = new() { BloodVolumeRatio = 1f };

            SystemicPools after = HealthSimulation.TickPools(pools, zones, HealthyOrgans());

            Assert.AreEqual(1f - HealthConstants.BleedingBloodDrainScale, after.BloodVolumeRatio, 1e-6f);
        }

        [Test]
        public void SeveredLegReachesCriticalInAbout25Ticks()
        {
            Assert.AreEqual(25, TicksToCritical(BodyZone.LeftLeg), 1);
        }

        [Test]
        public void SeveredArmReachesCriticalInAbout29Ticks()
        {
            Assert.AreEqual(29, TicksToCritical(BodyZone.RightArm), 1);
        }

        [Test]
        public void TransfusionFillsAnAmputeeFurther()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 0.4f };
            float legless = HealthSimulation.BloodCapacity(Zones(BodyZone.LeftLeg));

            SystemicPools whole = HealthSimulation.ApplyBloodTransfusion(pools, 0.35f);
            SystemicPools amputee = HealthSimulation.ApplyBloodTransfusion(pools, 0.35f, legless);

            Assert.AreEqual(0.75f, whole.BloodVolumeRatio, 1e-5f);
            Assert.AreEqual(0.4f + 0.35f / 0.84f, amputee.BloodVolumeRatio, 1e-5f);
        }

        [Test]
        public void TransfusionStillCapsAtFull()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 0.9f };

            SystemicPools after = HealthSimulation.ApplyBloodTransfusion(pools, 0.35f, 0.58f);

            Assert.AreEqual(1f, after.BloodVolumeRatio, 1e-6f);
        }

        private static int TicksToCritical(BodyZone severed)
        {
            ZoneDamageState[] zones = Zones(severed);
            OrganState[] organs = HealthyOrgans();
            SystemicPools pools = SystemicPools.Default;

            for (int tick = 1; tick <= 200; tick++)
            {
                pools = HealthSimulation.TickPools(pools, zones, organs);
                if (pools.BloodVolumeRatio <= HealthConstants.CriticalBloodVolumeRatio)
                {
                    return tick;
                }
            }

            return -1;
        }

        private static ZoneDamageState[] Zones(params BodyZone[] severed)
        {
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i] = ZoneDamageState.Default;
            }

            foreach (BodyZone zone in severed)
            {
                HealthSimulation.ApplySeverance(ref zones[(int)zone]);
            }

            return zones;
        }

        private static OrganState[] HealthyOrgans() => new[]
        {
            OrganState.Default(OrganType.Heart),
            OrganState.Default(OrganType.LeftLung),
            OrganState.Default(OrganType.RightLung),
            OrganState.Default(OrganType.Liver),
            OrganState.Default(OrganType.Brain),
        };
    }
}
