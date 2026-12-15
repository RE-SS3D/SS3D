using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Sitting's rules (catalog U23, <see cref="SeatRules"/>): who may sit, stand and turn, and how a held move key turns a seat.</summary>
    public sealed class SeatRulesTests
    {
        [Test]
        public void StandingBodyInReachSitsOnFreeSeat()
        {
            Assert.IsTrue(SeatRules.MaySit(BodyState.Locomotion, SeatPhase.Empty, Vector3.zero, new Vector3(1f, 0.45f, 0f)));
        }

        [Test]
        public void TakenSeatOutOfReachSeatOrBusyBodyRefuses()
        {
            Vector3 seat = new(0.5f, 0.45f, 0f);
            Assert.IsFalse(SeatRules.MaySit(BodyState.Locomotion, SeatPhase.Seated, Vector3.zero, seat), "taken");
            Assert.IsFalse(SeatRules.MaySit(BodyState.Locomotion, SeatPhase.Empty, Vector3.zero, new Vector3(2f, 0f, 0f)), "out of reach");
            Assert.IsFalse(SeatRules.MaySit(BodyState.Crawling, SeatPhase.Empty, Vector3.zero, seat), "Downed");
            Assert.IsFalse(SeatRules.MaySit(BodyState.Seated, SeatPhase.Empty, Vector3.zero, seat), "already seated");
        }

        [Test]
        public void ReachIgnoresTheSeatsHeight()
        {
            Assert.IsTrue(SeatRules.MaySit(BodyState.Locomotion, SeatPhase.Empty, Vector3.zero, new Vector3(0f, 3f, SeatRules.SitReach)));
        }

        [Test]
        public void OnlyASeatedBodyStandsOrTurns()
        {
            Assert.IsTrue(SeatRules.MayStand(SeatPhase.Seated));
            Assert.IsFalse(SeatRules.MayStand(SeatPhase.SittingDown), "still sitting down");
            Assert.IsFalse(SeatRules.MayStand(SeatPhase.GettingUp), "already getting up");
            Assert.IsTrue(SeatRules.MayTurn(SeatPhase.Seated));
            Assert.IsFalse(SeatRules.MayTurn(SeatPhase.SittingDown));
        }

        [TestCase(0f, 1f, 0f)]
        [TestCase(1f, 0f, 90f)]
        [TestCase(0f, -1f, 180f)]
        [TestCase(-1f, 0f, 270f)]
        [TestCase(1f, 1f, 45f)]
        [TestCase(1f, 0.2f, 90f)]
        public void MoveKeyTurnsToNearestStep(float x, float z, float yaw)
        {
            Assert.AreEqual(yaw, SeatRules.StepYaw(new Vector3(x, 0f, z)), 0.001f);
        }

        [Test]
        public void ProgressRunsOverEachTransition()
        {
            Assert.AreEqual(0.5f, SeatRules.Progress(SeatPhase.SittingDown, SeatRules.SitDownSeconds / 2f), 0.001f);
            Assert.AreEqual(1f, SeatRules.Progress(SeatPhase.GettingUp, 10f), 0.001f);
            Assert.AreEqual(1f, SeatRules.Progress(SeatPhase.Seated, 0f), 0.001f);
        }

        [Test]
        public void StepsOffAheadFirstThenTheSidesThenBehind()
        {
            Vector3[] spots = SeatRules.ExitSpots(Vector3.zero, Vector3.forward, Vector3.right);
            Assert.AreEqual(4, spots.Length);
            Assert.AreEqual(Vector3.forward * SeatRules.ExitDistance, spots[0]);
            Assert.AreEqual(Vector3.left * SeatRules.ExitDistance, spots[1]);
            Assert.AreEqual(Vector3.right * SeatRules.ExitDistance, spots[2]);
            Assert.AreEqual(Vector3.back * SeatRules.ExitDistance, spots[3]);
        }
    }
}
