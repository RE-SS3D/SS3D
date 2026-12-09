using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="BodyInputCounters.Tally"/>: a minute of one owner's server steps, the stand-ins for missing inputs in runs and
    /// the inputs queued behind real ones.
    /// </summary>
    public class BodyInputCountersTests
    {
        [Test]
        public void StandIns_CountInRuns_AndTheLongestRunIsKept()
        {
            BodyInputCounters.Tally tally = new();
            tally.Add(standIn: false, queued: 2);
            tally.Add(standIn: true, queued: 0);
            tally.Add(standIn: true, queued: 0);
            tally.Add(standIn: true, queued: 0);
            tally.Add(standIn: false, queued: 2);
            tally.Add(standIn: true, queued: 0);

            Assert.AreEqual(6, tally.Steps);
            Assert.AreEqual(4, tally.StandIns);
            Assert.AreEqual(2, tally.StandInRuns);
            Assert.AreEqual(3, tally.LongestStandInRun);
        }

        [Test]
        public void TheQueue_IsReadOnRealInputs_AndDeepStepsCounted()
        {
            BodyInputCounters.Tally tally = new();
            tally.Add(standIn: false, queued: 2);
            tally.Add(standIn: false, queued: BodyInputCounters.DeepQueueTicks + 10);
            tally.Add(standIn: false, queued: BodyInputCounters.DeepQueueTicks + 1);
            tally.Add(standIn: true, queued: 99);
            tally.Add(standIn: false, queued: -3);

            Assert.AreEqual(BodyInputCounters.DeepQueueTicks + 10, tally.MaxQueued);
            Assert.AreEqual(2, tally.DeepQueueSteps);
        }

        [Test]
        public void ARunGoingAtTheWindowsEnd_CarriesOn()
        {
            BodyInputCounters.Tally tally = new();
            tally.Add(standIn: true, queued: 0);
            tally.Clear();
            tally.Add(standIn: true, queued: 0);

            Assert.AreEqual(0, tally.StandInRuns, "the run started in the last window");
            Assert.AreEqual(2, tally.LongestStandInRun);
        }
    }
}
