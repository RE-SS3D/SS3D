using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Shuttles;

namespace SS3D.Tests.EditMode
{
    /// <summary>The emergency shuttle's run in to the dock and out again, by the clock.</summary>
    public class EvacShuttleRouteTests
    {
        private const float Tick = 1f / 30f;

        /// <summary>Where a shuttle in front of the dock is, at its most.</summary>
        private const float Near = 40f;

        [Test]
        public void ComesOutOfHyperspace_AndSlowsToDockingSpeed_WithoutBackingUp()
        {
            Assert.AreEqual(EvacShuttleRoute.FarDistance, EvacShuttleRoute.DistanceBefore(EvacTimes.Arrival));
            Assert.AreEqual(ShuttleDriveState.Hyperspace, EvacShuttleRoute.DriveAt(EvacShuttleRoute.DistanceBefore(EvacTimes.Arrival)));

            float last = EvacShuttleRoute.DistanceBefore(EvacShuttleRoute.ApproachSeconds);
            Assert.Less(last, Near);
            Assert.AreEqual(ShuttleDriveState.Thrust, EvacShuttleRoute.DriveAt(last));
            for (float left = EvacShuttleRoute.ApproachSeconds - Tick; left > 0f; left -= Tick)
            {
                float now = EvacShuttleRoute.DistanceBefore(left);
                Assert.AreEqual(EvacShuttleRoute.SpeedBefore(left), (last - now) / Tick, 0.05f, $"{left} s before docking");
                last = now;
            }

            Assert.AreEqual(EvacShuttleRoute.StandOff, EvacShuttleRoute.DistanceBefore(0f), 0.001f);
            Assert.AreEqual(EvacShuttleRoute.DockingSpeed, EvacShuttleRoute.SpeedBefore(0f), 0.001f);
        }

        [Test]
        public void Leaves_ByBackingOff_Charging_AndJumping()
        {
            List<ShuttleDriveState> did = new();
            float last = 0f;
            float stoppedAt = 0f;
            for (float after = 0f; after <= EvacTimes.Transit; after += Tick)
            {
                float now = EvacShuttleRoute.DistanceAfter(after, 0f, 0f);
                ShuttleDriveState drive = EvacShuttleRoute.DriveAfter(after, 0f, 0f, EvacTimes.Transit - after);
                if (did.Count == 0 || did[^1] != drive)
                {
                    if (drive == ShuttleDriveState.Charging)
                        stoppedAt = now;
                    did.Add(drive);
                }

                if (now < Near)
                {
                    Assert.That(now - last, Is.InRange(0f, 2f * Tick), $"{after} s after leaving");
                    last = now;
                }

                Assert.AreEqual(now >= Near, did.Contains(ShuttleDriveState.Hyperspace), $"It is away once it jumped, {after} s after leaving");
            }

            CollectionAssert.AreEqual(new List<ShuttleDriveState> { ShuttleDriveState.Thrust, ShuttleDriveState.Charging, ShuttleDriveState.Hyperspace, ShuttleDriveState.Thrust }, did);
            Assert.AreEqual(stoppedAt, last, 0.01f, "It holds still while it charges");
            Assert.Greater(stoppedAt, EvacShuttleRoute.StandOff);
        }

        [Test]
        public void ARecalledShuttle_TurnsBackWithoutHittingTheStation_AndJumps()
        {
            const float left = 5f;
            float distance = EvacShuttleRoute.DistanceBefore(left);
            float speed = EvacShuttleRoute.SpeedBefore(left);
            Assert.AreEqual(distance, EvacShuttleRoute.DistanceAfter(0f, distance, speed), 0.001f);

            // It is still coming in at first, and never reaches the station.
            float nearest = distance;
            for (float after = 0f; after < 60f; after += Tick)
                nearest = System.Math.Min(nearest, EvacShuttleRoute.DistanceAfter(after, distance, speed));
            Assert.Less(nearest, distance);
            Assert.Greater(nearest, 0f);
            Assert.AreEqual(EvacShuttleRoute.FarDistance, EvacShuttleRoute.DistanceAfter(60f, distance, speed));
            Assert.AreEqual(ShuttleDriveState.Hyperspace, EvacShuttleRoute.DriveAfter(60f, distance, speed, float.PositiveInfinity));
        }

        [Test]
        public void ARecalledShuttle_StillInHyperspace_StaysThere()
        {
            Assert.AreEqual(EvacShuttleRoute.FarDistance, EvacShuttleRoute.DistanceAfter(0f, EvacShuttleRoute.FarDistance, 0f));
            Assert.AreEqual(ShuttleDriveState.Hyperspace, EvacShuttleRoute.DriveAfter(0f, EvacShuttleRoute.FarDistance, 0f, float.PositiveInfinity));
        }
    }
}
