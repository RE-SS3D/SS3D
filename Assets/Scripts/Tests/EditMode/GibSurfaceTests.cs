using NUnit.Framework;
using SS3D.Systems.Health;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// <see cref="GibSurface.BoxEntry"/>: where a ray back into a thing enters its drawn mesh's box, so what a gib leaves
    /// on a wall sits on the wall as drawn (a collider is the whole 1 m tile, the face is drawn 0.22 m from its middle).
    /// </summary>
    public class GibSurfaceTests
    {
        // A wall drawn 0.442 m thick and 1 m long, in a 1 m tile: the collider's face is at x = 0.5, the drawn one at 0.221.
        private static readonly Bounds Wall = new(new Vector3(0f, 1.2f, 0f), new Vector3(0.442f, 2.4f, 1f));

        [Test]
        public void ARayBackFromTheColliderFaceEntersTheDrawnFace()
        {
            bool hit = GibSurface.BoxEntry(new Vector3(0.52f, 1f, 0.1f), Vector3.left, Matrix4x4.identity, Wall, out float entry);

            Assert.IsTrue(hit);
            Assert.AreEqual(0.52f - 0.221f, entry, 1e-4f);
        }

        [Test]
        public void ARayStartingInsideTheBoxEntersAtOnce()
        {
            bool hit = GibSurface.BoxEntry(new Vector3(0.1f, 1f, 0f), Vector3.left, Matrix4x4.identity, Wall, out float entry);

            Assert.IsTrue(hit);
            Assert.AreEqual(0f, entry);
        }

        [Test]
        public void ARayPastTheBoxMissesIt()
        {
            Assert.IsFalse(GibSurface.BoxEntry(new Vector3(0.52f, 1f, 0.9f), Vector3.left, Matrix4x4.identity, Wall, out _));
            Assert.IsFalse(GibSurface.BoxEntry(new Vector3(0.52f, 1f, 0f), Vector3.right, Matrix4x4.identity, Wall, out _));
        }

        [Test]
        public void ATurnedMovedAndScaledBoxIsLookedAtInItsOwnSpace()
        {
            // The wall turned a quarter about up, moved a metre along z and squashed to 0.8 of its height: its face
            // that looked along +x now looks along -z, 0.221 from where it stands.
            Matrix4x4 placed = Matrix4x4.TRS(new Vector3(0f, 0f, 1f), Quaternion.Euler(0f, 90f, 0f), new Vector3(1f, 0.8f, 1f));

            bool hit = GibSurface.BoxEntry(new Vector3(0.1f, 1f, 1.52f), Vector3.back, placed.inverse, Wall, out float entry);

            Assert.IsTrue(hit);
            Assert.AreEqual(1.52f - (1f + 0.221f), entry, 1e-3f);
        }
    }
}
