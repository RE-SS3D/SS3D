using NUnit.Framework;
using SS3D.Systems.Evacuation;

namespace SS3D.Tests.EditMode
{
    /// <summary>The evacuation shuttle's run in to the dock and out again, by the clock.</summary>
    public class EvacShuttleRouteTests
    {
        private const float Tick = 1f / 30f;

        [Test]
        public void ComesInWithoutJumpsOrBackingUp_AndSlowsToDockingSpeed()
        {
            float last = EvacShuttleRoute.DistanceBefore(EvacTimes.Arrival);
            Assert.AreEqual(EvacShuttleRoute.FarDistance, last, 0.01f);
            for (float left = EvacTimes.Arrival - Tick; left > 0f; left -= Tick)
            {
                float now = EvacShuttleRoute.DistanceBefore(left);
                Assert.That(last - now, Is.InRange(-0.001f, (EvacShuttleRoute.CruiseSpeed * Tick) + 0.01f), $"{left} s before docking");
                last = now;
            }

            Assert.AreEqual(EvacShuttleRoute.StandOff, EvacShuttleRoute.DistanceBefore(0f), 0.001f);
            Assert.AreEqual(EvacShuttleRoute.DockingSpeed, EvacShuttleRoute.SpeedBefore(0f), 0.001f);
        }

        [Test]
        public void AShorterCall_IsStillFlownInFromOutOfSight()
        {
            Assert.AreEqual(EvacShuttleRoute.FarDistance, EvacShuttleRoute.DistanceBefore(EvacTimes.Arrival * EvacTimes.AutomaticShare), 0.01f);
        }

        [Test]
        public void LeavesTheDockFromRest_AndIsOutOfSightBeforeCentCom()
        {
            Assert.AreEqual(0f, EvacShuttleRoute.DistanceAfter(0f, 0f, 0f), 0.001f);
            Assert.Less(EvacShuttleRoute.DistanceAfter(Tick, 0f, 0f), 0.01f);
            Assert.Greater(EvacShuttleRoute.DistanceAfter(EvacTimes.Transit, 0f, 0f), 200f);
        }

        [Test]
        public void ARecalledShuttle_TurnsBackWithoutAJump()
        {
            const float left = 10f;
            float distance = EvacShuttleRoute.DistanceBefore(left);
            float speed = EvacShuttleRoute.SpeedBefore(left);
            Assert.AreEqual(distance, EvacShuttleRoute.DistanceAfter(0f, distance, speed), 0.001f);

            // It is still coming in at first, and never reaches the station.
            float nearest = distance;
            for (float after = 0f; after < 60f; after += Tick)
                nearest = System.Math.Min(nearest, EvacShuttleRoute.DistanceAfter(after, distance, speed));
            Assert.Less(nearest, distance);
            Assert.Greater(nearest, 0f);
            Assert.Greater(EvacShuttleRoute.DistanceAfter(60f, distance, speed), distance);
        }
    }
}
