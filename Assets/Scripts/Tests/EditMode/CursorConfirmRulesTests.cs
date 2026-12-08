using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The cursor's confirmations (owner's request 2026-12-08: a pickup shakes the closed hand for a moment, quick but
    /// felt): which click gets which, and how the shake and the press move.
    /// </summary>
    public sealed class CursorConfirmRulesTests
    {
        [TestCase("Pickup", CursorConfirm.Grab)]
        [TestCase("Drag", CursorConfirm.Grab)]
        [TestCase("TakeFirst:Backpack", CursorConfirm.Grab)]
        [TestCase("Drop", CursorConfirm.Place)]
        [TestCase("Store:Locker", CursorConfirm.Place)]
        [TestCase("Dispose", CursorConfirm.Place)]
        [TestCase("Open", CursorConfirm.None)]
        [TestCase("", CursorConfirm.None)]
        [TestCase(null, CursorConfirm.None)]
        public void AClickConfirmsWhatItDoesToTheItem(string genericName, CursorConfirm expected)
        {
            Assert.AreEqual(expected, CursorConfirmRules.ForInteraction(genericName));
        }

        [Test]
        public void AClickThatOperatesSomethingConfirmsAsAUseWhateverItsName()
        {
            Assert.AreEqual(CursorConfirm.Use, CursorConfirmRules.ForInteraction(new CursorTestUseInteraction("Pickup")));
        }

        [Test]
        public void AClickThatStartsToolWorkConfirmsAsToolWorkWhateverItsName()
        {
            Assert.AreEqual(CursorConfirm.Tool, CursorConfirmRules.ForInteraction(new CursorTestToolInteraction("Drop")));
        }

        [TestCase("Pickup", CursorConfirm.Grab)]
        [TestCase("Store:Locker", CursorConfirm.Place)]
        [TestCase("OpenAirlock", CursorConfirm.None)]
        public void AnyOtherClickConfirmsByItsName(string genericName, CursorConfirm expected)
        {
            Assert.AreEqual(expected, CursorConfirmRules.ForInteraction(new CursorTestInteraction(genericName)));
        }

        [Test]
        public void NoInteractionConfirmsNothing()
        {
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.ForInteraction((IInteraction)null));
        }

        [Test]
        public void TheEmptyPoseIsTheUntouchedIcon()
        {
            CursorConfirmPose pose = default;
            Assert.AreEqual(CursorConfirm.None, pose.Kind);
            Assert.AreEqual(0f, pose.TiltDegrees);
            Assert.AreEqual(0, pose.PressPixels);
        }

        [TestCase(CursorConfirm.Grab)]
        [TestCase(CursorConfirm.Release)]
        [TestCase(CursorConfirm.Tool)]
        public void TheHandsShakeBothWaysWithinTheirSwingAndSettleUpright(CursorConfirm kind)
        {
            float max = float.NegativeInfinity;
            float min = float.PositiveInfinity;
            for (int i = 0; i < 300; i++)
            {
                CursorConfirmPose pose = CursorConfirmRules.Pose(kind, CursorConfirmRules.ShakeSeconds * i / 300f);
                Assert.AreEqual(kind, pose.Kind);
                Assert.AreEqual(0, pose.PressPixels, "a hand shakes and the wrench twists, neither presses");
                max = UnityEngine.Mathf.Max(max, pose.TiltDegrees);
                min = UnityEngine.Mathf.Min(min, pose.TiltDegrees);
            }

            Assert.Greater(max, CursorConfirmRules.ShakeDegrees * 0.5f);
            Assert.Less(min, -CursorConfirmRules.ShakeDegrees * 0.3f);
            Assert.LessOrEqual(max, CursorConfirmRules.ShakeDegrees);
            Assert.GreaterOrEqual(min, -CursorConfirmRules.ShakeDegrees);
            Assert.AreEqual(0f, CursorConfirmRules.Pose(kind, 0f).TiltDegrees, 0.001f);
            Assert.AreEqual(0f, CursorConfirmRules.Pose(kind, CursorConfirmRules.ShakeSeconds * 0.999f).TiltDegrees, 0.01f);
        }

        [TestCase(CursorConfirm.Place)]
        [TestCase(CursorConfirm.Use)]
        public void ThePressGoesInQuicklyAndEasesBackWithoutOvershoot(CursorConfirm kind)
        {
            float pressIn = CursorConfirmRules.PressSeconds * CursorConfirmRules.PressInShare;
            Assert.AreEqual(0f, CursorConfirmRules.Pose(kind, 0f).Press, 0.001f);
            Assert.AreEqual(1f, CursorConfirmRules.Pose(kind, pressIn).Press, 0.001f);
            Assert.AreEqual(CursorConfirmRules.PressPixels, CursorConfirmRules.Pose(kind, pressIn).PressPixels);
            Assert.AreEqual(0f, CursorConfirmRules.Pose(kind, CursorConfirmRules.PressSeconds * 0.999f).Press, 0.001f);
            for (int i = 0; i < 300; i++)
            {
                CursorConfirmPose pose = CursorConfirmRules.Pose(kind, CursorConfirmRules.PressSeconds * i / 300f);
                Assert.AreEqual(kind, pose.Kind);
                Assert.AreEqual(0f, pose.TiltDegrees, "a press does not turn");
                Assert.GreaterOrEqual(pose.Press, 0f, "no rebound past full size");
                Assert.LessOrEqual(pose.Press, 1.0001f);
            }
        }

        [Test]
        public void APointTiltsAsItAlwaysHas()
        {
            for (int i = 0; i < 10; i++)
            {
                float seconds = PointRules.ConfirmSeconds * i / 10f;
                Assert.AreEqual(PointRules.ConfirmTilt(seconds), CursorConfirmRules.Pose(CursorConfirm.Point, seconds).TiltDegrees, 0.0001f);
            }
        }

        [TestCase(CursorConfirm.Grab)]
        [TestCase(CursorConfirm.Release)]
        [TestCase(CursorConfirm.Place)]
        [TestCase(CursorConfirm.Point)]
        [TestCase(CursorConfirm.Use)]
        [TestCase(CursorConfirm.Tool)]
        public void AConfirmationShowsOnlyForItsOwnTime(CursorConfirm kind)
        {
            float seconds = CursorConfirmRules.Seconds(kind);
            Assert.Greater(seconds, 0f);
            Assert.AreEqual(kind, CursorConfirmRules.Pose(kind, seconds * 0.5f).Kind);
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.Pose(kind, seconds).Kind);
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.Pose(kind, -0.01f).Kind, "a time from before it began is none");
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.Pose(kind, float.PositiveInfinity).Kind);
        }

        [Test]
        public void NothingToConfirmIsNeverShown()
        {
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.Pose(CursorConfirm.None, 0.01f).Kind);
        }

        [Test]
        public void TheNewerOfTwoConfirmationsWins()
        {
            Assert.AreEqual(CursorConfirm.Grab, CursorConfirmRules.Newest(CursorConfirm.Grab, 0.05f, CursorConfirm.Point, 0.2f).Kind);
            Assert.AreEqual(CursorConfirm.Point, CursorConfirmRules.Newest(CursorConfirm.Grab, 0.2f, CursorConfirm.Point, 0.05f).Kind);
        }

        [Test]
        public void AnOlderConfirmationStillShowsWhenTheNewerIsNone()
        {
            Assert.AreEqual(CursorConfirm.Point, CursorConfirmRules.Newest(CursorConfirm.None, 0f, CursorConfirm.Point, 0.2f).Kind);
            Assert.AreEqual(CursorConfirm.Grab, CursorConfirmRules.Newest(CursorConfirm.Grab, 0.1f, CursorConfirm.Point, float.PositiveInfinity).Kind);
            Assert.AreEqual(CursorConfirm.None, CursorConfirmRules.Newest(CursorConfirm.Grab, 5f, CursorConfirm.Point, float.PositiveInfinity).Kind);
        }
    }
}
