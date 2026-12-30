using NUnit.Framework;
using SS3D.Systems.Combat;

namespace SS3D.Tests
{
    // Guards: stop, drop and roll (combat.md §3): how long a fire takes to roll out, that the body rolls back and forth, and who may roll
    public class FireRollRulesTests
    {
        [Test]
        public void AFreshFireIsOutInThreeRolls_WellBeforeItBurnsOutByItself()
        {
            float seconds = NapalmPatchSet.BurnSeconds / FireRollRules.BurnsOutTimes;

            Assert.AreEqual(3f, seconds / FireRollRules.RollSeconds, 0.01f);
            Assert.Less(seconds, FireRollRules.MostRolls * FireRollRules.RollSeconds, "One press is enough for a fresh fire");
        }

        [Test]
        public void EachRollGoesTheOtherWay()
        {
            Assert.AreEqual(0, FireRollRules.RollAt(0f));
            Assert.AreEqual(1, FireRollRules.RollAt(FireRollRules.RollSeconds * 1.01f));
            Assert.AreEqual(-FireRollRules.Side(0), FireRollRules.Side(1));
            Assert.AreEqual(FireRollRules.Side(0), FireRollRules.Side(2));
        }

        [Test]
        public void ABodyStaysDownFromOneRollToTheNext() =>
            Assert.Greater(FireRollRules.StayDownSeconds, FireRollRules.RollSeconds);

        [TestCase(true, true, false, false, false, ExpectedResult = true)]
        [TestCase(false, true, false, false, false, ExpectedResult = false, TestName = "Not on fire")]
        [TestCase(true, false, false, false, false, ExpectedResult = false, TestName = "Unconscious")]
        [TestCase(true, true, true, false, false, ExpectedResult = false, TestName = "In someone's hold")]
        [TestCase(true, true, false, true, false, ExpectedResult = false, TestName = "Inside something")]
        [TestCase(true, true, false, false, true, ExpectedResult = false, TestName = "Floating, with no floor to roll on")]
        public bool WhoMayRoll(bool burning, bool awake, bool held, bool stowed, bool floating) =>
            FireRollRules.MayRoll(burning, awake, held, stowed, floating);
    }
}
