using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A body's tick-stamped events wait for the render tick (Documents/architecture/2026-12_body-network-state.md
    /// Decision 2), come out in arrival order, and the server's tick keeps a standing body's clock running.
    /// </summary>
    public class BodyEventQueueTests
    {
        [Test]
        public void AnEvent_WaitsForTheRenderTick()
        {
            BodyEventQueue<int> queue = new();
            queue.Add(100, 1);
            Assert.IsFalse(queue.TryTake(99.5, out _));
            Assert.IsTrue(queue.TryTake(100.0, out int value));
            Assert.AreEqual(1, value);
            Assert.AreEqual(0, queue.Count);
        }

        [Test]
        public void Events_ComeOutInArrivalOrder_NeverSkippingAhead()
        {
            BodyEventQueue<int> queue = new();
            queue.Add(105, 1);
            queue.Add(101, 2);
            Assert.IsFalse(queue.TryTake(103, out _), "the first waits, and the second waits behind it");
            Assert.IsTrue(queue.TryTake(105, out int first));
            Assert.IsTrue(queue.TryTake(105, out int second));
            Assert.AreEqual((1, 2), (first, second));
        }

        [Test]
        public void TheServerTick_KeepsTheClockRunning_BehindIt()
        {
            ServerTickStream server = new();
            BodyRenderClock clock = new();
            clock.Add(server);
            Assert.IsFalse(clock.Advance(0f, 30f), "nothing heard yet");
            server.Hear(200);
            Assert.IsTrue(clock.Advance(0f, 30f));
            for (int frame = 0; frame < 120; frame++)
            {
                server.Hear(200 + (uint)(frame / 2));
                clock.Advance(1f / 60f, 30f);
            }

            Assert.AreEqual(259 - BodyRenderClock.DelayTicks, clock.RenderTick, 1.0, "within a tick: the server tick is heard in whole steps");
        }
    }
}
