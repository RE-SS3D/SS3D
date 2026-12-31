using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: half of a stack on the floor goes into an empty hand and the rest stays, a held stack splits into the other hand,
    // nothing is made or lost, and a plain click still takes all of it (inventory-storage.md §5) · Not cheaper because: the
    // amounts come from the menu of a spawned stack, and the new stack is a networked item in a live hand
    [Category(TestCategories.Scenarios)]
    public class SplitStackScenarios : ScenarioFixture
    {
        private const string Half = "SplitHalf";

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator AStack_SplitsIntoAnEmptyHand_AndTheRestStays()
        {
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            Hand hand = hands.SelectedHand;
            Item stack = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.SteelSheet,
                Body.transform.position + (Body.transform.forward * 0.6f) + (Vector3.up * 0.1f), Quaternion.identity);
            stack.SetStackCount(20);
            yield return Hold(0.5f);

            Assert.AreNotEqual(Half, Controller.ClickForTesting(stack.gameObject, stack.transform.position), "a plain click takes the stack");
            yield return Run(stack, Half);
            yield return WaitFor(() => hand.ItemInHand != null, "half comes to the hand");
            Item taken = hand.ItemInHand;
            Assert.AreNotSame(stack, taken);
            Assert.AreEqual(10, taken.StackCount);
            Assert.AreEqual(10, stack.StackCount, "and half stays on the floor");
            stack.Delete();

            Hand other = hands.PlayerHands.First(candidate => candidate != hand);
            yield return Run(taken, "Split1");
            yield return WaitFor(() => other.ItemInHand != null, "one goes to the other hand");
            Assert.AreEqual(1, other.ItemInHand.StackCount);
            Assert.AreEqual(9, taken.StackCount, "and the hand keeps the rest");
        }

        /// <summary>Retries while the last use of the hand is still in flight.</summary>
        private IEnumerator Run(Item on, string interaction)
        {
            string refusal = null;
            yield return WaitFor(() => (refusal = Controller.RunInteractionForTesting(on.gameObject, on.transform.position, interaction, IntentType.Help)) == null,
                $"{interaction} runs", 3f);
        }
    }
}
