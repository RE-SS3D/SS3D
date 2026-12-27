using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Health;

namespace SS3D.Tests.EditMode
{
    /// <summary>Organs that mend by themselves (health.md §3), and lungs that smoke wears (smoking.md §2a).</summary>
    public sealed class OrganRecoveryTests
    {
        [Test]
        public void HeartLungsAndLiver_MendThreePercentAMinute_TheBrainDoesNot()
        {
            List<OrganState> organs = Organs(50f);
            Tick(organs, 60, mends: true);

            foreach (OrganState organ in organs)
            {
                Assert.AreEqual(organ.Type == OrganType.Brain ? 50f : 53f, organ.FunctionPercent, 0.01f, organ.Type.ToString());
            }
        }

        [Test]
        public void AStoppedOrgan_StaysStopped_AndAHealthyOneStopsAtTheTop([Values(0f, 100f)] float function)
        {
            List<OrganState> organs = Organs(function);
            Tick(organs, 30, mends: true);
            Assert.IsTrue(organs.TrueForAll(organ => organ.FunctionPercent == function));
        }

        [TestCase(HealthState.Healthy, 53f)]
        [TestCase(HealthState.Downed, 53f)]
        [TestCase(HealthState.Critical, 50f)]
        [TestCase(HealthState.CardiacArrest, 50f)]
        [TestCase(HealthState.Dead, 50f)]
        public void OnlyABodyAliveAndNotCritical_Mends(HealthState state, float afterAMinute)
        {
            List<OrganState> organs = Organs(50f);
            Tick(organs, 60, OrganSimulation.MendsIn(state));
            Assert.AreEqual(afterAMinute, organs.Find(organ => organ.Type == OrganType.Liver).FunctionPercent, 0.01f);
        }

        [Test]
        public void MendingPastTheLine_IsNoLongerCritical()
        {
            List<OrganState> organs = Organs(HealthConstants.CriticalOrganFunctionPercent - 0.02f);
            Tick(organs, 1, mends: true);
            Assert.IsFalse(organs.Find(organ => organ.Type == OrganType.Liver).IsCritical);
        }

        [Test]
        public void AMendingBody_IsSentAboutThreeTimesAMinute_NotEverySecond()
        {
            List<OrganState> organs = Organs(50f);
            var zones = new ZoneDamageState[HealthConstants.ZoneCount];
            int sent = 0;
            HealthSnapshot snapshot = HealthSimulation.BuildSnapshot(SystemicPools.Default, zones, organs);
            HealthDebugDetail detail = HealthDebugDetail.FromStates(zones, organs);
            for (int i = 0; i < 60; i++)
            {
                Tick(organs, 1, mends: true);
                HealthSnapshot next = HealthSimulation.BuildSnapshot(SystemicPools.Default, zones, organs);
                HealthDebugDetail nextDetail = HealthDebugDetail.FromStates(zones, organs);
                sent += next.Equals(snapshot) && nextDetail.Equals(detail) ? 0 : 1;
                snapshot = next;
                detail = nextDetail;
            }

            Assert.That(sent, Is.InRange(2, 4));
        }

        [TestCase(0f, 0f)]
        [TestCase(0.001f, 1f)]
        [TestCase(49.95f, 50f)]
        [TestCase(50f, 50f)]
        [TestCase(99.2f, 100f)]
        [TestCase(100f, 100f)]
        public void WhatIsSentOfAnOrgan_IsAWholePercent_AndOnlyAStoppedOneReadsAsStopped(float function, float sent) =>
            Assert.AreEqual(sent, OrganState.SentPercent(function));

        [Test]
        public void Smoke_WearsBothLungs_NeverPastTheFloor()
        {
            List<OrganState> organs = Organs(100f);
            Assert.AreEqual(90f, Wear(organs, 10f), 0.01f);
            for (int i = 0; i < 10; i++)
            {
                Wear(organs, 20f);
            }

            Assert.AreEqual(HealthConstants.EnvironmentLungFunctionFloorPercent, Wear(organs, 20f), 0.01f);
            Assert.AreEqual(100f, organs.Find(organ => organ.Type == OrganType.Heart).FunctionPercent);
        }

        private static float Wear(List<OrganState> organs, float percent)
        {
            BodyChange.Apply(new BodyChange { Lungs = percent }, new ZoneDamageState[HealthConstants.ZoneCount], organs);
            return organs.Find(organ => organ.Type == OrganType.LeftLung).FunctionPercent;
        }

        private static void Tick(List<OrganState> organs, int seconds, bool mends)
        {
            for (int i = 0; i < seconds; i++)
            {
                OrganSimulation.TickOrganFunction(SystemicPools.Default, organs, held: false, mends: mends);
            }
        }

        private static List<OrganState> Organs(float function)
        {
            var organs = new List<OrganState>();
            foreach (OrganType type in new[] { OrganType.Brain, OrganType.Heart, OrganType.LeftLung, OrganType.RightLung, OrganType.Liver })
            {
                organs.Add(new OrganState { Type = type, FunctionPercent = function, IsCritical = function <= HealthConstants.CriticalOrganFunctionPercent });
            }

            return organs;
        }
    }
}
