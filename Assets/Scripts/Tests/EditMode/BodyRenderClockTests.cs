using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The body's one render clock (Documents/architecture/2026-12_body-network-state.md Decision 2) over more than one
    /// stream: every stream is shown at the same tick, behind the newest data any of them holds, and one stream starting
    /// a new timeline doesn't jerk the others' clock. Single-stream behaviour is in <c>RagdollPoseSyncTests</c>.
    /// </summary>
    public class BodyRenderClockTests
    {
        private const float TickRate = 30f;

        private sealed class Stream : IBodyTimelineStream
        {
            public int Count { get; set; }
            public uint OldestTick { get; set; }
            public uint NewestTick { get; set; }
            public bool Restart;

            public bool TakeRestart()
            {
                bool restart = Restart;
                Restart = false;
                return restart;
            }

            public void Hold(uint oldest, uint newest)
            {
                Count = (int)(newest - oldest + 1);
                OldestTick = oldest;
                NewestTick = newest;
            }
        }

        [Test]
        public void TwoStreams_ShareOneTick_BehindTheNewestOfEither()
        {
            Stream root = new();
            Stream pose = new();
            BodyRenderClock clock = new();
            clock.Add(root);
            clock.Add(pose);
            root.Hold(100, 120);
            pose.Hold(110, 125);
            Assert.IsTrue(clock.Advance(0f, TickRate));
            Assert.AreEqual(125 - BodyRenderClock.DelayTicks - BodyRenderClock.StartLagTicks, clock.RenderTick, 1e-6);
        }

        [Test]
        public void ANewTimelineOnOneStream_LeavesTheClockRunning_WhileAnotherHoldsData()
        {
            Stream root = new();
            Stream pose = new();
            BodyRenderClock clock = new();
            clock.Add(root);
            clock.Add(pose);
            root.Hold(100, 130);
            clock.Advance(0f, TickRate);
            for (int frame = 0; frame < 120; frame++)
            {
                clock.Advance(1f / 60f, TickRate);
            }

            double settled = clock.RenderTick;
            Assert.AreEqual(130.0, settled, 1e-6, "no newer data: it holds the newest");

            pose.Hold(129, 129);
            pose.Restart = true;
            clock.Advance(0f, TickRate);
            Assert.AreEqual(settled, clock.RenderTick, 1e-6, "a collapse starting doesn't restart the clock StartLagTicks behind");
        }

        [Test]
        public void ANewTimeline_RestartsTheClock_WhenItIsTheOnlyData()
        {
            Stream pose = new();
            BodyRenderClock clock = new();
            clock.Add(pose);
            pose.Hold(100, 130);
            clock.Advance(0f, TickRate);
            for (int frame = 0; frame < 120; frame++)
            {
                clock.Advance(1f / 60f, TickRate);
            }

            pose.Hold(131, 131);
            pose.Restart = true;
            clock.Advance(0f, TickRate);
            Assert.AreEqual(131.0, clock.RenderTick, 1e-6, "starts again from the new timeline's first tick");
        }

        [Test]
        public void NoData_NothingToShow()
        {
            BodyRenderClock clock = new();
            clock.Add(new Stream());
            Assert.IsFalse(clock.Advance(1f / 60f, TickRate));
        }
    }
}
