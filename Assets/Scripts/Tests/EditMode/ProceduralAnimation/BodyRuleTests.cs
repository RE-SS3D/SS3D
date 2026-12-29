using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;

namespace EditorTests
{
    /// <summary>The body rules the game and the animation viewer share: the limp's side and the Upper Body layer's weight.</summary>
    public class BodyRuleTests
    {
        private const float Step = 0.02f;

        [TestCase(0f, 0f, LimpSide.None)]
        [TestCase(LimpRule.Threshold, LimpRule.Threshold, LimpSide.None)]
        [TestCase(0.5f, 0.4f, LimpSide.Left)]
        [TestCase(0.1f, 0.4f, LimpSide.Right)]
        [TestCase(0.6f, 0.6f, LimpSide.Right)]
        public void Limp_IsOnTheWorseLeg_PastTheThreshold(float left, float right, LimpSide side)
        {
            Assert.AreEqual(side, LimpRule.SideOf(left, right));
        }

        [Test]
        public void UpperBody_AThrowHoldsItUp_AndAWholeBodyOneshotDown()
        {
            Assert.AreEqual(1f, Settle(0f, 0f, 10f, 0f, true, false), "a throw in Peaceful");
            Assert.AreEqual(0f, Settle(1f, 0f, 10f, 10f, true, true), "a floor bend, whatever else plays");
            Assert.AreEqual(0f, Settle(1f, 0f, 10f, 0f, false, false), "a ragdolled body plays none");
        }

        [Test]
        public void UpperBody_AfterAOneshot_FadesSlowerThanTheStance()
        {
            float fading = UpperBodyLayerWeight.Step(1f, 10.01f, 10f, 0f, true, false, 0f, 100f, Step);
            float stance = UpperBodyLayerWeight.Step(1f, 100f, 10f, 0f, true, false, 0f, 100f, Step);

            Assert.Greater(fading, stance);
            Assert.AreEqual(0f, stance);
        }

        private static float Settle(float weight, float now, float upUntil, float fullBodyUntil, bool oneshots, bool fullBody)
        {
            for (int i = 0; i < 100; i++)
            {
                weight = UpperBodyLayerWeight.Step(weight, now, upUntil, fullBodyUntil, oneshots, fullBody, 0f, 12f, Step);
            }

            return weight;
        }
    }
}
