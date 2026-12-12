using NUnit.Framework;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using UnityEngine;

namespace EditorTests.Npc
{
    public class NpcCrowdTests
    {
        private const float Step = 0.1f;

        [Test]
        public void StraightAtAnother_GoesRoundIt_AndNeverThroughIt()
        {
            List<NpcCrowd.Body> bodies = new() { new NpcCrowd.Body(Vector3.zero, 1f, 0.05f, true) };
            Vector3 goal = new(0f, 0f, 3f);
            Vector3 position = new(0f, 0f, -3f);
            for (int i = 0; i < 200; i++)
            {
                position = NpcCrowd.Keep(position, Vector3.MoveTowards(position, goal, Step), bodies, out _);
                Assert.GreaterOrEqual(position.magnitude, 0.999f, "Never closer than the two may get");
            }

            Assert.Less(Vector3.Distance(position, goal), 0.2f, "It got past");
        }

        [Test]
        public void TwoOnOneSpot_EaseApart()
        {
            Vector3 a = Vector3.zero, b = Vector3.zero;
            for (int i = 0; i < 40; i++)
            {
                Vector3 nextA = NpcCrowd.Keep(a, a, new[] { new NpcCrowd.Body(b, 1f, 0.05f, true) }, out _);
                b = NpcCrowd.Keep(b, b, new[] { new NpcCrowd.Body(a, 1f, 0.05f, false) }, out _);
                a = nextA;
                Assert.LessOrEqual(Vector3.Distance(a, b), 1.1f, "Eased, not flung");
            }

            Assert.AreEqual(1f, Vector3.Distance(a, b), 0.1f);
        }

        [Test]
        public void AFreeMove_IsLeftAlone()
        {
            Vector3 to = new(0.1f, 1.1f, 0f);
            Assert.AreEqual(to, NpcCrowd.Keep(Vector3.zero, to, new[] { new NpcCrowd.Body(Vector3.right * 3f, 1f, 0f, true) }, out bool blocked));
            Assert.IsFalse(blocked);
        }
    }
}
