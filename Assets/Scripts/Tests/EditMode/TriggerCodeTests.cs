using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;

namespace EditorTests
{
    // Guards: a one-shot's trigger, variant and windup travel with its sequence in one value, and the sequence wraps without
    // touching them · Not cheaper because: pure encoding (the replication itself is mppm:oneshots)
    public class TriggerCodeTests
    {
        [Test]
        public void EveryTrigger_SurvivesWithItsVariantAndWindup(
            [Values] AnimationTriggerId trigger, [Values(0, 3)] int variant, [Values(0, 17, MeleeSwingAnimation.WindupQuantizedMax)] int windup)
        {
            uint code = TriggerCode.Encode(200, trigger, (byte)variant, (byte)windup);

            Assert.AreEqual(200, TriggerCode.Sequence(code));
            Assert.AreEqual(trigger, TriggerCode.Trigger(code));
            Assert.AreEqual(variant, TriggerCode.Variant(code));
            Assert.AreEqual(windup, TriggerCode.Windup(code));
        }

        [Test]
        public void Next_WrapsTheSequence_AndCarriesTheNewTrigger()
        {
            uint last = TriggerCode.Encode(255, AnimationTriggerId.Throw, 2, 0);

            uint next = TriggerCode.Next(last, AnimationTriggerId.Flinch, 1, 0);

            Assert.AreEqual(0, TriggerCode.Sequence(next));
            Assert.AreEqual(AnimationTriggerId.Flinch, TriggerCode.Trigger(next));
            Assert.AreEqual(1, TriggerCode.Variant(next));
        }
    }
}
