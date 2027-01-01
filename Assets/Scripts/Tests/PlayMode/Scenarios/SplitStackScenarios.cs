using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.StoragePanel;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: half of a stack on the floor goes into an empty hand and the rest stays, a held stack splits into the other hand,
    // one in a container splits while its panel is open and not before, an amount picked before the stack shrank still comes,
    // and rustles the bag, nothing is made or lost, and a plain click still takes all of it (inventory-storage.md §5) · Not
    // cheaper because: the amounts come from the menu of a spawned stack, and the new stack is a networked item in a live hand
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

            Assert.AreEqual(nameof(PickupInteraction), Controller.ClickForTesting(stack.gameObject, stack.transform.position), "a plain click takes the stack");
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

        [UnityTest]
        public IEnumerator AStackInABag_SplitsWhileItsPanelIsOpen_AndTheAmountPickedOutlastsAChange()
        {
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item bag = items.SpawnItem(Items.Backpack, Body.transform.position + (Body.transform.forward * 0.6f) + (Vector3.up * 0.1f), Quaternion.identity);
            Assert.IsTrue(ItemStorage.TryGetStorageOn(bag, out AttachedContainer storage));
            Item stack = items.SpawnItemInContainer(Items.SteelSheet, storage);
            stack.SetStackCount(12);
            yield return Hold(0.5f);
            Assert.IsNull(InMenu(hand, stack, "Split5").Interaction, "nothing comes out of a bag that isn't open");

            ContainerViewer viewer = Body.GetComponent<HumanInventory>().containerViewer;
            StoragePanelHost panels = SubSystems.Get<StoragePanelHost>();
            panels.RequestOpenNear(viewer, storage, null);
            yield return WaitFor(() => panels.IsOpen(storage), "the bag's panel opens");
            InteractionEntry five = InMenu(hand, stack, "Split5");
            Assert.IsNotNull(five.Interaction, "its panel offers it");

            // Someone takes two while the menu is up: five is half of what is left.
            stack.SetStackCount(10);
            foreach (AudioSource source in Rustling())
            {
                source.clip = null;
            }

            MethodInfo run = typeof(InteractionController).GetMethod("RunInHandInteraction", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsTrue((bool)run.Invoke(Controller, new object[] { five, ByHand(hand), stack.gameObject }));
            yield return WaitFor(() => hand.ItemInHand != null, "five come to the hand");
            Assert.AreEqual(5, hand.ItemInHand.StackCount);
            Assert.AreEqual(5, stack.StackCount, "and the rest stays in the bag");
            Assert.AreSame(storage, stack.Container);
            yield return WaitFor(() => Rustling().Length > 0, "which rustles");
            panels.RequestClose(viewer, storage);
            bag.Delete();
        }

        /// <summary>The sources that play a bag's rustle, or played one last: a pooled source keeps its clip.</summary>
        private static AudioSource[] Rustling()
        {
            AudioClip[] rustles = StorageAudio.Rustle.Select(id => Assets.Get<AudioClip>(AssetDatabases.Sounds, id)).ToArray();
            return Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(source => source.clip != null && rustles.Contains(source.clip)).ToArray();
        }

        private static InteractionEvent ByHand(Hand hand) => new(hand, null, hand.transform.position, Vector3.up);

        /// <summary>The entry named <paramref name="name"/> of the menu a right-click on the item's slot opens; empty when it isn't there.</summary>
        private static InteractionEntry InMenu(Hand hand, Item item, string name) =>
            InteractionDiscovery.InHandEntries(ByHand(hand), item.gameObject, null, false).Find(entry => entry.Interaction.Id.Name == name);

        /// <summary>Retries while the last use of the hand is still in flight.</summary>
        private IEnumerator Run(Item on, string interaction)
        {
            string refusal = null;
            yield return WaitFor(() => (refusal = Controller.RunInteractionForTesting(on.gameObject, on.transform.position, interaction, IntentType.Help)) == null,
                $"{interaction} runs", 3f);
        }
    }
}
