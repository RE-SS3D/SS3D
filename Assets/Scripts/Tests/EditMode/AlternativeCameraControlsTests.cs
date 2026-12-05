using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Screens;

namespace SS3D.Tests
{
    /// <summary>
    /// The alternative camera controls: off until the player turns them on, and a zoom tilt that is nothing zoomed out,
    /// 15 % of the view angle zoomed in, and never takes the view under the lowest angle the camera shows.
    /// </summary>
    public class AlternativeCameraControlsTests
    {
        private const float Near = 3f;
        private const float Far = 15f;
        private const float MinAngle = 30f;

        [SetUp]
        [TearDown]
        public void TurnOff() => AlternativeCameraControls.SetEnabled(false);

        [Test]
        public void OffUntilThePlayerTurnsItOn()
        {
            Assert.That(AlternativeCameraControls.Enabled, Is.False);
        }

        [Test]
        public void ChangedFiresOncePerFlipWithTheNewValue()
        {
            List<bool> seen = new();
            void Record(bool on) => seen.Add(on);
            AlternativeCameraControls.Changed += Record;
            try
            {
                AlternativeCameraControls.SetEnabled(true);
                AlternativeCameraControls.SetEnabled(true);
                AlternativeCameraControls.SetEnabled(false);
            }
            finally
            {
                AlternativeCameraControls.Changed -= Record;
            }

            Assert.That(seen, Is.EqualTo(new[] { true, false }), "setting the same value again is not a change");
        }

        [Test]
        public void ZoomedOutAddsNothing()
        {
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(60f, Far, Near, Far, MinAngle), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ZoomedInLowersTheViewByFifteenPercentOfTheAngle()
        {
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(60f, Near, Near, Far, MinAngle), Is.EqualTo(-9f).Within(1e-4f));
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(80f, Near, Near, Far, MinAngle), Is.EqualTo(-12f).Within(1e-4f));
        }

        [Test]
        public void HalfwayIsHalfTheTilt()
        {
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(60f, 9f, Near, Far, MinAngle), Is.EqualTo(-4.5f).Within(1e-4f));
        }

        [TestCase(1f, -9f, TestName = "Closer than the zoom limit counts as fully zoomed in")]
        [TestCase(20f, 0f, TestName = "Farther than the zoom limit counts as fully zoomed out")]
        public void DistancesPastTheZoomLimitsAreClamped(float distance, float expected)
        {
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(60f, distance, Near, Far, MinAngle), Is.EqualTo(expected).Within(1e-4f));
        }

        [TestCase(32f, -2f, TestName = "A low view stops at the lowest angle")]
        [TestCase(30f, 0f, TestName = "A view already at the lowest angle does not tilt")]
        public void TheViewNeverGoesUnderTheLowestAngle(float angle, float expected)
        {
            float tilt = AlternativeCameraControls.ZoomTiltDegrees(angle, Near, Near, Far, MinAngle);

            Assert.That(tilt, Is.EqualTo(expected).Within(1e-4f));
            Assert.That(angle + tilt, Is.GreaterThanOrEqualTo(MinAngle));
        }

        [Test]
        public void ADegenerateZoomRangeAddsNothing()
        {
            Assert.That(AlternativeCameraControls.ZoomTiltDegrees(60f, 5f, 5f, 5f, MinAngle), Is.EqualTo(0f));
        }
    }
}
