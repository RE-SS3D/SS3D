using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Slice 4a of the health GitBook parity plan: lung oxy formula, one-lung compensation and lateral lung damage
    /// (health.md §2, §3).
    /// </summary>
    public class LungTests
    {
        private const float Base = HealthConstants.BaseOxygenDemand;

        [TestCase(1f)]
        [TestCase(0.8f)]
        [TestCase(0.6f)]
        [TestCase(0.45f)]
        public void HealthyLungsInFullAirKeepThePreSliceOxyDelta(float bloodRatio)
        {
            OrganState[] organs = Organs(100f, 100f);
            SystemicPools pools = new() { BloodVolumeRatio = bloodRatio, OxyDebt = 0.5f };

            // The formula before slice 4a: lung intake added to the delta.
            float expected = HealthSimulation.LungIntake(organs, 1f, bloodRatio)
                - HealthSimulation.HeartDelivery(organs, bloodRatio)
                - Base
                + (1f - bloodRatio) * HealthConstants.LowBloodOxyDebtGainScale;

            SystemicPools after = HealthSimulation.TickPools(pools, Zones(), organs, atmosphereO2: 1f);

            Assert.AreEqual(0.5f + expected, after.OxyDebt, 1e-5f);
        }

        // Delta at full blood and heart, in units of BaseOxygenDemand: Base · (1 − 2·A·L), capped at +1.
        [TestCase(1f, 1f, -1f)]
        [TestCase(0.75f, 1f, -0.5f)]
        [TestCase(1f, 0.5f, 0f)]
        [TestCase(0.5f, 1f, 0f)]
        [TestCase(1f, 0.25f, 0.5f)]
        [TestCase(0.5f, 0.5f, 0.5f)]
        [TestCase(0.25f, 1f, 0.5f)]
        [TestCase(0.1f, 1f, 0.8f)]
        [TestCase(0f, 1f, 1f)]
        [TestCase(1f, 0f, 1f)]
        public void OxyDeltaFollowsAirTimesLungs(float air, float lungs, float expectedBaseUnits)
        {
            OrganState[] organs = Organs(lungs * 100f, lungs * 100f);
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.5f };

            SystemicPools after = HealthSimulation.TickPools(pools, Zones(), organs, atmosphereO2: air);

            Assert.AreEqual(0.5f + expectedBaseUnits * Base, after.OxyDebt, 1e-5f);
        }

        [Test]
        public void OxyDeltaNeverExceedsTheFullDemand()
        {
            Assert.AreEqual(Base, HealthSimulation.OxyDelta(Base * 5f, 0.1f, 0.1f), 1e-6f);
            Assert.AreEqual(Base, HealthSimulation.OxyDelta(-Base, 0f, 1f), 1e-6f);
        }

        [Test]
        public void PartialLungDamageNoLongerSpeedsRecovery()
        {
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.5f };

            float healthy = HealthSimulation.TickPools(pools, Zones(), Organs(100f, 100f)).OxyDebt;
            float hurt = HealthSimulation.TickPools(pools, Zones(), Organs(70f, 70f)).OxyDebt;

            Assert.Greater(hurt, healthy, "a damaged lung recovers oxy debt more slowly than a healthy one");
        }

        [Test]
        public void OneWorkingLungHoldsOxyLevelAtRest()
        {
            OrganState[] organs = Organs(0f, 100f);
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.3f };

            for (int i = 0; i < 60; i++)
            {
                pools = HealthSimulation.TickPools(pools, Zones(), organs);
            }

            Assert.AreEqual(0.3f, pools.OxyDebt, 1e-4f);
        }

        [Test]
        public void TheWeakerOfBreathAndCirculationSetsThePace()
        {
            OrganState[] heartAt64 = Organs(100f, 100f);
            heartAt64[0] = new OrganState { Type = OrganType.Heart, FunctionPercent = 64f };
            OrganState[] both = Organs(70f, 70f);
            both[0] = heartAt64[0];
            SystemicPools pools = new() { BloodVolumeRatio = 1f, OxyDebt = 0.5f };

            float heartOnly = HealthSimulation.TickPools(pools, Zones(), heartAt64).OxyDebt;
            float lungsOnly = HealthSimulation.TickPools(pools, Zones(), Organs(70f, 70f)).OxyDebt;
            float bothHurt = HealthSimulation.TickPools(pools, Zones(), both).OxyDebt;

            Assert.Less(heartOnly, 0.5f);
            Assert.Less(lungsOnly, 0.5f);
            Assert.AreEqual(Mathf.Max(heartOnly, lungsOnly), bothHurt, 1e-6f, "lung and heart damage don't stack");
        }

        [Test]
        public void ThinAirBelowTwelveKpaOxygenBuildsDebtAndAboveItRecovers()
        {
            SystemicPools start = new() { BloodVolumeRatio = 1f, OxyDebt = 0.3f };
            float pressure = 100f;

            float thin = HealthEnvironmentExposure.NormalizeBreathability(11f / pressure, pressure, isVacuum: false);
            float level = HealthEnvironmentExposure.NormalizeBreathability(12f / pressure, pressure, isVacuum: false);
            float better = HealthEnvironmentExposure.NormalizeBreathability(14f / pressure, pressure, isVacuum: false);

            Assert.Greater(HealthSimulation.TickPools(start, Zones(), Organs(100f, 100f), thin).OxyDebt, 0.3f);
            Assert.AreEqual(0.3f, HealthSimulation.TickPools(start, Zones(), Organs(100f, 100f), level).OxyDebt, 1e-4f);

            float fullAir = HealthSimulation.TickPools(start, Zones(), Organs(100f, 100f), 1f).OxyDebt;
            float betterAir = HealthSimulation.TickPools(start, Zones(), Organs(100f, 100f), better).OxyDebt;
            Assert.Less(betterAir, 0.3f);
            Assert.Greater(betterAir, fullAir, "air between 12 and 18 kPa O₂ recovers, but more slowly");
        }

        [Test]
        public void PressureStopsDamagingTheLungsAtTheEnvironmentFloor()
        {
            const float floor = HealthConstants.EnvironmentLungFunctionFloorPercent;
            List<OrganState> organs = Organs(100f, 100f).ToList();
            for (int i = 0; i < 60; i++)
            {
                OrganSimulation.ApplyLungDamage(organs, HealthEnvironmentExposure.PressureLungDamage(0f, isVacuum: true));
            }

            Assert.AreEqual(floor, Lung(organs, OrganType.LeftLung), 1e-4f);
            Assert.AreEqual(floor, Lung(organs, OrganType.RightLung), 1e-4f);

            // Average floor + 2: only those 2 points go, off both lungs.
            List<OrganState> shot = Organs(2f * floor - 96f, 100f).ToList();
            OrganSimulation.ApplyLungDamage(shot, HealthConstants.VacuumLungDamagePerTick);
            Assert.AreEqual(2f * floor - 98f, Lung(shot, OrganType.LeftLung), 1e-4f);
            Assert.AreEqual(98f, Lung(shot, OrganType.RightLung), 1e-4f);

            List<OrganState> belowFloor = Organs(0f, 100f).ToList();
            OrganSimulation.ApplyLungDamage(belowFloor, HealthConstants.VacuumLungDamagePerTick);
            Assert.AreEqual(100f, Lung(belowFloor, OrganType.RightLung), 1e-4f, "weapons took it lower; pressure adds nothing");
        }

        [Test]
        public void ARescueFromVacuumRecoversInCleanAir()
        {
            List<OrganState> organs = Organs(100f, 100f).ToList();
            SystemicPools pools = SystemicPools.Default;
            for (int i = 0; i < 15; i++)
            {
                OrganSimulation.ApplyLungDamage(organs, HealthEnvironmentExposure.PressureLungDamage(0f, isVacuum: true));
                pools = HealthSimulation.TickPools(pools, Zones(), organs, atmosphereO2: 0f);
            }

            float rescued = pools.OxyDebt;
            for (int i = 0; i < 300; i++)
            {
                pools = HealthSimulation.TickPools(pools, Zones(), organs, atmosphereO2: 1f);
            }

            Assert.Greater(rescued, 0f);
            Assert.Less(pools.OxyDebt, rescued);
        }

        [Test]
        public void OneLungDrawsAFullBreath()
        {
            float full = HealthEnvironmentExposure.BreathOxygenMoles(1f, 1f);

            Assert.AreEqual(full, HealthEnvironmentExposure.BreathOxygenMoles(1f, 0.5f), 1e-6f);
            Assert.AreEqual(full * 0.5f, HealthEnvironmentExposure.BreathOxygenMoles(1f, 0.25f), 1e-6f);
            Assert.AreEqual(0f, HealthEnvironmentExposure.BreathOxygenMoles(1f, 0f), 1e-6f);
        }

        [Test]
        public void SnapshotCarriesStoredLungFunction()
        {
            HealthSnapshot oneLung = HealthSimulation.BuildSnapshot(SystemicPools.Default, Zones(), Organs(0f, 100f));
            HealthSnapshot lowBlood = HealthSimulation.BuildSnapshot(
                new SystemicPools { BloodVolumeRatio = 0.5f }, Zones(), Organs(100f, 100f));

            Assert.AreEqual(0.5f, oneLung.LungFunction01, 1e-6f);
            Assert.AreEqual(1f, lowBlood.LungFunction01, 1e-6f, "blood loss doesn't read as lung damage");
            Assert.AreEqual(1f, HealthSnapshot.Default.LungFunction01);
        }

        [TestCase(1f, 0f)]
        [TestCase(0.8f, 0f)]
        [TestCase(0.75f, 0f)]
        [TestCase(0.625f, 0.25f)]
        [TestCase(0.5f, 0.5f)]
        [TestCase(0.25f, 0.75f)]
        [TestCase(0f, 1f)]
        public void BreathingCueStartsBelowThreeQuartersLungFunction(float lungs, float expected)
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.LungFunction01 = lungs;
            Assert.AreEqual(expected, HealthPersonalAudioMapper.ComputeBreathingIntensity(snapshot), 1e-4f);
        }

        [Test]
        public void DamagedLungsLabourTheBreathingCue()
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.LungFunction01 = 0.5f;
            Assert.AreEqual(0.5f, HealthPersonalAudioMapper.ComputeBreathingIntensity(snapshot), 1e-4f);

            snapshot.Pools.OxyDebt = HealthConstants.CriticalOxyDebt;
            Assert.AreEqual(1f, HealthPersonalAudioMapper.ComputeBreathingIntensity(snapshot), 1e-4f, "max-merged with oxy");
        }

        [TestCase(0.5f, true)]
        [TestCase(0.3f, true)]
        [TestCase(0.6f, false)]
        public void SelfExamineSaysShortOfBreathAtHalfLungFunction(float lungs, bool expected)
        {
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.LungFunction01 = lungs;
            HealthDebugDetail detail = HealthyDetail();
            detail.LeftLung = new OrganState { Type = OrganType.LeftLung, FunctionPercent = lungs * 100f };
            detail.RightLung = new OrganState { Type = OrganType.RightLung, FunctionPercent = lungs * 100f };

            List<ExamineSection> sections = new();
            CharacterExamineHealthBuilder.AppendSections(snapshot, detail, includeSelfDetail: true, sections);

            Assert.AreEqual(expected, sections.Any(s => s.Text == ExamineHealthKeys.FeelShortOfBreathFallback));
        }

        [TestCase(0.06f, HitSide.Right)]
        [TestCase(-0.06f, HitSide.Left)]
        [TestCase(0.04f, HitSide.Center)]
        [TestCase(-0.04f, HitSide.Center)]
        [TestCase(0f, HitSide.Center)]
        public void LateralSideHasADeadBand(float offsetRight, HitSide expected)
        {
            Assert.AreEqual(expected, ZoneTargetResolver.LateralSide(offsetRight));
        }

        [TestCase(BodyZone.Chest)]
        [TestCase(BodyZone.Groin)]
        public void ChestHitFromTheLeftDamagesTheLeftLungMore(BodyZone zone)
        {
            List<OrganState> organs = Organs(100f, 100f).ToList();
            OrganSimulation.ApplyZoneDamageToOrgans(zone, 40f, 0f, organs, HitSide.Left);

            float lungDamage = 40f * HealthConstants.ChestBruteToLungDamageScale;
            Assert.AreEqual(100f - lungDamage * 1.5f, Lung(organs, OrganType.LeftLung), 1e-4f);
            Assert.AreEqual(100f - lungDamage * 0.5f, Lung(organs, OrganType.RightLung), 1e-4f);
        }

        [Test]
        public void CentredHitsStaySymmetricAndTotalLungDamageIsUnchanged()
        {
            List<OrganState> centre = Organs(100f, 100f).ToList();
            List<OrganState> right = Organs(100f, 100f).ToList();
            OrganSimulation.ApplyZoneDamageToOrgans(BodyZone.Chest, 40f, 0f, centre);
            OrganSimulation.ApplyZoneDamageToOrgans(BodyZone.Chest, 40f, 0f, right, HitSide.Right);

            Assert.AreEqual(Lung(centre, OrganType.LeftLung), Lung(centre, OrganType.RightLung), 1e-4f);
            Assert.Greater(Lung(right, OrganType.LeftLung), Lung(right, OrganType.RightLung));
            Assert.AreEqual(
                Lung(centre, OrganType.LeftLung) + Lung(centre, OrganType.RightLung),
                Lung(right, OrganType.LeftLung) + Lung(right, OrganType.RightLung),
                1e-4f);
        }

        [Test]
        public void PacketsDefaultToACentredHit()
        {
            Assert.AreEqual(HitSide.Center, new MeleeDamagePacket(10f).Side);
            Assert.AreEqual(HitSide.Center, MeleeWeaponProfile.Fists.ToDamagePacket().Side);
            Assert.AreEqual(HitSide.Left, RangedWeaponProfile.M4.ToDamagePacket(HitSide.Left).Side);
        }

        private static float Lung(IReadOnlyList<OrganState> organs, OrganType lung) =>
            OrganSimulation.GetStoredOrganFunction(organs, lung);

        private static OrganState[] Organs(float leftLung, float rightLung) => new[]
        {
            OrganState.Default(OrganType.Heart),
            new OrganState { Type = OrganType.LeftLung, FunctionPercent = leftLung },
            new OrganState { Type = OrganType.RightLung, FunctionPercent = rightLung },
            OrganState.Default(OrganType.Liver),
            OrganState.Default(OrganType.Brain),
        };

        private static ZoneDamageState[] Zones()
        {
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            for (int i = 0; i < zones.Length; i++)
            {
                zones[i] = ZoneDamageState.Default;
            }

            return zones;
        }

        private static HealthDebugDetail HealthyDetail() => new()
        {
            Brain = OrganState.Default(OrganType.Brain),
            Heart = OrganState.Default(OrganType.Heart),
            LeftLung = OrganState.Default(OrganType.LeftLung),
            RightLung = OrganState.Default(OrganType.RightLung),
            Liver = OrganState.Default(OrganType.Liver),
        };
    }
}
