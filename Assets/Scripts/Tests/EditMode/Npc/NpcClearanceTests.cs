using NUnit.Framework;
using SS3D.Systems.Npc;
using UnityEngine;

namespace EditorTests.Npc
{
    public class NpcClearanceTests
    {
        private const float Radius = 0.4f;

        [Test]
        public void FlyingAtAWall_NeverGetsItsMiddlePastTheFace_AndSlidesAlongIt()
        {
            Vector3 position = Vector3.zero;
            for (int i = 0; i < 100; i++)
            {
                position = NpcClearance.Keep(position + new Vector3(0.1f, 0f, 0.05f), Vector3.right, Radius, 0.03f, cell => cell.x < 1);
                Assert.LessOrEqual(position.x, 0.5f - Radius + 0.001f, "Its middle stays a body radius off the wall");
            }

            Assert.Greater(position.z, 4f, "The wall doesn't hold it");
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void NoseAndTail_EaseOutOfAWall(float facing)
        {
            Vector3 position = new(0.1f * facing, 0f, 0f);
            Vector3 forward = Vector3.right;
            for (int i = 0; i < 60; i++)
            {
                position = NpcClearance.Keep(position, forward, Radius, 0.03f, cell => cell.x != (int)facing);
            }

            float nose = position.x + 0.3f + 0.2f;
            float tail = position.x - 0.5f - 0.15f;
            Assert.IsTrue(facing > 0f ? nose <= 0.501f : tail >= -0.501f, $"nose {nose}, tail {tail}");
        }

        [Test]
        public void AOneTileCorridor_LetsItThrough()
        {
            Vector3 position = Vector3.zero;
            for (int i = 0; i < 100; i++)
            {
                position = NpcClearance.Keep(position + (Vector3.forward * 0.1f), Vector3.forward, Radius, 0.03f, cell => cell.x == 0);
            }

            Assert.AreEqual(10f, position.z, 0.01f);
            Assert.AreEqual(0f, position.x, 0.01f);
        }

        [Test]
        public void ADoorShutOnIt_DoesntThrowItOut()
        {
            Vector3 at = new(0.1f, 1.1f, 0f);
            Assert.AreEqual(at, NpcClearance.Keep(at, Vector3.forward, Radius, 0.03f, cell => cell != Vector2Int.zero));
        }
    }
}
