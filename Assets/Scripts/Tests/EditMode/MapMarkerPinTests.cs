using NUnit.Framework;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Which click takes a spawn marker's pin and which the tile behind it.</summary>
    public class MapMarkerPinTests : EditModeTest
    {
        private static readonly Vector3 Pin = new(10f, 0f, 10f);

        private static Ray Through(Vector3 point)
        {
            Vector3 camera = new(10f, 12f, 2f);
            return new Ray(camera, point - camera);
        }

        [TestCase(0f, 0.2f, 0f, true)]
        [TestCase(0f, 1.1f, 0f, true)]
        [TestCase(0f, 1.6f, 0f, true)]
        [TestCase(0.2f, 1.1f, 0f, true)]
        [TestCase(0.5f, 1.1f, 0f, false)]
        [TestCase(0f, 2.6f, 0f, false)]
        [TestCase(0f, 0f, -1f, false)]
        public void AClick_TakesThePin_WhereItIsDrawn(float x, float y, float z, bool isHit) =>
            Assert.AreEqual(isHit, MapMarkerPin.IsHit(Through(Pin + new Vector3(x, y, z)), Pin, out _));

        [Test]
        public void FromStraightAbove_AndBehindTheCamera()
        {
            Assert.IsTrue(MapMarkerPin.IsHit(new Ray(Pin + (Vector3.up * 20f), Vector3.down), Pin, out float distance));
            Assert.That(distance, Is.InRange(18f, 20f));
            Assert.IsFalse(MapMarkerPin.IsHit(new Ray(Pin + new Vector3(0f, 1f, 5f), Vector3.forward), Pin, out _));
        }
    }
}
