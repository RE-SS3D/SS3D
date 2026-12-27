using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Smoking;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>A smoke's mesh burning down (<see cref="BurningMesh"/>), on a body 10 cm long that widens to its lit end.</summary>
    public sealed class BurningMeshTests
    {
        private const float Tip = 0.02f;

        // Four rings of two vertices: the mouth end, the middle, where the ash sits, and the lit end.
        private static readonly Vector3[] Whole =
        {
            new(0.004f, 0f, 0f), new(-0.004f, 0f, 0f),
            new(0.006f, 0f, 0.04f), new(-0.006f, 0f, 0.04f),
            new(0.008f, 0f, 0.08f), new(-0.008f, 0f, 0.08f),
            new(0.008f, 0f, 0.1f), new(-0.008f, 0f, 0.1f),
        };

        [Test]
        public void AWholeOneKeepsItsShape()
        {
            BurningMesh mesh = new(Whole, Tip);
            Vector3[] shaped = mesh.Shape(mesh.Front);
            for (int i = 0; i < Whole.Length; i++)
            {
                Assert.AreEqual(0f, Vector3.Distance(Whole[i], shaped[i]), 1e-5f);
            }
        }

        [TestCase(0.09f)]
        [TestCase(0.05f)]
        [TestCase(0.03f)]
        public void ItEndsWhereItHasBurntTo(float front)
        {
            BurningMesh mesh = new(Whole, Tip);
            Vector3[] shaped = mesh.Shape(front);

            Assert.AreEqual(front, shaped.Max(vertex => vertex.z), 1e-5f);
            Assert.AreEqual(0f, shaped.Min(vertex => vertex.z), 1e-5f, "The mouth end stays put.");
            Assert.AreEqual(Tip, shaped[6].z - shaped[4].z, 1e-5f, "The ash keeps its length.");
        }

        [Test]
        public void TheAshIsAsWideAsTheSmokeIsThere()
        {
            BurningMesh mesh = new(Whole, Tip);
            Vector3[] shaped = mesh.Shape(0.06f);

            Assert.AreEqual(0.006f, shaped[4].x, 1e-4f);
            Assert.AreEqual(0.006f, shaped[6].x, 1e-4f);
        }

        [Test]
        public void NothingStandsOutPastTheAsh()
        {
            BurningMesh mesh = new(Whole, Tip);
            Vector3[] shaped = mesh.Shape(0.04f);

            Assert.AreEqual(0.02f, shaped[2].z, 1e-5f, "The middle is burnt away.");
            Assert.LessOrEqual(Mathf.Abs(shaped[2].x), mesh.RadiusAt(0.02f) + 1e-5f);
        }

        [Test]
        public void ItNeverBurnsPastItsOwnAsh()
        {
            BurningMesh mesh = new(Whole, Tip);
            Assert.AreEqual(Tip, mesh.Shape(-1f).Max(vertex => vertex.z), 1e-5f);
        }
    }
}
