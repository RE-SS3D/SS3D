using FishNet.Managing.Timing;
using NUnit.Framework;

namespace EditorTests
{
    /// <summary>The SS3D patch in FishNet's TimeManager: how many ticks an overloaded server runs in one frame.</summary>
    public sealed class ServerCatchUpTests
    {
        private const int Limit = 10;

        [Test]
        public void ALoneHitch_IsCaughtUpInFull()
        {
            Assert.AreEqual(25, TimeManager.LimitCatchUp(needed: 25, neededBefore: 1, Limit));
            Assert.AreEqual(2, TimeManager.LimitCatchUp(needed: 2, neededBefore: 25, Limit), "and the frame after it runs what it needs");
        }

        [Test]
        public void FrameAfterFrameBehind_IsLimited()
        {
            Assert.AreEqual(Limit, TimeManager.LimitCatchUp(needed: 311, neededBefore: 100, Limit));
        }

        [Test]
        public void NoLimit_RunsEveryTick()
        {
            Assert.AreEqual(311, TimeManager.LimitCatchUp(needed: 311, neededBefore: 311, limit: 0));
        }

        /// <summary>Ticks that cost more than their own length: without the limit each frame needs more than the last.</summary>
        [Test]
        public void AnOverloadedServer_SettlesInsteadOfSpiralling()
        {
            const float ticksOwedPerTickRun = 1.5f;
            int before = 1;
            int needed = 20;
            int run = 0;
            for (int frame = 0; frame < 50; frame++)
            {
                run = TimeManager.LimitCatchUp(needed, before, Limit);
                before = needed;
                needed = (int)(run * ticksOwedPerTickRun);
            }

            Assert.AreEqual(Limit, run);
        }
    }
}
