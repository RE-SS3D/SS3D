using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;

namespace SS3D.Tests.EditMode
{
    /// <summary>What a stack's Split list offers (inventory-storage.md §5).</summary>
    public class StackSplitRulesTests
    {
        [TestCase(1, new int[0])]
        [TestCase(2, new[] { 1 })]
        [TestCase(5, new[] { 1 })]
        [TestCase(10, new[] { 1, 5 })]
        [TestCase(12, new[] { 1, 5, 10 })]
        [TestCase(50, new[] { 1, 5, 10 })]
        public void AStack_OffersEveryAmountSmallerThanItself(int count, int[] expected)
        {
            CollectionAssert.AreEqual(expected, StackSplitRules.AmountsFor(count));
        }

        [TestCase(2, 1)]
        [TestCase(5, 2)]
        [TestCase(12, 6)]
        public void HalfOfAnOddStack_IsTheSmallerHalf(int count, int expected)
        {
            Assert.AreEqual(expected, StackSplitRules.Half(count));
        }

        [TestCase(5, 5, false, TestName = "All of it is a pickup")]
        [TestCase(5, 4, true, TestName = "Some of it")]
        [TestCase(5, 0, false, TestName = "None of it")]
        [TestCase(3, 5, false, TestName = "More than is left")]
        public void Taking_LeavesSomeBehind(int count, int amount, bool allowed)
        {
            Assert.AreEqual(allowed, StackSplitRules.CanTake(count, amount));
        }

        [Test]
        public void Splitting_IsMenuOnly_SoAClickStillTakesTheWholeStack() =>
            Assert.IsTrue(typeof(IMenuOnlyInteraction).IsAssignableFrom(typeof(SplitStackInteraction)));
    }
}
