using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Pointing (owner's request 2026-12-05: a middle click points the selected hand's finger at the spot, and moving
    /// cancels it): what counts as a click, when a point may start and must end, and which way the arm and the head go.
    /// </summary>
    public sealed class PointRulesTests
    {
        private const float Right = 1f;
        private const float Left = -1f;

        [Test]
        public void ClickThatBarelyMoves_IsAClick_AndADragIsNot()
        {
            Assert.IsTrue(PointRules.IsClick(0f));
            Assert.IsTrue(PointRules.IsClick(PointRules.ClickSlopPixels));
            Assert.IsFalse(PointRules.IsClick(PointRules.ClickSlopPixels + 1f));
        }

        [Test]
        public void TheCursorConfirmation_RunsHalfASecondFromTheClick_AndNotBeforeOrAfter()
        {
            Assert.IsTrue(PointRules.IsConfirming(0f));
            Assert.IsTrue(PointRules.IsConfirming(PointRules.ConfirmSeconds - 0.01f));
            Assert.IsFalse(PointRules.IsConfirming(PointRules.ConfirmSeconds), "over at half a second");
            Assert.IsFalse(PointRules.IsConfirming(-0.1f), "not before the click");
            Assert.IsFalse(PointRules.IsConfirming(float.PositiveInfinity), "no click yet");
        }

        [Test]
        public void TheConfirmationHand_TiltsToItsMaximumInTheMiddle_AndIsUprightAtBothEnds()
        {
            Assert.AreEqual(0f, PointRules.ConfirmTilt(0f), 0.001f);
            Assert.AreEqual(PointRules.ConfirmTiltDegrees, PointRules.ConfirmTilt(PointRules.ConfirmSeconds * 0.5f), 0.001f);
            Assert.AreEqual(0f, PointRules.ConfirmTilt(PointRules.ConfirmSeconds - 0.0001f), 0.01f);
            Assert.AreEqual(0f, PointRules.ConfirmTilt(PointRules.ConfirmSeconds), "upright again once it is over");
            Assert.AreEqual(0f, PointRules.ConfirmTilt(float.PositiveInfinity));
        }

        [Test]
        public void TheConfirmationTilt_RisesThenFallsWithoutOvershoot()
        {
            float previous = 0f;
            float peak = 0f;
            // Integer steps: a summed 0.01 lands the peak sample a hair past the middle, where it would count as falling.
            for (int step = 0; step * 0.01f < PointRules.ConfirmSeconds; step++)
            {
                float t = step * 0.01f;
                float tilt = PointRules.ConfirmTilt(t);
                Assert.GreaterOrEqual(tilt, 0f, "never tilts the other way");
                Assert.LessOrEqual(tilt, PointRules.ConfirmTiltDegrees + 0.001f, "never past its maximum");
                if (t <= PointRules.ConfirmSeconds * 0.5f + 0.001f)
                {
                    Assert.GreaterOrEqual(tilt, previous - 0.001f, "still rising");
                }
                else
                {
                    Assert.LessOrEqual(tilt, previous + 0.001f, "falling back");
                }

                previous = tilt;
                peak = Mathf.Max(peak, tilt);
            }

            Assert.Greater(peak, PointRules.ConfirmTiltDegrees * 0.99f);
        }

        [Test]
        public void SideSign_IsPositiveForTheRightHand()
        {
            Assert.AreEqual(1f, PointRules.SideSign(HandSide.Right));
            Assert.AreEqual(-1f, PointRules.SideSign(HandSide.Left));
        }

        [Test]
        public void CanPoint_NeedsAHand_HelpIntent_AndABodyOnItsFeet()
        {
            Assert.IsTrue(PointRules.CanPoint(true, true, true));
            Assert.IsFalse(PointRules.CanPoint(false, true, true), "no hand selected");
            Assert.IsFalse(PointRules.CanPoint(true, false, true), "Harm intent is combat's");
            Assert.IsFalse(PointRules.CanPoint(true, true, false), "knocked down or Downed");
        }

        [Test]
        public void TheArmRises_OnlyForAHandThatCanAct_WithTheArmFree_AndNoTwoHandedWeapon()
        {
            Assert.IsTrue(PointRules.CanRaiseArm(true, true, false));
            Assert.IsFalse(PointRules.CanRaiseArm(false, true, false), "a hurt arm, getting up or staggered");
            Assert.IsFalse(PointRules.CanRaiseArm(true, false, false), "dragging, reaching, aiming a drop or holding a drag");
            Assert.IsFalse(PointRules.CanRaiseArm(true, true, true), "a rifle takes both hands");
        }

        [Test]
        public void TheServer_TakesAPoint_PastTheRateLimit_InTheStation_FromTheSelectedHand_WhenTheBodyMayPoint()
        {
            Assert.IsTrue(PointRules.ServerAccepts(1f, 1f, true, true, true));
            Assert.IsFalse(PointRules.ServerAccepts(0.9f, 1f, true, true, true), "inside the rate limit");
            Assert.IsFalse(PointRules.ServerAccepts(1f, 1f, false, true, true), "a spot outside the station");
            Assert.IsFalse(PointRules.ServerAccepts(1f, 1f, true, false, true), "not the selected hand");
            Assert.IsFalse(PointRules.ServerAccepts(1f, 1f, true, true, false), "the body may not point");
        }

        [Test]
        public void TheOwner_SendsNoFasterThanTheServerTakes()
        {
            Assert.Greater(PointRules.OwnerRepeatSeconds, PointRules.MinRepeatSeconds,
                "two points bunched by the network would have the second refused after the owner showed it");
        }

        [Test]
        public void APoint_NamesWhatItLandsOn_OnlyWithinRangeOfTheEye_WithTheServersSlack()
        {
            Vector3 eye = new(0f, 1.6f, 0f);
            Vector3 near = eye + (Vector3.forward * PointRules.MaxNameMetres);
            Vector3 justPast = eye + (Vector3.forward * (PointRules.MaxNameMetres + 0.5f));
            Vector3 acrossTheStation = eye + (Vector3.forward * 200f);

            Assert.IsTrue(PointRules.IsInNameRange(eye, near));
            Assert.IsFalse(PointRules.IsInNameRange(eye, justPast), "the owner names nothing past the range");
            Assert.IsTrue(PointRules.IsInNameRange(eye, justPast, PointRules.NameSlackMetres), "the server allows for a body that moved on");
            Assert.IsFalse(PointRules.IsInNameRange(eye, acrossTheStation, PointRules.NameSlackMetres));
        }

        [Test]
        public void APoint_EndsWhenTheBodyMoves_CannotPoint_OrRunsOutOfTime()
        {
            Assert.IsFalse(PointRules.ShouldStop(0f, false, true));
            Assert.IsFalse(PointRules.ShouldStop(PointRules.HoldSeconds - 0.01f, false, true));
            Assert.IsTrue(PointRules.ShouldStop(0.1f, true, true), "moving cancels it");
            Assert.IsTrue(PointRules.ShouldStop(0.1f, false, false), "swapped hands, reached, knocked down");
            Assert.IsTrue(PointRules.ShouldStop(PointRules.HoldSeconds, false, true), "time is up");
        }

        [Test]
        public void Bearing_IsPositiveToTheRight_AndBehindGoesToTheHandsSide()
        {
            Assert.AreEqual(0f, PointRules.Bearing(Vector3.forward, new Vector3(0f, 0f, 4f), Right), 0.01f);
            Assert.AreEqual(90f, PointRules.Bearing(Vector3.forward, new Vector3(4f, 0f, 0f), Right), 0.01f);
            Assert.AreEqual(-90f, PointRules.Bearing(Vector3.forward, new Vector3(-4f, 0f, 0f), Right), 0.01f);
            Assert.AreEqual(PointRules.BehindYaw, PointRules.Bearing(Vector3.forward, new Vector3(0f, 0f, -4f), Right), 0.01f);
            Assert.AreEqual(-PointRules.BehindYaw, PointRules.Bearing(Vector3.forward, new Vector3(0f, 0f, -4f), Left), 0.01f);
            Assert.AreEqual(0f, PointRules.Bearing(Vector3.forward, new Vector3(0.01f, 5f, 0.01f), Right), 0.01f, "straight above or below: no bearing");
        }

        [Test]
        public void TheArm_SwingsSlower_ToASpotBehind_OnEitherSide()
        {
            Assert.AreEqual(PointRules.QuickHz, PointRules.SwingHz(0f), 0.01f);
            Assert.AreEqual(PointRules.BehindHz, PointRules.SwingHz(PointRules.BehindYaw), 0.01f);
            Assert.AreEqual(PointRules.SwingHz(100f), PointRules.SwingHz(-100f), 0.01f);
        }

        [Test]
        public void UpperBody_TurnsPartOfTheWay_AndTheHeadTakesWhatIsLeft()
        {
            Assert.AreEqual(0f, PointRules.TorsoTwist(0f), 0.001f);
            Assert.AreEqual(20f, PointRules.TorsoTwist(20f / PointRules.TorsoShare), 0.001f);
            Assert.AreEqual(PointRules.MaxTorsoTwist, PointRules.TorsoTwist(170f), 0.001f);
            Assert.AreEqual(-PointRules.MaxTorsoTwist, PointRules.TorsoTwist(-170f), 0.001f);

            float twist = PointRules.TorsoTwist(60f);
            Assert.AreEqual((60f - twist) * PointRules.HeadShare, PointRules.HeadTurn(60f, twist), 0.001f);
            Assert.AreEqual(PointRules.MaxHeadTurn, PointRules.HeadTurn(140f, PointRules.MaxTorsoTwist), 0.001f);
        }

        [Test]
        public void HeadTips_UpForAHighSpot_DownForALowOne_AndNoFurtherThanItGoes()
        {
            Assert.Less(PointRules.HeadPitch(30f), 0f, "positive tips the head down, so up is negative");
            Assert.Greater(PointRules.HeadPitch(-30f), 0f);
            Assert.AreEqual(-PointRules.MaxHeadPitch, PointRules.HeadPitch(90f), 0.001f);
            Assert.AreEqual(PointRules.MaxHeadPitch, PointRules.HeadPitch(-90f), 0.001f);
        }

        [Test]
        public void Arm_PointsStraightAtASpotAhead()
        {
            Vector3 direction = PointRules.ArmDirection(new Vector3(0f, 0f, 5f), Vector3.forward, Right);

            Assert.Greater(Vector3.Dot(direction, Vector3.forward), 0.999f);
        }

        [Test]
        public void Arm_FollowsTheSpotsHeight()
        {
            Vector3 spot = new(0f, -2f, 3f);
            Vector3 direction = PointRules.ArmDirection(spot, Vector3.forward, Right);

            Assert.Greater(Vector3.Dot(direction, spot.normalized), 0.999f, "inside the limits it goes where the spot is");
        }

        [Test]
        public void Arm_GoesOutToItsOwnSide()
        {
            Vector3 right = PointRules.ArmDirection(new Vector3(5f, 0f, 0f), Vector3.forward, Right);
            Vector3 left = PointRules.ArmDirection(new Vector3(-5f, 0f, 0f), Vector3.forward, Left);

            Assert.Greater(Vector3.Dot(right, Vector3.right), 0.999f);
            Assert.Greater(Vector3.Dot(left, Vector3.left), 0.999f);
        }

        [Test]
        public void Arm_AcrossTheBodyStopsAtItsLimit()
        {
            // A spot straight to the left of the right hand is 90 degrees across; the arm gets only as far as MaxAcross.
            Vector3 direction = PointRules.ArmDirection(new Vector3(-5f, 0f, 0f), Vector3.forward, Right);

            Assert.AreEqual(-PointRules.MaxAcross, Vector3.SignedAngle(Vector3.forward, direction, Vector3.up), 0.01f);
        }

        [Test]
        public void Arm_BehindGoesOutAndRoundOnTheHandsSide_NeverFlipsAcross()
        {
            Vector3 behind = new(0f, 0f, -5f);
            Vector3 right = PointRules.ArmDirection(behind, Vector3.forward, Right);
            Vector3 left = PointRules.ArmDirection(behind, Vector3.forward, Left);

            Assert.AreEqual(PointRules.MaxOut, Vector3.SignedAngle(Vector3.forward, right, Vector3.up), 0.01f);
            Assert.AreEqual(-PointRules.MaxOut, Vector3.SignedAngle(Vector3.forward, left, Vector3.up), 0.01f);
            // Just either side of straight back, the same hand keeps to its own side.
            Vector3 slightlyLeft = PointRules.ArmDirection(new Vector3(-0.3f, 0f, -5f), Vector3.forward, Right);
            Vector3 slightlyRight = PointRules.ArmDirection(new Vector3(0.3f, 0f, -5f), Vector3.forward, Right);
            Assert.AreEqual(Vector3.SignedAngle(Vector3.forward, slightlyLeft, Vector3.up),
                Vector3.SignedAngle(Vector3.forward, slightlyRight, Vector3.up), 0.01f);
        }

        [Test]
        public void Arm_PitchStopsAtItsLimits()
        {
            Vector3 up = PointRules.ArmDirection(new Vector3(0f, 9f, 0.01f), Vector3.forward, Right);
            Vector3 down = PointRules.ArmDirection(new Vector3(0f, -9f, 0.01f), Vector3.forward, Right);

            Assert.AreEqual(PointRules.MaxUp, Mathf.Asin(up.y) * Mathf.Rad2Deg, 0.01f);
            Assert.AreEqual(-PointRules.MaxDown, Mathf.Asin(down.y) * Mathf.Rad2Deg, 0.01f);
        }

        [Test]
        public void Arm_Direction_IsAlwaysAUnitVector_WhateverTheSpot()
        {
            Vector3[] spots =
            {
                Vector3.zero, new Vector3(0f, 0f, 0.001f), new Vector3(3f, 2f, -4f), new Vector3(-7f, -1f, 0f), new Vector3(0f, 5f, 0f),
            };
            foreach (Vector3 spot in spots)
            {
                foreach (float side in new[] { Left, Right })
                {
                    Vector3 direction = PointRules.ArmDirection(spot, Vector3.forward, side);
                    Assert.AreEqual(1f, direction.magnitude, 0.001f, $"spot {spot}, side {side}");
                    Assert.IsFalse(float.IsNaN(direction.x + direction.y + direction.z), $"spot {spot}, side {side}");
                }
            }
        }

        [Test]
        public void Arm_FollowsTheChestsFacing()
        {
            // The chest has turned 90 degrees to the right: a spot to the right is now straight ahead of it.
            Vector3 direction = PointRules.ArmDirection(new Vector3(5f, 0f, 0f), Vector3.right, Right);

            Assert.Greater(Vector3.Dot(direction, Vector3.right), 0.999f);
        }

        [Test]
        public void Fingers_TheIndexIsLeftStraight_TheOthersCurlMostAtTheMiddleJoint()
        {
            for (int joint = 0; joint < PointRules.Joints; joint++)
            {
                Assert.AreEqual(0f, PointRules.Curl(PointRules.Index, joint), "the index points");
                Assert.Greater(PointRules.Curl(PointRules.Middle, joint), PointRules.Curl(PointRules.Thumb, joint), "a curled finger bends more than the tucked thumb");
                Assert.GreaterOrEqual(PointRules.Curl(PointRules.Ring, joint), PointRules.Curl(PointRules.Middle, joint));
                Assert.GreaterOrEqual(PointRules.Curl(PointRules.Little, joint), PointRules.Curl(PointRules.Ring, joint));
            }

            Assert.Greater(PointRules.Curl(PointRules.Middle, 1), PointRules.Curl(PointRules.Middle, 0));
            Assert.Greater(PointRules.Curl(PointRules.Middle, 1), PointRules.Curl(PointRules.Middle, 2));
        }

        [Test]
        public void Curl_OfAnUnknownJoint_IsNothing()
        {
            Assert.AreEqual(0f, PointRules.Curl(-1, 0));
            Assert.AreEqual(0f, PointRules.Curl(PointRules.Fingers, 0));
            Assert.AreEqual(0f, PointRules.Curl(PointRules.Middle, -1));
            Assert.AreEqual(0f, PointRules.Curl(PointRules.Middle, PointRules.Joints));
        }
    }
}
