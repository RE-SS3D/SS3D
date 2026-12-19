using NUnit.Framework;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// What is thrown only as a look (gib blood drops and chunks) is traced with rays that ignore the ceiling collider, so
    /// <see cref="StationBounds.UnderWallTops"/> keeps its flight under the lowest wall top (2 m dual-grid walls, under the ceiling): nothing it launches lands in the next room.
    /// </summary>
    public sealed class StationCeilingFlightTests
    {
        private static readonly Vector3 Gravity = new(0f, -9.81f, 0f);

        [Test]
        public void SteepThrow_PeaksUnderTheCeiling()
        {
            Vector3 from = new(0f, 1.2f, 0f);
            Vector3 capped = StationBounds.UnderWallTops(from, new Vector3(3f, 11f, -2f), Gravity);

            float peak = from.y + (capped.y * capped.y / (2f * -Gravity.y));
            Assert.That(peak, Is.LessThanOrEqualTo(StationBounds.LowWallTop - 0.1f + 1e-3f));
            Assert.That(capped.y, Is.GreaterThan(0f), "it still goes up, just not over the walls");
            Assert.AreEqual(3f, capped.x, 1e-5f, "sideways is left alone");
            Assert.AreEqual(-2f, capped.z, 1e-5f);
        }

        [Test]
        public void GentleThrowAndFall_AreUnchanged()
        {
            Vector3 from = new(0f, 1f, 0f);
            Vector3 gentle = new(1f, 2f, 1f);
            Vector3 falling = new(1f, -5f, 1f);

            Assert.AreEqual(gentle, StationBounds.UnderWallTops(from, gentle, Gravity));
            Assert.AreEqual(falling, StationBounds.UnderWallTops(from, falling, Gravity));
        }

        [Test]
        public void StartOverTheWalls_IsBroughtDownUnderTheirTops()
        {
            Vector3 over = StationBounds.BelowWallTops(new Vector3(1f, 2.3f, -1f));
            Vector3 under = new(1f, 1.2f, -1f);

            Assert.AreEqual(StationBounds.LowWallTop - 0.1f, over.y, 1e-5f);
            Assert.AreEqual(1f, over.x, 1e-5f);
            Assert.AreEqual(under, StationBounds.BelowWallTops(under), "a start under the walls stays put");
        }

        [Test]
        public void StartingAtTheCeiling_GoesNoHigher()
        {
            Vector3 capped = StationBounds.UnderWallTops(new Vector3(0f, 2.6f, 0f), new Vector3(2f, 4f, 0f), Gravity);

            Assert.AreEqual(0f, capped.y);
            Assert.AreEqual(2f, capped.x, 1e-5f);
        }
    }
}
