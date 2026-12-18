using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Tests
{
    /// <summary>
    /// The alternative camera controls: the flag's change event, and a look-ahead past the head that is nothing zoomed out,
    /// grows as the view zooms in, and never takes the view under the lowest angle the camera shows. The player's default
    /// is <c>PlayerSettingsStoreTests</c>'s.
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

        // Close zoom: the camera sits 1.18^3 = 1.64 m from the head at about 52 degrees (70.3 less the full zoom drop).
        private const float CloseRadius = 1.64f;
        private const float CloseAngle = 52f;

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

            // Looking ahead lengthens the line from the camera to the point it looks at, over the floor.
            float height = CloseRadius * Mathf.Sin(angle * Mathf.Deg2Rad);
            float behind = CloseRadius * Mathf.Cos(angle * Mathf.Deg2Rad);
            float pitch = Mathf.Atan2(height, behind + ahead) * Mathf.Rad2Deg;

            Assert.That(ahead, Is.GreaterThanOrEqualTo(0f));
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
    }
}
