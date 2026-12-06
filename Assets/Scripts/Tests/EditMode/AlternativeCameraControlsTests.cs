using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>
    /// The alternative camera controls: off until the player turns them on, and a zoom tilt that is nothing zoomed out,
    /// 15 % of the view angle zoomed in, and never takes the view under the lowest angle the camera shows. The look-ahead
    /// past the head follows the same zoom and keeps to the same floor.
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

        // Close zoom: the camera sits 1.18^3 = 1.64 m from the head at 51 degrees (60 degrees less the full tilt).
        private const float CloseRadius = 1.64f;
        private const float CloseAngle = 51f;

        [Test]
        public void ZoomedOutLooksStraightAtTheHead()
        {
            Assert.That(AlternativeCameraControls.ZoomLookAhead(60f, 12f, Far, Near, Far, MinAngle), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ZoomedInLooksPastTheHead()
        {
            float ahead = AlternativeCameraControls.ZoomLookAhead(CloseAngle, CloseRadius, Near, Near, Far, MinAngle);

            Assert.That(ahead, Is.EqualTo(AlternativeCameraControls.ZoomLookAheadMeters).Within(1e-4f));
            Assert.That(ahead, Is.GreaterThan(0f));
        }

        [Test]
        public void HalfwayLooksHalfAsFarAhead()
        {
            // A long radius, so the lowest-angle floor is not what limits it.
            float ahead = AlternativeCameraControls.ZoomLookAhead(60f, 6f, 9f, Near, Far, MinAngle);

            Assert.That(ahead, Is.EqualTo(AlternativeCameraControls.ZoomLookAheadMeters / 2f).Within(1e-4f));
        }

        [TestCase(1f, TestName = "Closer than the zoom limit counts as fully zoomed in")]
        [TestCase(20f, TestName = "Farther than the zoom limit counts as fully zoomed out")]
        public void LookAheadDistancesPastTheZoomLimitsAreClamped(float distance)
        {
            float expected = distance < Near ? AlternativeCameraControls.ZoomLookAheadMeters : 0f;

            Assert.That(AlternativeCameraControls.ZoomLookAhead(CloseAngle, 12f, distance, Near, Far, MinAngle),
                Is.EqualTo(expected).Within(1e-4f));
        }

        [TestCase(30f, TestName = "A view already at the lowest angle does not look ahead")]
        [TestCase(34f)]
        [TestCase(40f)]
        [TestCase(45f)]
        public void LookingAheadNeverPointsTheViewUnderTheLowestAngle(float angle)
        {
            float ahead = AlternativeCameraControls.ZoomLookAhead(angle, CloseRadius, Near, Near, Far, MinAngle);
            float back = AlternativeCameraControls.ZoomBack(angle, CloseRadius, Near, Near, Far, MinAngle);

            // The camera slides back and looks ahead: both lengthen the line from the camera to the point it looks at.
            float height = CloseRadius * Mathf.Sin(angle * Mathf.Deg2Rad);
            float behind = CloseRadius * Mathf.Cos(angle * Mathf.Deg2Rad);
            float pitch = Mathf.Atan2(height, behind + back + ahead) * Mathf.Rad2Deg;

            Assert.That(ahead, Is.GreaterThanOrEqualTo(0f));
            Assert.That(back, Is.GreaterThanOrEqualTo(0f));
            Assert.That(pitch, Is.GreaterThanOrEqualTo(MinAngle - 1e-3f), "the look direction stays at or above the floor angle");
        }

        [Test]
        public void ALowViewLooksLessFarAheadThanAHighOne()
        {
            float low = AlternativeCameraControls.ZoomLookAhead(36f, CloseRadius, Near, Near, Far, MinAngle);
            float high = AlternativeCameraControls.ZoomLookAhead(CloseAngle, CloseRadius, Near, Near, Far, MinAngle);

            Assert.That(low, Is.LessThan(high));
        }

        [Test]
        public void ADegenerateZoomRangeLooksNowhereAhead()
        {
            Assert.That(AlternativeCameraControls.ZoomLookAhead(CloseAngle, CloseRadius, 5f, 5f, 5f, MinAngle), Is.EqualTo(0f));
        }

        [Test]
        public void ZoomedOutStaysOnItsOrbit()
        {
            Assert.That(AlternativeCameraControls.ZoomBack(60f, 12f, Far, Near, Far, MinAngle), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void ZoomedInSlidesBack()
        {
            float back = AlternativeCameraControls.ZoomBack(CloseAngle, CloseRadius, Near, Near, Far, MinAngle);

            Assert.That(back, Is.EqualTo(AlternativeCameraControls.ZoomBackMeters).Within(1e-4f));
            Assert.That(back, Is.GreaterThan(0f));
        }

        [Test]
        public void HalfwaySlidesHalfAsFarBack()
        {
            float back = AlternativeCameraControls.ZoomBack(60f, 6f, 9f, Near, Far, MinAngle);

            Assert.That(back, Is.EqualTo(AlternativeCameraControls.ZoomBackMeters / 2f).Within(1e-4f));
        }

        [TestCase(1f, TestName = "Back: closer than the zoom limit counts as fully zoomed in")]
        [TestCase(20f, TestName = "Back: farther than the zoom limit counts as fully zoomed out")]
        public void BackDistancesPastTheZoomLimitsAreClamped(float distance)
        {
            float expected = distance < Near ? AlternativeCameraControls.ZoomBackMeters : 0f;

            Assert.That(AlternativeCameraControls.ZoomBack(CloseAngle, 12f, distance, Near, Far, MinAngle), Is.EqualTo(expected).Within(1e-4f));
        }

        [Test]
        public void WhenTheFloorBindsBackAndLookAheadShrinkTogether()
        {
            // 36 degrees leaves little room, so both are cut; they keep the ratio of their full sizes.
            float ahead = AlternativeCameraControls.ZoomLookAhead(36f, CloseRadius, Near, Near, Far, MinAngle);
            float back = AlternativeCameraControls.ZoomBack(36f, CloseRadius, Near, Near, Far, MinAngle);

            Assert.That(ahead, Is.LessThan(AlternativeCameraControls.ZoomLookAheadMeters));
            Assert.That(back, Is.LessThan(AlternativeCameraControls.ZoomBackMeters));
            Assert.That(ahead / back, Is.EqualTo(AlternativeCameraControls.ZoomLookAheadMeters / AlternativeCameraControls.ZoomBackMeters).Within(1e-3f));
        }

        [Test]
        public void ADegenerateZoomRangeSlidesNowhere()
        {
            Assert.That(AlternativeCameraControls.ZoomBack(CloseAngle, CloseRadius, 5f, 5f, 5f, MinAngle), Is.EqualTo(0f));
        }
    }
}
