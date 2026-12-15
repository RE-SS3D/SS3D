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
        public void OnlyASeatedBodyStands()
        {
            Assert.IsTrue(SeatRules.MayStand(SeatPhase.Seated));
            Assert.IsFalse(SeatRules.MayStand(SeatPhase.SittingDown), "still sitting down");
            Assert.IsFalse(SeatRules.MayStand(SeatPhase.GettingUp), "already getting up");
        }

        [Test]
        public void HeldDirectionSpinsTheSeatRoundAndSettlesOnIt()
        {
            float yaw = 0f;
            float rate = 0f;
            for (int i = 0; i < 200; i++)
            {
                yaw = SeatRules.Spin(yaw, ref rate, true, 180f, 0.02f);
            }

            Assert.AreEqual(180f, yaw, 0.5f, "settles on the held direction");
            Assert.AreEqual(0f, rate, 0.01f);
        }

        [Test]
        public void HeldDirectionNeverOvershootsFar()
        {
            float yaw = 0f;
            float rate = 0f;
            float furthest = 0f;
            for (int i = 0; i < 200; i++)
            {
                yaw = SeatRules.Spin(yaw, ref rate, true, 90f, 0.02f);
                furthest = Mathf.Max(furthest, Mathf.DeltaAngle(0f, yaw));
            }

            Assert.Less(furthest, 95f);
        }

        [Test]
        public void LettingGoPartWayCoastsTheSeatRound()
        {
            float yaw = 0f;
            float rate = 0f;
            for (int i = 0; i < 15; i++)
            {
                yaw = SeatRules.Spin(yaw, ref rate, true, 180f, 0.02f);
            }

            float atRelease = rate;
            float turned = 0f;
            for (int i = 0; i < 400; i++)
            {
                float before = yaw;
                yaw = SeatRules.Spin(yaw, ref rate, false, 0f, 0.02f);
                turned += Mathf.Abs(Mathf.DeltaAngle(before, yaw));
            }

            Assert.Greater(atRelease, 100f, "it was spinning when let go");
            Assert.AreEqual(0f, rate, 0.01f, "the spin dies away");
            Assert.Greater(turned, atRelease * atRelease / (2f * SeatRules.SpinFriction) * 0.9f, "it coasts on by the spin's own momentum");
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

        [Test]
        public void OnlyASeatedSitterRollsARollingSeat()
        {
            Assert.IsTrue(SeatRules.Rolls(SeatPhase.Seated, true));
            Assert.IsFalse(SeatRules.Rolls(SeatPhase.Seated, false), "a fixed seat turns instead");
            Assert.IsFalse(SeatRules.Rolls(SeatPhase.SittingDown, true), "not while sitting down");
            Assert.IsFalse(SeatRules.Rolls(SeatPhase.GettingUp, true), "not while getting up");
        }

        [Test]
        public void RollingSeatMovesAndTurnsButNeverRuns()
        {
            BodyCapabilities rolling = BodyCapabilities.RollingSeat();
            BodyCapabilities seated = BodyCapabilities.ForState(BodyState.Seated);

            Assert.IsTrue(rolling.CanMove && rolling.CanRotate);
            Assert.IsFalse(rolling.CanRun);
            Assert.AreEqual(seated.CanUseHands, rolling.CanUseHands);
            Assert.IsFalse(seated.CanMove, "a fixed seat holds the body still");
            Assert.That(SeatRules.RollSpeedFactor, Is.InRange(0.1f, 1f));
        }

        [Test]
        public void APushFromTheSideSpinsTheSeatItsWay_AndStraightOnStillTurnsIt()
        {
            float fromLeft = SeatRules.SpinFromPush(Vector3.forward, Vector3.right);
            float fromRight = SeatRules.SpinFromPush(Vector3.forward, Vector3.left);
            float straight = SeatRules.SpinFromPush(Vector3.forward, Vector3.back);

            Assert.That(fromLeft, Is.EqualTo(-fromRight).Within(1e-5f), "opposite sides spin opposite ways");
            Assert.That(Mathf.Abs(fromLeft), Is.EqualTo(1f).Within(1e-5f), "a push square from the side spins hardest");
            Assert.That(Mathf.Abs(straight), Is.EqualTo(0.4f).Within(1e-5f), "a push straight on still turns it some");
        }

        [Test]
        public void ABump_TradesSpeedLikeEqualMasses_WithSomeBounce()
        {
            (Vector3 kick, float spin) = SeatRules.Bump(Vector3.forward, 2f, 0f);

            float hitterAfter = 2f - kick.z;
            float hitAfter = kick.z;
            Assert.That(hitAfter, Is.GreaterThan(hitterAfter), "the one hit goes off faster than the one that hit it");
            Assert.That(hitAfter - hitterAfter, Is.EqualTo(SeatRules.BumpRestitution * 2f).Within(1e-4f), "they part at the bounce's share of the closing speed");
            Assert.That(hitterAfter, Is.InRange(0f, 0.5f), "the one that hit is stopped short, as one ball hits another");
            Assert.That(spin, Is.GreaterThan(0f).And.AtMost(SeatRules.BumpMaxSpin));
        }

        [Test]
        public void AGrazingBump_SpinsMoreThanAHeadOnOne()
        {
            float headOn = SeatRules.Bump(Vector3.forward, 0.6f, 0f).Spin;
            float grazing = SeatRules.Bump(Vector3.forward, 0.6f, 1.5f).Spin;

            Assert.That(grazing, Is.GreaterThan(headOn));
        }

        [Test]
        public void ABoothHoldsStill_AChairSpins()
        {
            Assert.IsTrue(SeatRules.Spins(SeatPhase.Seated, false, true), "a chair turns under its sitter");
            Assert.IsFalse(SeatRules.Spins(SeatPhase.Seated, false, false), "a booth doesn't");
            Assert.IsFalse(SeatRules.Rolls(SeatPhase.Seated, false), "nor does it roll");
        }
    }
}
