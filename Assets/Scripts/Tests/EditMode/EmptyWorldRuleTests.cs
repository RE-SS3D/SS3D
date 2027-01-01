using NUnit.Framework;
using SS3D.Systems.Rounds;
using SS3D.Systems.SpaceSky;

namespace EditorTests
{
    public sealed class EmptyWorldRuleTests
    {
        [TestCase(RoundState.Stopped, 0, false, true, TestName = "The first lobby")]
        [TestCase(RoundState.Stopped, 40, false, true, TestName = "A later lobby, where a remote client keeps last round's chunks")]
        [TestCase(RoundState.Preparing, 0, false, true, TestName = "Before the station's first chunk")]
        [TestCase(RoundState.Ongoing, 40, false, false, TestName = "The lobby over a running round")]
        [TestCase(RoundState.Ongoing, 40, true, false, TestName = "In the round")]
        [TestCase(RoundState.Ending, 0, true, false, TestName = "Rejoining aboard the shuttle, far from the station")]
        [TestCase(RoundState.Ongoing, 0, true, false, TestName = "A new map in the map editor")]
        public void TheWorldIsEmptyOnlyWithNothingToSee(RoundState round, int stationChunks, bool hasBody, bool empty)
        {
            Assert.That(EmptyWorldRule.IsEmpty(round, stationChunks, hasBody), Is.EqualTo(empty));
        }
    }
}
