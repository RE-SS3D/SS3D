using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;

namespace EditorTests
{
    // Guards: a one-shot's trigger, variant and windup survive the code its event carries · Not cheaper because: pure
    // encoding (the replication itself is mppm:oneshots)
    public class TriggerCodeTests
    {
        [Test]
        public void EveryTrigger_SurvivesWithItsVariantAndWindup(
            [Values] AnimationTriggerId trigger, [Values(0, 3)] int variant, [Values(0, 17, MeleeSwingAnimation.WindupQuantizedMax)] int windup)
        {
            uint code = TriggerCode.Encode(trigger, (byte)variant, (byte)windup);

            Assert.AreEqual(trigger, TriggerCode.Trigger(code));
            Assert.AreEqual(variant, TriggerCode.Variant(code));
            Assert.AreEqual(windup, TriggerCode.Windup(code));
        }
    }
}
