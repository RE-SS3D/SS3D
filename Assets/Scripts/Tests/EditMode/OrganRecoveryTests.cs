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

        [Test]
        public void ACriticalOrDeadBody_MendsNothing()
        {
            List<OrganState> organs = Organs(50f);
            Tick(organs, 60, mends: false);
            Assert.IsTrue(organs.TrueForAll(organ => organ.FunctionPercent == 50f));
        }

        [Test]
        public void MendingPastTheLine_IsNoLongerCritical()
        {
            List<OrganState> organs = Organs(HealthConstants.CriticalOrganFunctionPercent - 0.02f);
            Tick(organs, 1, mends: true);
            Assert.IsFalse(organs.Find(organ => organ.Type == OrganType.Liver).IsCritical);
        }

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
