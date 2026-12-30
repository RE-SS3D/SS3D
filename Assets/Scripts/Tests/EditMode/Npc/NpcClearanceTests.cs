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

        /// <summary>A rat under a player's control runs 0.167 m a tick on a body 0.15 m round, and ran through every wall (playtest 2026-12).</summary>
        [TestCase(1f, 0f)]
        [TestCase(-1f, 0f)]
        [TestCase(0f, 1f)]
        [TestCase(1f, 1f, Description = "into the corner of a room")]
        public void AStepLongerThanItsBody_DoesntCarryItIntoAWall(float x, float z)
        {
            const float ratRadius = 0.15f;
            Vector3 way = new Vector3(x, 0f, z).normalized;
            Vector3 position = Vector3.zero;
            for (int i = 0; i < 60; i++)
            {
                position = NpcClearance.Keep(position + (way * (5f / 30f)), way, ratRadius, 1f / 30f, cell => cell == Vector2Int.zero,
                    null, position);
                Assert.LessOrEqual(Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.z)), 0.5f - ratRadius + 0.001f,
                    $"step {i}: its middle at {position}");
            }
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

        /// <summary>A pane between tiles (0, 0) and (1, 0), and nothing solid anywhere.</summary>
        private static bool PaneEastOfOrigin(Vector2Int a, Vector2Int b) => a.y == 0 && b.y == 0 && Mathf.Min(a.x, b.x) == 0 && Mathf.Max(a.x, b.x) == 1;

        [TestCase(0f, 1f, 0.1f)]
        [TestCase(1f, -1f, 0.1f)]
        [TestCase(0f, 1f, 0.9f, Description = "a move longer than its body")]
        [TestCase(1f, -1f, 0.9f)]
        public void PushedAtAGlassPane_StaysOnItsSide(float startX, float way, float move)
        {
            Vector3 position = new(startX, 0f, 0f);
            for (int i = 0; i < 40; i++)
            {
                position = NpcClearance.Keep(position + new Vector3(way * move, 0f, 0f), Vector3.right * way, Radius, 0.03f,
                    _ => true, PaneEastOfOrigin, position);
                Assert.GreaterOrEqual((0.5f - position.x) * way, Radius - 0.001f, $"step {i}: its middle at {position.x}");
            }
        }

        [Test]
        public void PastTheEndOfAGlassPane_ItGoesThrough()
        {
            Vector3 position = new(0f, 0f, 1f);
            for (int i = 0; i < 20; i++)
                position = NpcClearance.Keep(position + (Vector3.right * 0.1f), Vector3.right, Radius, 0.03f, _ => true, PaneEastOfOrigin, position);

            Assert.AreEqual(2f, position.x, 0.01f);
        }

        [Test]
        public void ADoorShutOnIt_DoesntThrowItOut()
        {
            Vector3 at = new(0.1f, 1.1f, 0f);
            Assert.AreEqual(at, NpcClearance.Keep(at, Vector3.forward, Radius, 0.03f, cell => cell != Vector2Int.zero));
        }
    }
}
